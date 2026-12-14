using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MidwayOverlay.Services;

// GSI 的观战帧不能区分直播和录像。只读当前会话新增的引擎播放消息，不保存控制台内容。
internal sealed partial class DotaReplayPlayback
{
    internal sealed class Playback(ulong matchId, bool confirmed)
    {
        internal ulong MatchId { get; } = matchId;
        internal volatile bool Confirmed = confirmed;
        internal bool Submitted { get; set; }
    }
    private Playback? _current;
    internal Playback? Current => Volatile.Read(ref _current);
    internal void Clear(Playback? expected) => Interlocked.CompareExchange(ref _current, null, expected);

    [GeneratedRegex(@"^(?:[\d/:.\- ]+)?\[(?:Demo|DemoFile|EngineServiceManager|Client)\]\s*(?<message>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex EngineLine();

    internal void ObserveLine(string line)
    {
        var m = EngineLine().Match(line);
        if (!m.Success) return;
        string message = m.Groups["message"].Value.Trim();
        const string request = "Requesting playback of ", playing = "Playing back demo: ";
        bool confirmed = message.StartsWith(playing,StringComparison.Ordinal);
        if (!confirmed && !message.StartsWith(request,StringComparison.Ordinal))
        {
            if (message.StartsWith("Demo playback finished",StringComparison.Ordinal) ||
                message.StartsWith("CDemoFile::Open: couldn't open file",StringComparison.Ordinal) ||
                (message.StartsWith("ReadDemoHeader:",StringComparison.Ordinal) && message.Contains("invalid",StringComparison.Ordinal)) ||
                message.EndsWith("unable to extract addons from file",StringComparison.Ordinal) ||
                message.StartsWith("CDemoPlayer::StartPlayback: ",StringComparison.Ordinal) ||
                message.StartsWith("can't playdemo ",StringComparison.Ordinal))
                Volatile.Write(ref _current,null);
            return;
        }
        string file = message[(confirmed ? playing.Length : request.Length)..];
        int tick = file.LastIndexOf(" at tick ",StringComparison.Ordinal);
        if (confirmed && tick >= 0) file=file[..tick];
        file = Path.GetFileName(file.Trim('\'','"').Replace('\\','/'));
        if (file.EndsWith(".dem",StringComparison.OrdinalIgnoreCase)) file=file[..^4];
        int salt = file.IndexOf('_');
        if (salt > 0 && uint.TryParse(file.AsSpan(salt+1),NumberStyles.None,CultureInfo.InvariantCulture,out _)) file=file[..salt];
        if (!ulong.TryParse(file,NumberStyles.None,CultureInfo.InvariantCulture,out var id) || id==0)
            Volatile.Write(ref _current,null);
        else if (confirmed && Current is { } active && active.MatchId==id)
            active.Confirmed=true;
        else Volatile.Write(ref _current,new Playback(id,confirmed));
    }

    internal async Task WatchAsync(string path, Action<string> notice, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        var bytes = new byte[16384];
        var line = new StringBuilder();
        bool skip = false, first = true;
        long offset = 0;
        DateTime? creation = null;
        string? lastNotice = null;
        void Status(string text) { if (lastNotice != text) { lastNotice=text; notice(text); } }
        try
        {
            do
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        if (creation!=null) Volatile.Write(ref _current,null);
                        first=false; creation=null; line.Clear(); offset=0; skip=false;
                        Status("等待游戏日志。请在 Dota 2 启动项添加 -condebug，重启后再播放录像。");
                        continue;
                    }
                    using var f = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    var created=File.GetCreationTimeUtc(path);
                    if (first) offset=f.Length; // 开启之前播放过的录像不构成本次证据。
                    else if (created!=creation || f.Length<offset) { offset=0; line.Clear(); skip=false; Volatile.Write(ref _current,null); }
                    first=false; creation=created; f.Position=offset;
                    Status("等待播放 Dota 2 录像。若未识别，请确认已添加启动项 -condebug。");
                    int n;
                    while ((n=await f.ReadAsync(bytes,ct).ConfigureAwait(false))>0)
                    {
                        foreach (byte b in bytes.AsSpan(0,n))
                        {
                            if (b=='\n') { if (!skip) ObserveLine(line.ToString()); line.Clear(); skip=false; }
                            else if (!skip && b!='\r') { if (line.Length<4096) line.Append((char)b); else skip=true; }
                        }
                        offset+=n;
                    }
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                {
                    Volatile.Write(ref _current,null);
                    // 暂时读不到时丢弃断档；恢复后从文件末尾等下一次播放，不重用旧消息。
                    first=true; creation=null; line.Clear(); offset=0; skip=false;
                    Status("无法读取游戏控制台日志，请检查文件权限。");
                }
            } while(await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { }
    }
}
