using System.Globalization;
using System.Text.Json;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

// 只有同号播放记录可以把 GSI 帧交给录像采集，实战不依赖此服务或日志读取。
internal sealed class ReplayGsiVerifier(string app, MatchSettlementSource decoder, Func<string?> replayDirectory, CaptureLog log, MatchJournal journal) : IDisposable
{
    private readonly object _gate = new();
    private readonly HashSet<ulong> _started = [];
    private readonly HashSet<Task> _workers = [];
    private CancellationTokenSource? _session;
    private volatile DotaReplayPlayback? _playback;
    private DotaReplayPlayback.Playback? _playing;
    internal string DirectoryPath => Path.Combine(app,"replay-verification");
    internal event Action<string>? Changed;

    internal void Enable(bool enabled)
    {
        lock (_gate)
        {
            if (enabled == (_session is not null)) return;
            if (enabled)
            {
                _session = new();
                var playback = _playback = new DotaReplayPlayback();
                try
                {
                    if (replayDirectory() is { } directory && Path.GetDirectoryName(directory) is { } dota)
                        Track(playback.WatchAsync(Path.Combine(dota,"console.log"), text => {
                            lock (_gate) if (_playback==playback) Tell(text);
                        }, _session.Token));
                    else Tell("未找到 Dota 2 游戏目录，无法识别录像播放。");
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                { Tell("无法读取 Dota 2 游戏目录，录像采集未就绪。"); }
            }
            else
            {
                var old = _session!;
                _session = null;
                _playback = null;
                old.Cancel();
                _ = Task.WhenAll(_workers).ContinueWith(_ => old.Dispose(),TaskScheduler.Default);
            }
            _started.Clear(); _playing=null;
            if (!enabled) Tell("录像采集已关闭。");
        }
    }
    private void Tell(string text)
    {
        log.Write("录像采集(beta)",text,true);
        Changed?.Invoke(text);
    }

    private void Track(Task worker)
    {
        _workers.Add(worker);
        _ = worker.ContinueWith(t=> { lock (_gate) _workers.Remove(t); },TaskScheduler.Default);
    }

    internal bool TryObserve(GameLiveSnapshot s)
    {
        var playback = _playback;
        if (playback?.Current is not { } observed) return false;
        if (s.IsMenu || s.GameState == "DOTA_GAMERULES_STATE_DISCONNECT" || s.MatchId != observed.MatchId)
        {
            if (Interlocked.CompareExchange(ref _playing,null,observed)==observed) playback.Clear(observed);
            return false;
        }
        // 播放请求须有观战视角佐证；实战和未知身份帧不等待录像任务。
        bool end=s.GameState=="DOTA_GAMERULES_STATE_POST_GAME";
        if (!observed.Confirmed && !s.IsSpectatorView &&
            !(end && s.IsLocalParticipant is null && Volatile.Read(ref _playing)==observed))
        {
            Interlocked.CompareExchange(ref _playing,null,observed);
            return false;
        }
        lock (_gate)
        {
            if (_session is null || _playback != playback || !ReferenceEquals(playback.Current,observed)) return false;
            ulong id=observed.MatchId;
            if (s.GameState == "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS")
            {
                if (_playing != observed) Tell($"正在观看录像 {id}，等待赛后结算。");
                _playing=observed;
            }
            if (!end || observed.Submitted || _started.Contains(id)) return true;
            if (_playing != observed) { Tell($"录像 {id} 已到赛后，请从结算前重新播放。"); return true; }
            _started.Add(id);
            observed.Submitted=true;
            Tell($"收到比赛 {id} 的赛后信号，正在核对同号本地文件。");
            var ct = _session.Token;
            var worker = Task.Run(async () => {
                if (!await CheckAsync(id,ct).ConfigureAwait(false))
                    lock (_gate) if (!ct.IsCancellationRequested) _started.Remove(id);
            });
            Track(worker);
            return true;
        }
    }

    private async Task<bool> CheckAsync(ulong id,CancellationToken ct)
    {
        string reason = "未找到同号的完整录像或元数据。请先在 Dota 2 中下载录像。";
        try
        {
            var paths = new List<string?> { replayDirectory() };
            var config = Path.Combine(app,"live-capture.json");
            if (File.Exists(config))
                paths.Add(CaptureFiles.Read(config,OverlayJsonContext.Default.CaptureSettings).InputDirectory);
            foreach (var folder in paths.OfType<string>().Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var file in CaptureFiles.Candidates(folder,id))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    // Windows 读共享排斥正在写入的句柄，核验期间输入不能被覆盖、改写或删除。
                    using var input = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
                    var report = await decoder.ImportAsync(input,Path.GetFileName(file),ct).ConfigureAwait(false);
                    if (report.MatchId != id || !report.IsConfirmedMidway || report.Coverage != ReportCoverage.Detailed ||
                        report.Source is not (ReportSource.Metadata or ReportSource.Replay))
                        throw new InvalidDataException("文件不是同一场迷乱奇境的完整结算。");
                    lock (_gate)
                    {
                        ct.ThrowIfCancellationRequested();
                        Directory.CreateDirectory(DirectoryPath);
                        CaptureFiles.Write(Path.Combine(DirectoryPath,id.ToString(CultureInfo.InvariantCulture)+".json"),report,OverlayJsonContext.Default.MatchReport);
                    }
                    try { await journal.ImportVerifiedReplayAsync(report,ct).ConfigureAwait(false); }
                    catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
                    {
                        lock (_gate) if (!ct.IsCancellationRequested) Tell($"比赛 {id} 已保存核验文件，但未能导入历史：{e.Message}");
                        return false;
                    }
                    lock (_gate) if (!ct.IsCancellationRequested)
                        Tell($"录像 {id} 已采集：{report.Players.Length} 名队员，{report.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0)} 条强化。已导入战报历史。");
                    return true;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException)
                { reason=e.Message; }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
        catch (Exception e) { reason=$"无法完成核验（{e.GetType().Name}）。"; }
        lock (_gate) if (!ct.IsCancellationRequested) Tell($"比赛 {id} 核验未完成：{reason}");
        return false;
    }

    public void Dispose()
    {
        Task[] tasks;
        lock (_gate) { Enable(false); tasks=_workers.ToArray(); }
        Task.WhenAll(tasks).GetAwaiter().GetResult();
    }
}
