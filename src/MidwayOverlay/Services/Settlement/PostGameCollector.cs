using System.Diagnostics;
using System.Threading.Channels;
using SharpCompress.Common;

namespace MidwayOverlay.Services;

/// <summary>先订阅再回填已有文件；所有解码及入库都由同一个后台任务串行执行。</summary>
internal sealed class PostGameCollector(
    MatchJournal journal,
    Func<string?> cacheDirectory,
    Func<ulong, bool>? tryDelegateToCapture = null,
    Action<ulong>? onImported = null)
{
    internal static string? DefaultDirectory() => GsiConfigInstaller.FindSteamRoot() is { } root
        ? Path.Combine(root, "appcache", "httpcache") : null;

    internal async Task RunAsync(Action<string> status, CancellationToken ct, Action? scanComplete = null)
    {
        int imported = 0;
        string lastError = "";
        async Task Check(string path)
        {
            var bucket = Path.GetFileName(Path.GetDirectoryName(path));
            if (!IsBucket(bucket)) return;
            for (int attempt = 1; ; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return;
                    if (SteamPostGameCache.Read(path, ct) is { } report)
                    {
                        if (tryDelegateToCapture?.Invoke(report.MatchId) == true)
                        {
                            status($"已发现比赛 {report.MatchId} 的赛后缓存，已交由赛后采集归档。");
                            return;
                        }
                        if (await journal.ImportPostGameCacheAsync(report, ct).ConfigureAwait(false))
                        {
                            imported++;
                            onImported?.Invoke(report.MatchId);
                            status($"已导入比赛 {report.MatchId}，本次共 {imported} 场。");
                        }
                    }
                    return;
                }
                catch (FileNotFoundException) { return; }
                catch (DirectoryNotFoundException) { return; }
                catch (Exception e) when (attempt < 3 && e is IOException or InvalidDataException)
                { await Task.Delay(attempt * 200, ct).ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                    SharpCompressException or NotSupportedException or FormatException or OverflowException or System.Text.Json.JsonException)
                {
                    lastError = "有缓存未能导入：" + e.Message;
                    Trace.TraceWarning(lastError);
                    status(lastError);
                    return;
                }
            }
        }
        for (;;)
        {
            ct.ThrowIfCancellationRequested();
            var root = cacheDirectory();
            if (root is null || !Directory.Exists(root))
            {
                status("等待 Steam 建立缓存目录。");
                await Task.Delay(5000, ct).ConfigureAwait(false);
                continue;
            }
            try
            {
                root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
                var pending = Channel.CreateBounded<string>(1024);
                int rescan = 0;
                using var watcher = new FileSystemWatcher(root) { IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName };
                void Queue(string path)
                {
                    if (!pending.Writer.TryWrite(path)) Interlocked.Exchange(ref rescan, 1);
                }
                watcher.Created += (_, e) => Queue(e.FullPath);
                watcher.Changed += (_, e) => Queue(e.FullPath);
                watcher.Renamed += (_, e) => Queue(e.FullPath);
                watcher.Error += (_, _) => { Interlocked.Exchange(ref rescan, 1); Queue(root); };
                watcher.EnableRaisingEvents = true;
                status("正在检查已有的赛后结算…");
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!IsBucket(Path.GetFileName(dir)) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) continue;
                    foreach (var path in Directory.EnumerateFiles(dir)) await Check(path).ConfigureAwait(false);
                }
                status($"已检查已有缓存，本次导入 {imported} 场。等待新的赛后详情。{lastError}");
                scanComplete?.Invoke();
                while (Volatile.Read(ref rescan) == 0 && Directory.Exists(root))
                {
                    await Task.Delay(1000, ct).ConfigureAwait(false);
                    HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
                    while (paths.Count < 1024 && pending.Reader.TryRead(out var path)) paths.Add(path);
                    foreach (var path in paths)
                    {
                        if (IsBucket(Path.GetFileName(path)) && Directory.Exists(path))
                        { Interlocked.Exchange(ref rescan, 1); break; }
                        if (!string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(path)), root, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!Directory.Exists(Path.GetDirectoryName(path)) || File.GetAttributes(Path.GetDirectoryName(path)!).HasFlag(FileAttributes.ReparsePoint)) continue;
                        await Check(path).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                status("暂时无法读取 Steam 缓存，将自动重试：" + e.Message);
                await Task.Delay(5000, ct).ConfigureAwait(false);
            }
        }
    }

    private static bool IsBucket(string? name) =>
        name is {Length:2} && char.IsAsciiHexDigit(name[0]) && char.IsAsciiHexDigit(name[1]);
}
