using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed partial class GuideDataStore
{
    private readonly string _dir;
    internal string DirectoryPath => _dir;
    private string PointerPath => Path.Combine(_dir, "active.json");
    private string DisabledPath => Path.Combine(_dir, "sync.disabled");

    internal GuideDataStore(string workspaceDirectory)
    {
        _dir = Path.Combine(Path.GetFullPath(workspaceDirectory), "GuideData");
    }

    internal bool AutoSyncEnabled => !File.Exists(DisabledPath);

    internal void SetAutoSyncEnabled(bool enabled)
    {
        Directory.CreateDirectory(_dir);
        if (enabled) File.Delete(DisabledPath);
        else File.WriteAllText(DisabledPath, "");
    }

    internal OverlayDataPack ResolveStartupPack(OverlayDataPack embedded, out bool loadedFromCache)
    {
        loadedFromCache = false;
        if (!File.Exists(PointerPath)) return embedded;
        try
        {
            var pointer = JsonSerializer.Deserialize(File.ReadAllBytes(PointerPath), OverlayJsonContext.Default.GuideActivePointer);
            if (pointer is null || pointer.SchemaVersion != OverlayDataPack.CurrentSchemaVersion ||
                !SafeBundleFile().IsMatch(pointer.File) || !Hex64().IsMatch(pointer.Sha256))
            {
                TryClearPointer();
                return embedded;
            }

            string bundlePath = Path.Combine(_dir, pointer.File);
            if (!File.Exists(bundlePath))
            {
                TryClearPointer();
                return embedded;
            }

            byte[] gzBytes = File.ReadAllBytes(bundlePath);
            string actualSha = Convert.ToHexString(SHA256.HashData(gzBytes));
            if (!actualSha.Equals(pointer.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                TryClearPointer();
                return embedded;
            }

            using var ms = new MemoryStream(gzBytes, writable: false);
            using var gzip = new GZipStream(ms, CompressionMode.Decompress);
            var cached = JsonSerializer.Deserialize(gzip, OverlayJsonContext.Default.OverlayDataPack);
            if (cached is null || cached.DataRevision != pointer.DataRevision || !GuidePackIntegrity.Verify(cached))
            {
                TryClearPointer();
                return embedded;
            }

            // 如果新安装/重编译的 EXE 内嵌版本高于本地缓存，或修订已完全一致，则优先使用内嵌包并清理过期指针。
            if (ShouldPreferEmbedded(embedded, cached))
            {
                TryClearPointer();
                return embedded;
            }

            loadedFromCache = true;
            return cached;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Trace.TraceWarning($"读取本地图鉴缓存失败，已回退内嵌基线包：{ex.Message}");
            TryClearPointer();
            return embedded;
        }
    }

    internal static bool ShouldPreferEmbedded(OverlayDataPack embedded, OverlayDataPack cached)
    {
        if (string.Equals(embedded.DataRevision, cached.DataRevision, StringComparison.OrdinalIgnoreCase))
            return true;
        ulong embBuild = ulong.TryParse(embedded.SourceBuildId, out var eb) ? eb : 0;
        ulong cacheBuild = ulong.TryParse(cached.SourceBuildId, out var cb) ? cb : 0;
        if (embBuild > cacheBuild) return true;
        if (embBuild < cacheBuild) return false;
        if (!string.IsNullOrEmpty(embedded.PublishedAt) && !string.IsNullOrEmpty(cached.PublishedAt)
            && string.CompareOrdinal(embedded.PublishedAt, cached.PublishedAt) >= 0)
            return true;
        return false;
    }

    internal void StageVerifiedBundle(GuideLatestManifest manifest, byte[] gzBytes, OverlayDataPack validatedPack)
    {
        Directory.CreateDirectory(_dir);
        string fileName = $"guide-bundle.{manifest.DataRevision}.json.gz";
        if (!SafeBundleFile().IsMatch(fileName))
            throw new InvalidDataException("资料修订号格式无效。");

        string destPath = Path.Combine(_dir, fileName);
        string tmpBundle = destPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tmpBundle, gzBytes);
            File.Move(tmpBundle, destPath, overwrite: true);
        }
        finally { File.Delete(tmpBundle); }

        var pointer = new GuideActivePointer(
            validatedPack.SchemaVersion,
            validatedPack.DataRevision,
            validatedPack.SourceBuildId,
            manifest.PublishedAt,
            fileName,
            manifest.Sha256.ToLowerInvariant());
        byte[] pointerBytes = JsonSerializer.SerializeToUtf8Bytes(pointer, OverlayJsonContext.Default.GuideActivePointer);
        string tmpPtr = PointerPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tmpPtr, pointerBytes);
            File.Move(tmpPtr, PointerPath, overwrite: true);
        }
        finally { File.Delete(tmpPtr); }

        // 清理旧版本缓存包，只保留当前刚落盘的版本。
        foreach (string existing in Directory.EnumerateFiles(_dir, "guide-bundle.*.json.gz"))
        {
            if (!Path.GetFileName(existing).Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(existing); }
                catch (IOException) { }
            }
        }
    }

    private void TryClearPointer()
    {
        try { if (File.Exists(PointerPath)) File.Delete(PointerPath); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [GeneratedRegex(@"^guide-bundle\.[a-f0-9]{24}\.json\.gz$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeBundleFile();

    [GeneratedRegex(@"^[a-f0-9]{64}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hex64();
}
