using System.Reflection;
using System.Runtime.InteropServices;

namespace MidwayOverlay.Bootstrap;

/// <summary>
/// 在 NativeAOT 单文件发布场景下，启动早期将内嵌的原生渲染 DLL（SkiaSharp、HarfBuzzSharp、ANGLE）
/// 解压到按模块版本隔离的本地缓存目录，并在 Avalonia 初始化前配置 DLL 搜索路径与预加载。
/// 仅作用于本进程，不触碰任何外部游戏进程。
/// </summary>
internal static partial class NativeAssetBootstrapper
{
    private const string ResourcePrefix = "NativeAsset:";

    private static readonly string[] PreferredLoadOrder =
    [
        "av_libglesv2.dll",
        "libHarfBuzzSharp.dll",
        "libSkiaSharp.dll",
    ];

    public static void Initialize()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assembly assembly = typeof(NativeAssetBootstrapper).Assembly;
        string[] resourceNames = assembly.GetManifestResourceNames();
        List<string> nativeResources = [];
        foreach (string name in resourceNames)
        {
            if (name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                nativeResources.Add(name);
            }
        }

        if (nativeResources.Count == 0)
        {
            return;
        }

        string versionStamp = assembly.ManifestModule.ModuleVersionId.ToString("N")[..12];
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string cacheDir = Path.Combine(localAppData, "MidwayOverlay", "native", versionStamp);
        Directory.CreateDirectory(cacheDir);

        Dictionary<string, string> extractedPaths = new(StringComparer.OrdinalIgnoreCase);
        foreach (string resName in nativeResources)
        {
            string fileName = resName[ResourcePrefix.Length..];
            string targetPath = Path.Combine(cacheDir, fileName);

            using Stream? stream = assembly.GetManifestResourceStream(resName);
            if (stream is null)
            {
                continue;
            }

            if (!File.Exists(targetPath) || new FileInfo(targetPath).Length != stream.Length)
            {
                string tempPath = Path.Combine(cacheDir, $"{fileName}.{Environment.ProcessId}.tmp");
                using (FileStream fs = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.CopyTo(fs);
                }

                try
                {
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                catch (IOException) when (File.Exists(targetPath))
                {
                    // 并行实例已完成写入时忽略竞争，保留已有文件。
                    TryDelete(tempPath);
                }
            }

            extractedPaths[fileName] = targetPath;
        }

        _ = SetDllDirectoryW(cacheDir);

        foreach (string orderedName in PreferredLoadOrder)
        {
            if (extractedPaths.TryGetValue(orderedName, out string? fullPath))
            {
                NativeLibrary.TryLoad(fullPath, out _);
            }
        }

        foreach ((string fileName, string fullPath) in extractedPaths)
        {
            if (Array.IndexOf(PreferredLoadOrder, fileName) < 0)
            {
                NativeLibrary.TryLoad(fullPath, out _);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDllDirectoryW(string lpPathName);
}
