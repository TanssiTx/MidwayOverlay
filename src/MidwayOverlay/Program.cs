using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia;
using MidwayOverlay.Bootstrap;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using SkiaSharp;

namespace MidwayOverlay;

internal static class Program
{
    internal static DesktopLaunch? Launch { get; private set; }
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--apply-update", ..]) return PortableUpdate.RunHelper(args);
        if (args is ["--restart-after", var pidText, .. var rest] && int.TryParse(pidText, out int parentPid) && parentPid > 0)
        {
            try
            {
                using var parent = Process.GetProcessById(parentPid);
                parent.WaitForExit(15000);
            }
            catch (ArgumentException) { /* 父进程已退出 */ }
            catch (InvalidOperationException) { }
            args = rest;
        }
        if (args is ["--verify-publish", var metadataFile])
        {
            if (ReleaseIdentity.MatchesPublish(metadataFile)) return 0;
            Console.Error.WriteLine("发布程序的文件版本、内嵌日志或自动更新能力与发布要求不符。");
            return 8;
        }
        if (args is ["--release-info"])
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Console.Write(ReleaseIdentity.Current.Tag + "\n" + ReleaseIdentity.Current.Notes);
            return 0;
        }
        // 必须在任何 Avalonia / Skia 类型静态初始化前解压并注册内嵌原生库。
        NativeAssetBootstrapper.Initialize();
        if (args is ["--verify-release-data"]) return VerifyReleaseData();
        if (args is ["--check-game-art", var install, var cache])
        {
            var pack = EmbeddedFullPackDataProvider.ReadEmbedded();
            var art = new LocalGameArt(Path.GetFullPath(cache), pack.SourceBuildId, pack.AssetManifest
                ?? throw new InvalidDataException("资料包缺少素材来源清单。"));
            var r = art.Prepare(install == "-" ? null : install == "auto" ? art.FindInstall() : Path.GetFullPath(install), false, _ => { }, default);
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Console.WriteLine(r.Status);
            return install == "-" || r.Snapshot?.Available == art.Entries.Count ? 0 : 9;
        }
        if (args is ["--verify-update", var tag])
            return tag == ReleaseIdentity.Current.Tag && ReleaseIdentity.Current.CanUpdate ? RunSelfCheck(null) : 8;

        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--self-check", StringComparison.OrdinalIgnoreCase))
            {
                string? outFile = (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    ? args[i + 1]
                    : null;
                return RunSelfCheck(outFile);
            }
        }

        if (OperatingSystem.IsWindows() && !args.Contains("--smoke-gui") &&
            (args.Length == 0 || args[0] is "--finish-update" or "--update-failed"))
        {
            using var primary = DesktopLaunch.Enter(AppContext.BaseDirectory);
            if (primary is null) return 0;
            Launch = primary;
            try { return StartAvalonia(args); }
            finally { Launch = null; }
        }
        return StartAvalonia(args);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int StartAvalonia(string[] args)
        => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    private static int VerifyReleaseData()
    {
        using var resource = typeof(Program).Assembly.GetManifestResourceStream("Data:MidwayFullPack.json.gz")
            ?? throw new InvalidDataException("缺少内嵌资料包。");
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        string text = reader.ReadToEnd();
        if (text.Contains("data:image/webp;base64,", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("UklGR", StringComparison.Ordinal) ||
            text.Contains("data:image/png;base64,", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("<svg", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("class=\"svg-sprite\"", StringComparison.Ordinal))
            throw new InvalidDataException("MidwayFullPack.json.gz 仍有内嵌游戏图片。");

        var pack = JsonSerializer.Deserialize(text, OverlayJsonContext.Default.OverlayDataPack)
            ?? throw new InvalidDataException("资料包反序列化失败。");
        if (pack.PackKind != "full-local-art" || pack.WebpAssets.Count != 0 || (pack.SvgAssets?.Count ?? 0) != 0) return 12;
        if (!GuidePackIntegrity.Verify(pack, new ActivityCatalog(pack))) return 13;
        var art = new LocalGameArt("", pack.SourceBuildId, pack.AssetManifest!);
        Console.WriteLine($"RELEASE_DATA_OK build={art.CatalogBuild} rev={pack.DataRevision} keys={art.Entries.Count}");
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunSelfCheck(string? outputFile)
    {
        BuildAvaloniaApp().SetupWithoutStarting();

        using SKBitmap probeBitmap = new(32, 32);
        if (probeBitmap.Width != 32 || probeBitmap.Height != 32)
        {
            WriteSelfCheckResult(outputFile, "SELF_CHECK_FAIL: Skia bitmap init failed.", isError: true);
            return 2;
        }

        EmbeddedFullPackDataProvider dataProvider = new();
        OverlayDataPack pack = dataProvider.LoadPack();
        using SkiaIconCatalog icons = new(pack.WebpAssets, pack.SvgAssets);
        using NoOpWindowOverlayService windowSvc = new();
        NoOpGsiStateFeed gsi = new();
        InMemoryPreferencesStore prefs = new();
        using MainOverlayViewModel vm = new(dataProvider, icons, windowSvc, gsi, prefs);

        if (!GuidePackIntegrity.Verify(pack, new ActivityCatalog(pack)))
        {
            WriteSelfCheckResult(outputFile, "SELF_CHECK_FAIL: Incomplete full pack.", isError: true);
            return 3;
        }

        if (vm.SelectedHero is not null || vm.SelectedEquipment is not null)
        {
            WriteSelfCheckResult(outputFile, "SELF_CHECK_FAIL: Unexpected initial selection.", isError: true);
            return 5;
        }
        vm.SelectHero("祈求者");
        vm.ToggleReverseLookupComponent("item_aether_lens");
        if (vm.FilteredEquipment.Count < 2)
        {
            WriteSelfCheckResult(outputFile, "SELF_CHECK_FAIL: Reverse lookup returned fewer than 2 targets.", isError: true);
            return 4;
        }

        vm.Options.DrawerWidth = "500";
        vm.Options.ThemeName = "石板蓝";
        vm.Options.SaveCommand.Execute(null);
        var type = OverlayJsonContext.Default.UserOverlayPrefs;
        var saved = JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(prefs.Load(), type), type);
        if (saved?.WindowSizes?.DrawerWidth != 500 || saved.Style?.Theme != OverlayThemePreset.DotaSlate)
        {
            WriteSelfCheckResult(outputFile, "SELF_CHECK_FAIL: Options round-trip failed.", isError: true);
            return 6;
        }

        try
        {
            ValveMatchLocator.CheckCodecAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            WriteSelfCheckResult(outputFile, $"SELF_CHECK_FAIL: GC codec check failed: {ex.Message}", isError: true);
            return 7;
        }
        string msg =
            $"SELF_CHECK_OK build={pack.SourceBuildId} rev={pack.DataRevision} heroes={pack.Heroes.Count} equipment={pack.Equipment.Count} " +
            $"souvenirs={pack.Souvenirs?.Count ?? 0} achievements={pack.Achievements?.Count ?? 0} bonus={pack.BonusRounds.Count} " +
            $"assets={pack.AssetManifest?.Count ?? 0} reverseHits={vm.FilteredEquipment.Count}";
        WriteSelfCheckResult(outputFile, msg, isError: false);
        return 0;
    }

    private static void WriteSelfCheckResult(string? outputFile, string message, bool isError)
    {
        if (!string.IsNullOrWhiteSpace(outputFile))
        {
            string? dir = Path.GetDirectoryName(outputFile);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(outputFile, message + Environment.NewLine);
        }

        if (isError)
        {
            Console.Error.WriteLine(message);
        }
        else
        {
            Console.WriteLine(message);
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
