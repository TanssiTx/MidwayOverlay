using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed class CaptureConfigurationException(string message) : Exception(message);
internal interface IMatchLocator
{
    bool Configured { get; }
    string Source { get; }
    Task<ReplayLocation> LocateAsync(ulong matchId, ulong? playingAccount, CancellationToken ct);
}

internal sealed class ValveMatchLocator : IMatchLocator
{
    private const string Account = "MIDWAY_GC_ACCOUNT", Token = "MIDWAY_GC_REFRESH_TOKEN";
    private readonly SemaphoreSlim _session = new(1);
    public string Source => "steam-gc";
    public bool Configured => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Account)) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Token));

    public async Task<ReplayLocation> LocateAsync(ulong matchId, ulong? playingAccount, CancellationToken ct)
    {
        if (!Configured) throw new CaptureConfigurationException("Valve 下载需要配置独立 Steam 采集账号。");
        await _session.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var location = await InvokeAsync(["--locate", matchId.ToString(CultureInfo.InvariantCulture),
                playingAccount?.ToString(CultureInfo.InvariantCulture) ?? "-", GsiConfigInstaller.ActiveSteamAccount()?.ToString(CultureInfo.InvariantCulture) ?? "-"], true, ct).ConfigureAwait(false);
            if (location.MatchId != matchId || location.Cluster == 0 || location.ReplaySalt == 0)
                throw new InvalidDataException("采集组件返回了不匹配的下载位置。");
            return location;
        }
        finally { _session.Release(); }
    }

    internal static async Task CheckCodecAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var loc = await InvokeAsync(["--self-check"],false,deadline.Token).ConfigureAwait(false);
        if (loc.MatchId != 4294967307 || loc.ReplaySalt != 17 || loc.Players.Single() != new CapturePlayer(0,40,26))
            throw new InvalidDataException("GC 组件响应的版本或编解码自检不符。");
    }

    private static async Task<ReplayLocation> InvokeAsync(string[] args, bool useCredentials, CancellationToken ct)
    {
        using var resource = typeof(ValveMatchLocator).Assembly.GetManifestResourceStream("Tool:SteamGc")
            ?? throw new FileNotFoundException("发布件缺少内嵌的 Steam 采集组件。");
        var dir = Directory.CreateTempSubdirectory("MidwayGc-");
        string exe = Path.Combine(dir.FullName,"MidwayOverlay.Gc.exe");
        try
        {
            await using (var output = new FileStream(exe,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                await resource.CopyToAsync(output,ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            // 只运行刚从本程序释放的组件，执行期间禁止替换。不从 PATH 或玩家配置加载可执行文件。
            using var hold = new FileStream(exe,FileMode.Open,FileAccess.Read,FileShare.Read);
            var start = new ProcessStartInfo(exe) { WorkingDirectory = dir.FullName, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            start.Environment.Clear();
            foreach (string key in new[] { "SystemRoot","WINDIR","TEMP","TMP","LOCALAPPDATA","APPDATA","USERPROFILE","ProgramData" })
                if (Environment.GetEnvironmentVariable(key) is { } value) start.Environment[key] = value;
            if (useCredentials)
                foreach (string key in new[] { Account, Token }) start.Environment[key] = Environment.GetEnvironmentVariable(key);
            using var process = Process.Start(start) ?? throw new IOException("未能启动内嵌采集组件。");
            try
            {
                var stdout = ReadBoundedAsync(process.StandardOutput.BaseStream, 256 * 1024, ct);
                var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
                await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(ct)).ConfigureAwait(false);
                byte[] bytes = await stdout.ConfigureAwait(false);
                GcReply? reply = null;
                if (bytes.Length > 0)
                {
                    try { reply = JsonSerializer.Deserialize(bytes, OverlayJsonContext.Default.GcReply); }
                    catch (JsonException) { /* 组件崩溃或非 JSON 输出时，由退出码兜底为可重试 IO 错误。 */ }
                }
                if (reply?.NeedsConfiguration == true) throw new CaptureConfigurationException(reply.Problem ?? "需要重新配置采集账号。");
                if (process.ExitCode != 0 || reply?.Location is null) throw new IOException(reply?.Problem ?? $"采集组件异常退出（{process.ExitCode}）。");
                return reply.Location;
            }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
                    using var exitWait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { await process.WaitForExitAsync(exitWait.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                }
            }
        }
        finally
        {
            try
            {
                if (dir.Exists) dir.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"清理临时采集组件目录失败（{dir.Name}）：{ex.GetType().Name}");
            }
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > limit) throw new IOException("采集组件输出超过长度上限。");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    internal static Uri MetadataUri(ReplayLocation loc)
    {
        string domain = loc.Cluster is 413 or 415 or 417 ? "dota2.com.cn" : "valve.net";
        return new(string.Create(CultureInfo.InvariantCulture, $"http://replay{loc.Cluster}.{domain}/570/{loc.MatchId}_{loc.ReplaySalt}.meta.bz2"));
    }
}
