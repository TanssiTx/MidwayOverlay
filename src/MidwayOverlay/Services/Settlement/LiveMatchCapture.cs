using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>已验证的 GSI 事件建立赛后任务；每场只有一个获取者，网络和解析均不占用接收线程。</summary>
internal sealed class LiveMatchCapture : ILiveMatchCapture
{
    private sealed class Job(CaptureRun run)
    {
        public CaptureRun Run = run;
        public Task? Worker;
        public ulong? PlayingAccount;
        public string? LastState;
        public byte[]? LastFrame;
        public TaskCompletionSource? Wakeup;
    }

    private readonly string _app, _root, _context;
    private readonly MatchJournal _journal;
    private readonly MatchSettlementSource _decoder;
    private readonly HttpClient _cdn;
    private readonly ActivityCatalog _catalog;
    private readonly IMatchLocator _locator;
    private readonly Func<string?> _replayDirectory;
    private readonly Func<string?> _httpCacheDirectory;
    private readonly object _gate = new();
    private readonly Dictionary<ulong, Job> _jobs = [];
    private readonly HashSet<ulong> _unreadable = [];
    private string[] _inputs = [];
    private CaptureSettings _settings = new();
    private FileStream? _lease;
    private CancellationTokenSource? _enabled;
    private ulong? _lastMatch;
    private bool _disposed;
    private string _startupWarning = "";
    private bool IsUnconfiguredDefaultGc => !_locator.Configured && _locator is ValveMatchLocator;
    public string Status { get; private set; } = "已关闭";
    internal string DirectoryPath => _root;
    internal CaptureLog? Logbook { get; init; }
    public event Action<string>? StatusChanged;

    internal LiveMatchCapture(string app, MatchJournal journal, HttpClient cdn, ActivityCatalog catalog,
        IMatchLocator? locator = null, Func<string?>? replayDirectory = null, string context = "live",
        Func<string?>? httpCacheDirectory = null)
    {
        _app = app; _root = Path.Combine(app, "captures"); _context = context;
        _journal = journal; _cdn = cdn; _decoder = new(cdn); _catalog = catalog; _locator = locator ?? new ValveMatchLocator();
        _replayDirectory = replayDirectory ?? (() => GsiConfigInstaller.FindSteamRoot() is { } steam &&
            GsiConfigInstaller.FindDotaDirectory(steam) is { } dota ? Path.Combine(dota, "replays") : null);
        _httpCacheDirectory = httpCacheDirectory ?? (context == "live" ? PostGameCollector.DefaultDirectory : () => null);
    }

    private static void SignalWake(Job job) => job.Wakeup?.TrySetResult();

    private string Dir(ulong id) => Path.Combine(_root, id.ToString(CultureInfo.InvariantCulture));
    internal CaptureRun? Find(ulong id) { lock (_gate) return _jobs.GetValueOrDefault(id)?.Run; }
    public string? MatchStatus(ulong id)
    {
        lock (_gate)
        {
            if (_enabled is null) return null;
            return _jobs.TryGetValue(id, out var job) ? Label(job.Run) : null;
        }
    }
    private void Notify(string text)
    {
        Status = text + _startupWarning;
        StatusChanged?.Invoke(Status);
    }

    public void Enable(bool enabled)
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (!enabled)
            {
                var old = _enabled; _enabled = null;
                old?.Cancel();
                if (old is not null)
                    _ = Task.WhenAll(_jobs.Values.Select(j => j.Worker ?? Task.CompletedTask)).ContinueWith(_ => {
                        old.Dispose();
                        lock (_gate) if (_enabled is null && !_disposed && _jobs.Values.All(j => j.Worker is null))
                        { _lease?.Dispose(); _lease = null; }
                    }, TaskScheduler.Default);
                _lastMatch = null;
                Logbook?.Write("开关","已关闭自动采集。");
                foreach (var j in _jobs.Values) j.LastFrame = null;
                Notify("已关闭；已取得的文件和未完成任务均保留。");
                return;
            }
            if (_enabled is not null) return;
            try
            {
                Directory.CreateDirectory(_root);
                _settings = CaptureFiles.Settings(_app, _root);
                _lease ??= new FileStream(Path.Combine(_root,"writer.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                _inputs = new[] { _replayDirectory(), _settings.InputDirectory }.OfType<string>()
                    .Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                _startupWarning = "";
                foreach (var dir in Directory.EnumerateDirectories(_root))
                {
                    if (!ulong.TryParse(Path.GetFileName(dir), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                        _jobs.GetValueOrDefault(id)?.Worker is not null) continue;
                    string manifest = Path.Combine(dir, "run.json");
                    if (!File.Exists(manifest)) continue;
                    try
                    {
                        var r = CaptureFiles.Read(manifest, OverlayJsonContext.Default.CaptureRun);
                        if (r.MatchId != id || r.CaptureRunId == Guid.Empty || r.InputContext != _context || !Enum.IsDefined(r.Stage))
                            throw new InvalidDataException("任务与目录不符。");
                        if (IsUnconfiguredDefaultGc &&
                            (r.Stage == CaptureStage.NeedsConfiguration ||
                             (r.Stage == CaptureStage.Expired && r.Problem?.Contains("独立 Steam", StringComparison.Ordinal) == true)))
                        {
                            var now = DateTimeOffset.UtcNow;
                            r = r with
                            {
                                Stage = CaptureStage.WaitingForMetadata,
                                Problem = null,
                                AttemptsThisWindow = 0,
                                NextAttemptUtc = null,
                                RetryUntilUtc = r.RetryUntilUtc is { } u && u > now
                                    ? u
                                    : now.AddMinutes(Math.Min(_settings.ObservationMinutes, 5)),
                            };
                            CaptureFiles.Write(manifest, r, OverlayJsonContext.Default.CaptureRun);
                        }
                        _jobs[id] = new(r);
                        _unreadable.Remove(id);
                    }
                    catch (Exception e) when (IsFileProblem(e))
                    { _jobs.Remove(id); _unreadable.Add(id); _startupWarning = $" 有历史采集任务无法读取（如 {id}），原件已保留。"; }
                }
                _enabled = new();
                Logbook?.Write("开关","自动采集已开启，等待有效推送。");
                Notify("等待比赛。" + (_locator.Configured ? "已配置独立采集会话。" : "赛后将自动从本机 Steam 缓存或同场录像归档。"));
                foreach (var job in _jobs.Values) Schedule(job);
                var rescueToken = _enabled.Token;
                _ = Task.Run(() => ProbeLocalRescueAsync(rescueToken));
            }
            catch (Exception e) when (IsFileProblem(e) || e is CaptureConfigurationException or ArgumentException)
            {
                if (_enabled is null && _jobs.Values.All(j => j.Worker is null))
                {
                    _lease?.Dispose();
                    _lease = null;
                }
                Notify("采集未启动，请检查配置、目录权限或是否已打开另一份工具箱：" + e.Message);
                Logbook?.Write("错误",$"采集未能启动（{e.GetType().Name}），请检查选项中的错误提示。");
            }
        }
    }

    private static bool IsFileProblem(Exception e) => e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;

    internal void Observe(GameLiveSnapshot s, JsonElement payload, DateTimeOffset utc)
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (_enabled is null) { Logbook?.Write("接收","已收到有效推送；采集未开启或未能启动。",true); return; }
            try
            {
                byte[] frame = CaptureFiles.Frame(payload, utc);
                void Decision(string reason) => Logbook?.Frame(s,reason);
                bool end = s.GameState == "DOTA_GAMERULES_STATE_POST_GAME";
                bool other = s.NamesOtherActivity;
                ulong? activeMatch = _lastMatch is { } lm && _jobs.TryGetValue(lm, out var activeJob) && activeJob.Run.EndReceivedUtc is null ? lm : null;
                Job? job = null;
                if (s.MatchId is > 0 and var id && !_unreadable.Contains(id))
                {
                    _jobs.TryGetValue(id, out job);
                    // 活动模式有时缺活动名。先记录本人有编号的候选局，只有实际活动表能确认并生成迷乱奇境战报。
                    if (job is null && !other && s.IsLocalParticipant != false && !(end && activeMatch is { } current && current != id))
                    {
                        job = new(new CaptureRun { CaptureRunId = Guid.NewGuid(), MatchId = id, DiscoveredUtc = utc,
                            Trigger = _context == "live" ? "authenticated-gsi" : "test-gsi-replay", InputContext = _context,
                            ParticipantSeen = s.IsLocalParticipant == true,
                            LocalSlot = s.IsLocalParticipant == true ? s.PlayerSlot : null, LocalHero = s.IsLocalParticipant == true ? s.HeroId : null });
                        Directory.CreateDirectory(Dir(id));
                        Save(job, job.Run);
                        _jobs.Add(id, job);
                    }
                }
                bool numbered = job is not null;
                if (s.MatchId is null && activeMatch is { } previous && s.IsLocalParticipant != false) _jobs.TryGetValue(previous, out job);
                string dir = job is null ? _root : Dir(job.Run.MatchId);
                CaptureFiles.AppendLine(Path.Combine(dir,"gsi.ndjson"), frame, 2 * 1024 * 1024);
                if (job is null)
                {
                    Decision(s.MatchId is null ? "缺少有效比赛号，不触发。" : other ? "非目标活动，不触发。" :
                        s.IsLocalParticipant == false ? "非参赛视角，不触发。" : "无法关联当前任务，不触发。");
                    return;
                }
                if (s.GameState is { } state && state != job.LastState)
                {
                    CaptureFiles.AppendLine(Path.Combine(dir,"transitions.ndjson"), frame, 2 * 1024 * 1024);
                    job.LastState = state;
                }
                if (!numbered) { Decision("缺少同场编号，不触发。"); return; }
                if (s.IsLocalParticipant == false || other) { Decision("非参赛视角或非目标活动，不触发。"); return; }
                if (s.IsLocalParticipant != true && !job.Run.ParticipantSeen) { Decision("尚无本人参赛证据，不触发。"); return; }
                if (job.Run.EndReceivedUtc is not null)
                {
                    string after = Path.Combine(dir,"after-end.json");
                    if (!File.Exists(after)) CaptureFiles.Atomic(after, frame);
                    Decision("本场已处理过结束信号，不重复触发。");
                    return;
                }
                if (job.Run.LocalSlot is { } knownSlot && s.PlayerSlot is { } slot && knownSlot != slot ||
                    job.Run.LocalHero is { } knownHero && s.HeroId is { } hero && knownHero != hero)
                { Decision("英雄或槽位与此前记录冲突，不触发。"); return; }
                if (!end || _lastMatch is null) _lastMatch = job.Run.MatchId;
                job.PlayingAccount ??= payload.Prop("provider").Id("steamid");
                var identified = job.Run with { ParticipantSeen = true, LocalSlot = job.Run.LocalSlot ?? s.PlayerSlot, LocalHero = job.Run.LocalHero ?? s.HeroId };
                if (!end)
                {
                    Decision("等待明确的赛后状态。");
                    if (identified != job.Run) Save(job, identified);
                    job.LastFrame = frame;
                    return;
                }
                if (job.LastFrame is not null) CaptureFiles.Atomic(Path.Combine(dir,"before-end.json"), job.LastFrame);
                _lastMatch = null;
                Save(job, identified with { EndReceivedUtc = utc, RetryUntilUtc = utc.AddMinutes(_settings.ObservationMinutes), Stage = CaptureStage.EndObserved });
                Decision("满足触发条件，准备获取结算。");
                Schedule(job);
                CaptureFiles.Atomic(Path.Combine(dir,"end.json"), frame);
                job.LastFrame = null;
            }
            catch (Exception e) when (IsFileProblem(e))
            { Logbook?.Write("错误",$"写入采集证据失败（{e.GetType().Name}），请检查目录权限或剩余空间。",true); Notify("无法保存本机采集证据：" + e.Message); }
        }
    }

    private void Save(Job job, CaptureRun next)
    {
        lock (_gate)
        {
            CaptureFiles.Write(Path.Combine(Dir(next.MatchId),"run.json"), next, OverlayJsonContext.Default.CaptureRun);
            bool changed = next.Stage != job.Run.Stage || next.Problem != job.Run.Problem || next.Stage == CaptureStage.Discovered;
            job.Run = next;
            if (changed && _enabled is not null)
                Logbook?.Write("进度",$"比赛 {next.MatchId} · 第 {next.Attempts} 次尝试 · " +
                    (next.Problem is null ? Label(next) : next.Stage == CaptureStage.NeedsConfiguration ? "需要配置独立采集会话；仍可读取同场本地文件。" :
                    $"{Label(next with {Problem = null})} 具体原因见本场 attempts.ndjson。"),true);
            if (changed && _enabled is not null) Notify($"比赛 {next.MatchId} · " + Label(next));
        }
    }

    private static string Label(CaptureRun r) => r.Stage switch {
        CaptureStage.Discovered => "已发现比赛，等待赛后信号。", CaptureStage.EndObserved => "已收到赛后信号。",
        CaptureStage.WaitingForLocation => "等待 Valve 提供下载位置。", CaptureStage.WaitingForMetadata => "等待赛后元数据。",
        CaptureStage.RawSaved => "原件已保存，正在核对活动结算。", CaptureStage.Archived => "已归档，可在战报中离线查看。",
        CaptureStage.Expired => "观察期内未取得完整结算。" + (r.Problem ?? "可在 Dota 2 打开本场赛后详情页自动补采。"),
        CaptureStage.NeedsConfiguration => r.Problem ?? "下载需要配置。",
        _ => "采集未完成：" + r.Problem };

    // 调用者持有 _gate。快速开关时，旧任务退出后才允许同号任务用新配置继续。
    private void Schedule(Job job)
    {
        if (_enabled is null || job.Worker is not null || job.Run.EndReceivedUtc is null ||
            job.Run.Stage is CaptureStage.Archived or CaptureStage.Expired or CaptureStage.Error) return;
        var ct = _enabled.Token;
        job.Worker = Task.Run(async () =>
        {
            try { await WorkAsync(job, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                string message = SafeReason(ex);
                try { Save(job, job.Run with { Stage = CaptureStage.Error, Problem = message }); }
                catch (Exception write) when (IsFileProblem(write)) { lock (_gate) Notify("无法保存采集任务：" + write.Message); }
            }
            finally
            {
                lock (_gate)
                {
                    job.Worker = null;
                    if (ct.IsCancellationRequested && !_disposed && _enabled is not null && _enabled.Token != ct) Schedule(job);
                }
            }
        });
    }

    public void Retry()
    {
        lock (_gate)
        {
            if (_enabled is null) { Enable(true); return; }
            foreach (var job in _jobs.Values)
            {
                if (job.Worker is not null)
                {
                    job.Run = job.Run with { NextAttemptUtc = null };
                    SignalWake(job);
                    continue;
                }
                if (job.Run.Stage is not (CaptureStage.Expired or CaptureStage.Error or CaptureStage.NeedsConfiguration)) continue;
                bool clearFailedRaw = job.Run.Stage == CaptureStage.Error;
                if (clearFailedRaw)
                {
                    string receipt = Path.Combine(Dir(job.Run.MatchId), "incoming.json");
                    try { if (File.Exists(receipt)) File.Delete(receipt); }
                    catch (Exception e) when (IsFileProblem(e)) { }
                }
                Save(job, job.Run with { Stage = CaptureStage.EndObserved, AttemptsThisWindow = 0, NextAttemptUtc = null,
                    Raw = clearFailedRaw ? null : job.Run.Raw,
                    RetryUntilUtc = DateTimeOffset.UtcNow.AddMinutes(_settings.ObservationMinutes), Problem = null });
                Schedule(job);
            }
        }
    }

    internal bool TryWakeOrPromoteForCache(ulong matchId)
    {
        lock (_gate)
        {
            if (_disposed || _enabled is null || !_jobs.TryGetValue(matchId, out var job)) return false;
            if (job.Run.Stage == CaptureStage.Archived) return true;
            if (job.Worker is not null)
            {
                job.Run = job.Run with { NextAttemptUtc = null };
                SignalWake(job);
                return true;
            }
            var now = DateTimeOffset.UtcNow;
            Save(job, job.Run with
            {
                EndReceivedUtc = job.Run.EndReceivedUtc ?? now,
                RetryUntilUtc = now.AddMinutes(_settings.ObservationMinutes),
                AttemptsThisWindow = 0,
                NextAttemptUtc = null,
                Stage = CaptureStage.EndObserved,
                Problem = null,
            });
            Schedule(job);
            return true;
        }
    }

    internal void NotifyCacheBackfilled(ulong matchId)
    {
        lock (_gate)
        {
            if (!_disposed && _enabled is not null && !_jobs.ContainsKey(matchId) &&
                _jobs.Values.All(j => j.Worker is null))
                Notify($"已从本机 Steam 缓存导入比赛 {matchId}，可在战报中离线查看。");
        }
    }

    private void ProbeLocalRescueAsync(CancellationToken ct)
    {
        ulong[] candidates;
        string[] inputs;
        lock (_gate)
        {
            if (_disposed || _enabled is null) return;
            inputs = _inputs;
            candidates = _jobs.Values
                .Where(j => j.Worker is null && j.Run.Stage != CaptureStage.Archived)
                .Select(j => j.Run.MatchId)
                .ToArray();
        }
        if (candidates.Length == 0) return;
        string? cacheRoot = _httpCacheDirectory();
        foreach (ulong id in candidates)
        {
            if (ct.IsCancellationRequested) return;
            bool found = inputs.Any(dir => CaptureFiles.Candidates(dir, id).Any()) ||
                         SteamPostGameCache.FindCandidates(cacheRoot, id).Any();
            if (found) TryWakeOrPromoteForCache(id);
        }
    }

    private async Task WaitNextAttemptAsync(Job job, TimeSpan delay, CancellationToken ct)
    {
        TaskCompletionSource wake;
        lock (_gate)
        {
            if (job.Run.NextAttemptUtc is null) return;
            wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            job.Wakeup = wake;
        }
        try
        {
            await Task.WhenAny(Task.Delay(delay, ct), wake.Task).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(job.Wakeup, wake)) job.Wakeup = null;
            }
        }
        ct.ThrowIfCancellationRequested();
    }

    private static string SafeReason(Exception ex) => ex switch {
        OperationCanceledException or TimeoutException => "本次获取超时。",
        CaptureConfigurationException or IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException => ex.Message,
        HttpRequestException h => h.StatusCode is { } code ? $"元数据服务器返回 HTTP {(int)code}。" : "无法连接元数据服务器。",
        _ => $"采集异常（{ex.GetType().Name}）。" };

    private async Task WorkAsync(Job job, CancellationToken ct)
    {
        string dir = Dir(job.Run.MatchId), receipt = Path.Combine(dir,"incoming.json");
        var settings = _settings;
        var inputs = _inputs;
        var seen = new HashSet<(string, long, long)>();
        var rejectedCdnUris = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? gcProblem = null;
        string? lastArchiveFailure = null;
        bool lastArchiveDefinitiveNonMidway = false;
        long started = Stopwatch.GetTimestamp();
        void Log(string step, string result)
        {
            var entry = new CaptureAttempt(DateTimeOffset.UtcNow, job.Run.Attempts, step, result, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            using var buffer = new MemoryStream();
            using (var w = new Utf8JsonWriter(buffer)) JsonSerializer.Serialize(w, entry, OverlayJsonContext.Default.CaptureAttempt);
            CaptureFiles.AppendLine(Path.Combine(dir,"attempts.ndjson"), buffer.ToArray());
        }
        async Task<bool> Archive(CaptureInput raw)
        {
            Save(job, job.Run with { Raw = raw, FirstRawUtc = job.Run.FirstRawUtc ?? raw.ReceivedUtc, Stage = CaptureStage.RawSaved, Problem = null });
            File.Delete(receipt);
            ct.ThrowIfCancellationRequested();
            MatchReport report;
            try
            {
                using var f = File.OpenRead(Path.Combine(dir,raw.File));
                report = await _decoder.ImportAsync(f, raw.Source == "local-demo" ? "match.dem" : "match.meta", ct).ConfigureAwait(false);
                if (report.MatchId != job.Run.MatchId || report.Coverage != ReportCoverage.Detailed || !report.IsConfirmedMidway ||
                    report.Source is not (ReportSource.Metadata or ReportSource.Replay) || report.ActivityTable is null)
                    throw new InvalidDataException("原件比赛号、格式或活动表与目标不符。");
                if (job.Run.Location is { } loc)
                {
                    foreach (var p in loc.Players)
                        if (!report.Players.Any(r => r.Slot == p.Slot && (r.HeroId == 0 || r.HeroId == p.HeroId)))
                            throw new InvalidDataException("GC 与活动结算的玩家槽位或英雄不一致。");
                    report = report with { Players = report.Players.Select(p => loc.Players.FirstOrDefault(x => x.Slot == p.Slot) is { } gc
                        ? p with { HeroId = gc.HeroId, Level = p.Level ?? gc.Level } : p).ToArray() };
                }
            }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException or FormatException or InvalidOperationException)
            {
                string reason = SafeReason(e);
                lastArchiveFailure = reason;
                lastArchiveDefinitiveNonMidway = e is NotSupportedException ||
                    reason.Contains("不属于迷乱奇境", StringComparison.Ordinal) ||
                    reason.Contains("未包含活动结算表", StringComparison.Ordinal);
                Log("decode:" + raw.File, reason);
                Save(job, job.Run with { Stage = CaptureStage.WaitingForMetadata, Raw = null, Problem = reason });
                return false;
            }
            CaptureFiles.Atomic(Path.Combine(dir, "activity.vbkv"), report.ActivityTable!);
            report = MetadataRoster.Resolve(report, _catalog) with { CaptureRunId = job.Run.CaptureRunId, CatalogBuildAtImport = _catalog.Build };
            var saved = await _journal.ArchiveCaptureAsync(report, job.Run, ct).ConfigureAwait(false);
            // 历史页允许手动补全；保留本次来源实际解出的结果，不被以后查询的同号战报覆盖。
            CaptureFiles.Write(Path.Combine(dir,"report.json"),report,OverlayJsonContext.Default.MatchReport);
            var missing = report.Players.SelectMany(p => p.Items).SelectMany(i => new[] { i.Key }
                .Concat((i.Affixes ?? []).SelectMany(a => new[] { a.Key, a.EldritchKey })))
                .Concat(report.Players.SelectMany(p => p.Abilities.Select(a => a.Key)))
                .OfType<string>().Where(k => k.Length > 0 && _catalog.Find(k) is null).Distinct().ToArray();
            Log("archive", "已校验并写入本机战报 " + saved.Id.ToString("N"));
            Save(job, job.Run with { Stage = CaptureStage.Archived, ArchivedUtc = DateTimeOffset.UtcNow, ReportId = saved.Id,
                NextAttemptUtc = null, UnmappedKeys = missing, Problem = null });
            return true;
        }

        ct.ThrowIfCancellationRequested();
        try
        {
            CaptureInput? pending = File.Exists(receipt) ? CaptureFiles.Read(receipt, OverlayJsonContext.Default.CaptureInput) : job.Run.Raw;
            if (pending is not null)
            {
                CaptureFiles.FinishReceipt(dir, pending);
                using (var f = File.OpenRead(Path.Combine(dir,pending.File)))
                    if (Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(f,ct).ConfigureAwait(false)) != pending.Sha256)
                        throw new InvalidDataException("恢复时原件的 SHA-256 与回执不符。");
                if (await Archive(pending).ConfigureAwait(false)) return;
            }
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            Log("recover", SafeReason(e));
            try { if (File.Exists(receipt)) File.Delete(receipt); } catch (Exception del) when (IsFileProblem(del)) { }
            Save(job, job.Run with { Stage = CaptureStage.WaitingForMetadata, Raw = null, Problem = SafeReason(e) });
        }
        async Task<bool> TryLocalAndHttpCacheAsync()
        {
            foreach (string input in inputs)
            {
                try
                {
                    foreach (string path in CaptureFiles.Candidates(input, job.Run.MatchId))
                    {
                        ct.ThrowIfCancellationRequested();
                        var info = new FileInfo(path);
                        long length = info.Length, modified = info.LastWriteTimeUtc.Ticks;
                        if (seen.Contains((path, length, modified))) continue;
                        bool demo = info.Name.Contains(".dem", StringComparison.OrdinalIgnoreCase);
                        try
                        {
                            // Windows 共享方式拒绝已有或后来的写入者；再核对大小和修改时间，永远只解码自己的完整副本。
                            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
                            var raw = await CaptureFiles.ReceiveAsync(dir, source, demo ? "local-demo" : "local-meta", path, length,
                                demo ? 1024L * 1024 * 1024 : 8 * 1024 * 1024, _context != "live" || input == settings.InputDirectory ? true : null,
                                () => { info.Refresh(); if (info.Length != length || info.LastWriteTimeUtc.Ticks != modified)
                                    throw new IOException("候选文件仍在写入。"); }, ct).ConfigureAwait(false);
                            if (await Archive(raw).ConfigureAwait(false)) return true;
                            seen.Add((path, length, modified));
                        }
                        catch (Exception e) when (IsFileProblem(e) && job.Run.Raw is null && !File.Exists(receipt))
                        { Log("local:" + info.Name, SafeReason(e)); }
                    }
                }
                catch (Exception e) when (IsFileProblem(e) && job.Run.Raw is null && !File.Exists(receipt)) { Log("local", SafeReason(e)); }
            }

            string? cacheRoot = _httpCacheDirectory();
            if (!string.IsNullOrWhiteSpace(cacheRoot))
            {
                foreach (var (cachePath, slice) in SteamPostGameCache.FindCandidates(cacheRoot, job.Run.MatchId))
                {
                    ct.ThrowIfCancellationRequested();
                    var info = new FileInfo(cachePath);
                    if (!info.Exists) continue;
                    long fileLen = info.Length, modified = info.LastWriteTimeUtc.Ticks;
                    if (seen.Contains((cachePath, slice.BodyLength, modified))) continue;
                    try
                    {
                        using var source = new FileStream(cachePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, true);
                        var verified = SteamPostGameCache.TryInspect(source, job.Run.MatchId, throwOnIncomplete: true);
                        if (verified is null) continue;
                        using var sliceStream = new SteamPostGameCache.SlicedReadStream(source, verified.BodyOffset, verified.BodyLength);
                        var raw = await CaptureFiles.ReceiveAsync(dir, sliceStream, "steam-httpcache", cachePath, verified.BodyLength,
                            8 * 1024 * 1024, _context != "live" ? true : false,
                            () => { info.Refresh(); if (!info.Exists || info.Length != fileLen)
                                throw new IOException("候选缓存文件仍在更新。"); }, ct).ConfigureAwait(false);
                        if (job.Run.Location is null)
                            Save(job, job.Run with
                            {
                                Location = new ReplayLocation(verified.MatchId, verified.Cluster, verified.ReplaySalt, []),
                                LocationSource = "steam-httpcache",
                            });
                        if (await Archive(raw).ConfigureAwait(false)) return true;
                        seen.Add((cachePath, verified.BodyLength, modified));
                    }
                    catch (Exception e) when (IsFileProblem(e) && job.Run.Raw is null && !File.Exists(receipt))
                    { Log("httpcache:" + info.Name, SafeReason(e)); }
                }
            }
            return false;
        }

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var now = DateTimeOffset.UtcNow;
            if (job.Run.RetryUntilUtc is not { } until || until <= now || job.Run.AttemptsThisWindow >= settings.MaxAttempts)
            {
                if (await TryLocalAndHttpCacheAsync().ConfigureAwait(false)) return;
                Log("stop", "观察期或重试次数已用完。");
                Save(job, job.Run with { Stage = CaptureStage.Expired, NextAttemptUtc = null }); return;
            }
            if (job.Run.NextAttemptUtc is { } next && next > now)
            { await WaitNextAttemptAsync(job, (next < until ? next : until) - now, ct).ConfigureAwait(false); continue; }
            started = Stopwatch.GetTimestamp();
            Save(job, job.Run with { Attempts = job.Run.Attempts + 1, AttemptsThisWindow = job.Run.AttemptsThisWindow + 1,
                FirstAttemptUtc = job.Run.FirstAttemptUtc ?? now, NextAttemptUtc = null });
            Log("begin", "先检查本地输入与 Steam 赛后缓存。");
            if (await TryLocalAndHttpCacheAsync().ConfigureAwait(false)) return;

            if (job.Run.Location is null && IsUnconfiguredDefaultGc)
            {
                Log("steam-httpcache", "暂未发现本场赛后缓存或录像，等待 Dota 2 结算页写入缓存。");
                Save(job, job.Run with { Stage = CaptureStage.WaitingForMetadata, Problem = null });
            }
            else
            {
                try
                {
                    if (job.Run.Location is null)
                    {
                        if (gcProblem is not null) throw new CaptureConfigurationException(gcProblem);
                        Save(job, job.Run with { Stage = CaptureStage.WaitingForLocation });
                        using var deadline = Deadline(settings, until, ct);
                        var location = await _locator.LocateAsync(job.Run.MatchId, job.PlayingAccount, deadline.Token).ConfigureAwait(false);
                        if (location.MatchId != job.Run.MatchId || location.Cluster == 0 || location.ReplaySalt == 0)
                            throw new InvalidDataException("下载位置与比赛不符。");
                        Save(job, job.Run with { Location = location, LocationSource = _locator.Source, Stage = CaptureStage.WaitingForMetadata, Problem = null });
                        Log(_locator.Source, "已取得同号下载位置。");
                    }
                    Uri uri = ValveMatchLocator.MetadataUri(job.Run.Location!);
                    if (rejectedCdnUris.TryGetValue(uri.AbsoluteUri, out string? rejectedReason))
                    {
                        Log("CDN", "跳过已确认非迷乱奇境或不支持版本的元数据：" + rejectedReason);
                        Save(job, job.Run with { Stage = CaptureStage.Expired, NextAttemptUtc = null, Problem = rejectedReason });
                        return;
                    }
                    using var download = Deadline(settings, until, ct);
                    using var response = await _cdn.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, download.Token).ConfigureAwait(false);
                    if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("元数据暂不可用。", null, response.StatusCode);
                    using var body = await response.Content.ReadAsStreamAsync(download.Token).ConfigureAwait(false);
                    var raw = await CaptureFiles.ReceiveAsync(dir, body, "valve-cdn", uri.AbsoluteUri, response.Content.Headers.ContentLength,
                        8 * 1024 * 1024, _context != "live", null, download.Token).ConfigureAwait(false);
                    lastArchiveFailure = null;
                    lastArchiveDefinitiveNonMidway = false;
                    if (await Archive(raw).ConfigureAwait(false)) return;
                    if (lastArchiveDefinitiveNonMidway && lastArchiveFailure is not null)
                    {
                        rejectedCdnUris[uri.AbsoluteUri] = lastArchiveFailure;
                        Log("stop", "该场 CDN 元数据已确认不含迷乱奇境活动结算或版本不受支持，停止重复下载。");
                        Save(job, job.Run with { Stage = CaptureStage.Expired, NextAttemptUtc = null, Problem = lastArchiveFailure });
                        return;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception e) when (job.Run.Raw is null && !File.Exists(receipt) &&
                    e is CaptureConfigurationException or HttpRequestException or IOException or TimeoutException or OperationCanceledException or InvalidDataException)
                {
                    string reason = SafeReason(e);
                    if (e is CaptureConfigurationException) gcProblem = reason;
                    Log(job.Run.Location is null ? _locator.Source : "CDN", reason);
                    Save(job, job.Run with { Stage = gcProblem is not null ? CaptureStage.NeedsConfiguration :
                        job.Run.Location is null ? CaptureStage.WaitingForLocation : CaptureStage.WaitingForMetadata, Problem = reason });
                }
            }
            int delaySeconds = job.Run.Location is null && IsUnconfiguredDefaultGc && job.Run.AttemptsThisWindow <= 10
                ? Math.Min(settings.RetrySeconds, 3)
                : settings.RetrySeconds;
            Save(job, job.Run with { NextAttemptUtc = DateTimeOffset.UtcNow.AddSeconds(delaySeconds) });
        }
    }

    private static CancellationTokenSource Deadline(CaptureSettings settings, DateTimeOffset until, CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        source.CancelAfter(TimeSpan.FromSeconds(Math.Clamp((until-DateTimeOffset.UtcNow).TotalSeconds, 0, settings.RequestTimeoutSeconds)));
        return source;
    }

    public void Dispose()
    {
        Task[] workers;
        CancellationTokenSource? enabled;
        FileStream? lease;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            enabled = _enabled;
            _enabled = null;
            lease = _lease;
            _lease = null;
            enabled?.Cancel();
            workers = _jobs.Values.Select(j => j.Worker ?? Task.CompletedTask).ToArray();
        }
        Task.WhenAll(workers).GetAwaiter().GetResult();
        enabled?.Dispose();
        lease?.Dispose();
    }
}
