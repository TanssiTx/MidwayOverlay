using System.Diagnostics;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>按比赛归档。文件更改按到达顺序串行执行，网络查询不占用写入队列。</summary>
public sealed class MatchJournal : IMatchRecorder
{
    private readonly IMatchSettlementSource _source;
    private readonly string? _directory;
    private readonly string? _catalogBuild;
    private static readonly Lazy<ActivityCatalog> EmbeddedCatalog = new(() => new(new EmbeddedFullPackDataProvider().LoadPack()));
    private readonly ActivityCatalog? _catalog;
    private ActivityCatalog Catalog => _catalog ?? EmbeddedCatalog.Value;
    private readonly Dictionary<Guid, MatchRun> _runs = [];
    private MatchRun[] _visible = [];
    private Guid? _active;
    private readonly object _queue = new();
    private Task _tail = Task.CompletedTask;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _operations;
    private Task? _shutdown;
    private bool _closing;
    private bool _seenGap;
    private const string PostGame = "DOTA_GAMERULES_STATE_POST_GAME";
    public string StartupNotice { get; private set; } = "";
    /// <summary>历史记录读入内存后完成；新到的写入排在读取之后。</summary>
    public Task Ready { get; }
    public IReadOnlyList<MatchRun> Runs => Volatile.Read(ref _visible);
    public event Action? Changed;

    public MatchJournal(IMatchSettlementSource source, string? directory, string? catalogBuild = null, ActivityCatalog? catalog = null)
    {
        _source = source;
        _catalog = catalog;
        _catalogBuild = catalog?.Build ?? catalogBuild;
        _directory = directory is null ? null : Path.Combine(directory, "matches");
        Ready = _directory is null ? Task.CompletedTask : Task.Run(Load);
        _tail = Ready;
    }

    private void Load()
    {
        if (_directory is null || !Directory.Exists(_directory)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
            {
                try
                {
                    using var input = File.OpenRead(file);
                    var run = JsonSerializer.Deserialize(input, OverlayJsonContext.Default.MatchRun);
                    if (run is null || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id) ||
                        id != run.Id || run.Timeline is null || !Enum.IsDefined(run.Phase) ||
                        (run.Report is { } r && (r.MatchId != run.MatchId && !(run.Phase==RunPhase.Reference && run.MatchId is null &&
                            r.MatchId==0 && WebsitePublicationCodec.ValidId(r.PublicationId)) || r.Players is null || r.Rounds is null || r.Accolades is null)))
                        throw new InvalidDataException("战报内容与文件不符。");
                    if (run.Report is { Source: ReportSource.Metadata, Coverage: ReportCoverage.Detailed } metadata)
                        run = RestoreMetadata(run, metadata);
                    _runs.Add(run.Id, run.Phase == RunPhase.Recording
                        ? run with { Phase = RunPhase.Interrupted, Notice = "上次记录已中断，等待同局恢复或补全结算。" } : run);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                {
                    Trace.TraceWarning($"无法读取战报 {Path.GetFileName(file)}：{e.GetType().Name}");
                    StartupNotice = "有本地战报无法读取。原文件已保留，其他记录仍可使用。";
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"无法读取战报目录：{e.Message}");
            StartupNotice = "无法读取本地战报目录，请检查文件权限。";
        }
        Publish();
    }

    private Task<T> Write<T>(Func<T> work)
    {
        lock (_queue)
        {
            var next = _tail.ContinueWith(_ => work(), CancellationToken.None,
                TaskContinuationOptions.None, TaskScheduler.Default);
            _tail = next;
            return next;
        }
    }

    // 所有已接受的调用（包括尚在查网或解析录像的调用）都由关闭流程等待。
    private async Task<T> Run<T>(Func<Task<T>> operation)
    {
        lock (_queue)
        {
            if (_closing) throw new OperationCanceledException("战报记录器已关闭。", new CancellationToken(true));
            _operations++;
        }
        try { return await operation().ConfigureAwait(false); }
        finally
        {
            lock (_queue)
                if (--_operations == 0 && _closing) _drained.TrySetResult();
        }
    }

    public Task ObserveAsync(GameLiveSnapshot snapshot, BuildPlan? referencePlan, bool lookupAfterMatch) =>
        ObserveAsync(snapshot, referencePlan, lookupAfterMatch, default);

    public Task ObserveAsync(GameLiveSnapshot snapshot, BuildPlan? referencePlan, bool lookupAfterMatch,
        CancellationToken lookupCancellation) => Run(async () =>
    {
        // 关闭自动查询不应中断本机实况的写入。
        var fetch = await Write(() => Record(snapshot, referencePlan, lookupAfterMatch && !lookupCancellation.IsCancellationRequested)).ConfigureAwait(false);
        foreach (var id in fetch)
        {
            if (lookupCancellation.IsCancellationRequested) break;
            try { await FetchAndMergeAsync(id, lookupCancellation).ConfigureAwait(false); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested || lookupCancellation.IsCancellationRequested) { break; }
            catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or JsonException or TimeoutException or NotSupportedException)
            {
                await Write(() =>
                {
                    var run = ByMatch(id);
                    if (run is not null && run.Report?.Coverage != ReportCoverage.Detailed)
                        Save(run with { Notice = $"未能补全结算：{e.Message} 可稍后重试或导入同场 .dem 录像。" });
                    return true;
                }).ConfigureAwait(false);
            }
        }
        return true;
    });

    private List<ulong> Record(GameLiveSnapshot s, BuildPlan? plan, bool autoLookup)
    {
        List<ulong> fetch = [];
        var active = _active is { } key ? _runs.GetValueOrDefault(key) : null;
        var known = s.MatchId is { } match ? ByMatch(match) : null;
        bool participant = s.IsLocalParticipant == true && !string.IsNullOrWhiteSpace(s.HeroInternalName);
        bool confirmed = participant && s.HasMidwayEvidence;
        bool ended = s.GameState == PostGame;
        void Interrupt()
        {
            if (active?.Phase == RunPhase.Recording)
            {
                var interrupted = active with { Phase = RunPhase.Interrupted, Notice = "记录中断，不能据此判定胜负。",
                    Timeline = [..active.Timeline, Observation(s, "disconnect") with { GameTimeSeconds = null }],
                    UpdatedAt = DateTimeOffset.UtcNow };
                if (autoLookup && interrupted.MatchId is { } id && !interrupted.CheckedOnInterruption)
                { interrupted = interrupted with { CheckedOnInterruption = true }; fetch.Add(id); }
                Save(interrupted);
            }
            _active = null;
            active = null;
            _seenGap = false;
        }
        // 已归档的旧终局重发不应中断正在记录的新一局。
        if (known?.Phase == RunPhase.Ended) return fetch;
        bool otherActivity = s.NamesOtherActivity;
        bool otherNumber = active?.MatchId is { } currentId && s.MatchId is { } receivedId && currentId != receivedId;
        if (ended && otherNumber)
        {
            // 另一场孤立的终局绝不抢占当前记录，包括观战和不完整的旧推送。
            if (known?.Phase == RunPhase.Interrupted && s.IsConnected && !otherActivity && participant && !Conflicts(known,s))
                Save(MarkEnd(known with { Timeline = [..known.Timeline, Observation(s,"end")] }, autoLookup, fetch));
            return fetch;
        }
        if (!s.IsConnected || s.IsLocalParticipant == false || otherActivity ||
            s.GameState is "DOTA_GAMERULES_STATE_INIT" or "DOTA_GAMERULES_STATE_DISCONNECT")
        { Interrupt(); return fetch; }
        // 编号刚恢复时，只有连续观察到同一参赛者、同一英雄，才能给无编号草稿命名。
        if (active is { MatchId: null } && s.MatchId.HasValue && !confirmed) return fetch;
        if (active is { MatchId: null } && participant && Conflicts(active,s)) Interrupt();
        if (otherNumber) Interrupt();
        if (active?.Phase == RunPhase.Ended)
        {
            if (!confirmed || (ended && s.MatchId is null)) return fetch; // 心跳不重开无编号终局。
            if (!(ended && active.MatchId is null && confirmed)) { _active = null; active = null; _seenGap = false; }
        }
        // 认证心跳不建立个人战绩，也不把缺失的物品栏写成空背包。
        if (active is null)
        {
            if (!confirmed && !(known?.Phase == RunPhase.Interrupted && participant)) return fetch;
            active = known ?? new MatchRun();
        }
        if (Conflicts(active,s) || (known is not null && Conflicts(known,s))) return fetch;
        if ((active.MatchId is not null && s.MatchId is null) ||
            (active.MatchId is null && !confirmed))
        {
            if (!_seenGap && active.Phase == RunPhase.Recording)
            {
                Save(active with { Timeline = [..active.Timeline, Observation(s, "gap")], UpdatedAt = DateTimeOffset.UtcNow });
                _seenGap = true;
            }
            return fetch;
        }
        bool first = _active != active.Id;
        var observations = new List<RunObservation>();
        if (first) observations.Add(Observation(s, active.Timeline.Length == 0 ? "start" : "resume"));
        bool newHero = participant && s.HeroInternalName != active.HeroKey;
        if (newHero) observations.Add(Observation(s, "hero") with { HeroKey = s.HeroInternalName });
        if (s.HasInventoryData && s.InventorySlots is { } slots)
        {
            var sorted = slots.OrderBy(i => i.Slot,StringComparer.Ordinal).ToArray();
            var last = active.Timeline.LastOrDefault(o => o.Inventory is not null)?.Inventory;
            if (_seenGap || first || last is null || !last.SequenceEqual(sorted))
                observations.Add(Observation(s, "inventory") with { Inventory = sorted });
        }
        else if (!_seenGap)
        {
            observations.Add(Observation(s,"gap"));
        }
        var lastFlags = active.Timeline.LastOrDefault(o => o.Kind == "upgrades");
        bool? scepter = s.HasScepter ?? lastFlags?.HasScepter, shard = s.HasShard ?? lastFlags?.HasShard;
        if ((s.HasScepter.HasValue || s.HasShard.HasValue) && (scepter != lastFlags?.HasScepter || shard != lastFlags?.HasShard))
            observations.Add(Observation(s,"upgrades") with { HasScepter = scepter, HasShard = shard });
        if (plan is not null && (plan.Id != active.ReferencePlan?.Id || plan.Revision != active.ReferencePlan?.Revision))
            observations.Add(Observation(s, "plan") with { ReferencePlan = plan });
        var matchId = s.MatchId ?? active.MatchId;
        var localSlot = active.LocalPlayerSlot ?? (participant ? s.PlayerSlot : null);
        var localHero = active.LocalHeroId ?? (participant ? s.HeroId : null);
        if (!first && !ended && observations.Count == 0 && matchId == active.MatchId &&
            localSlot == active.LocalPlayerSlot && localHero == active.LocalHeroId) return fetch;
        if (ended && active.Phase != RunPhase.Ended) observations.Add(Observation(s,"end"));
        var next = active with {
            MatchId = matchId, LocalPlayerSlot = localSlot, LocalHeroId = localHero, HeroKey = newHero ? s.HeroInternalName : active.HeroKey,
            ReferencePlan = plan ?? active.ReferencePlan, Phase = ended ? RunPhase.Ended : RunPhase.Recording,
            UpdatedAt = DateTimeOffset.UtcNow, Timeline = [..active.Timeline, ..observations],
            Notice = ended && active.Report is null ? "已结束，胜负待确认。可在线查询或导入同场录像。" : ""
        };
        Guid? mergedDraft = null;
        if (known is not null && known.Id != next.Id)
        {
            // 有号的参考战报先于草稿到达：沿用已有文件，不生成第二份同场记录。
            mergedDraft = active.Id;
            next = next with { Id = known.Id, Report = known.Report,
                Timeline = [..known.Timeline, ..next.Timeline],
                CheckedOnInterruption = known.CheckedOnInterruption, CheckedOnEnd = known.CheckedOnEnd };
        }
        if (next.Report is not null)
        {
            next = WithRoster(next, next.Report);
            if (IsFinished(next.Report!)) ended = true;
        }
        if (ended) next = MarkEnd(next, autoLookup, fetch);
        Save(next, mergedDraft);
        _active = next.Id;
        _seenGap = !s.HasInventoryData || s.InventorySlots is null;
        return fetch;
    }

    private static bool Conflicts(MatchRun run, GameLiveSnapshot s) =>
        run.LocalPlayerSlot.HasValue && s.PlayerSlot.HasValue && run.LocalPlayerSlot != s.PlayerSlot ||
        run.LocalHeroId.HasValue && s.HeroId.HasValue && run.LocalHeroId != s.HeroId ||
        run.HeroKey is not null && s.HeroInternalName is not null && run.HeroKey != s.HeroInternalName;

    private static MatchRun MarkEnd(MatchRun run, bool lookup, List<ulong> fetch)
    {
        var ended = run with { Phase = RunPhase.Ended, UpdatedAt = DateTimeOffset.UtcNow,
            Notice = run.Report?.DetailNotice ?? "已结束，胜负待确认。可在线查询或导入同场录像。" };
        if (lookup && run.MatchId is { } id && !run.CheckedOnEnd && run.Report?.Coverage != ReportCoverage.Detailed)
        { fetch.Add(id); return ended with { CheckedOnEnd = true }; }
        return ended;
    }

    private static RunObservation Observation(GameLiveSnapshot s, string kind) =>
        new(DateTimeOffset.UtcNow, s.HasGameTime ? s.GameTimeSeconds : null, kind);

    public Task ReferenceChangedAsync(BuildPlan? plan) => Run(() => Write(() =>
    {
        if (_active is not { } id || _runs.GetValueOrDefault(id) is not { Phase: RunPhase.Recording } run) return false;
        var prior = run.Timeline.LastOrDefault(t => t.Kind is "plan" or "plan-ended")?.ReferencePlan;
        if (plan?.Id == prior?.Id && plan?.Revision == prior?.Revision) return false;
        var now = DateTimeOffset.UtcNow;
        Save(run with { UpdatedAt = now, ReferencePlan = plan ?? run.ReferencePlan,
            Timeline = [..run.Timeline, new(now, null, plan is null ? "plan-ended" : "plan", ReferencePlan: plan)] });
        return true;
    }));

    public Task<MatchRun> RefreshAsync(ulong matchId, CancellationToken cancellationToken) =>
        Run(() => FetchAndMergeAsync(matchId, cancellationToken));

    private async Task<MatchRun> FetchAndMergeAsync(ulong matchId, CancellationToken cancellationToken)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        cancel.Token.ThrowIfCancellationRequested();
        var report = await _source.FetchAsync(matchId, cancel.Token).ConfigureAwait(false);
        if (report.MatchId != matchId) throw new InvalidDataException("返回的结算属于另一场比赛。");
        return await Write(() => { cancel.Token.ThrowIfCancellationRequested(); return Merge(report, fromRefresh: true); }).ConfigureAwait(false);
    }

    public Task<MatchRun> ImportAsync(Stream input, string fileName, CancellationToken cancellationToken) =>
        ImportCoreAsync(null, input, fileName, cancellationToken);

    public Task<MatchRun> ImportForMatchAsync(ulong expectedId, Stream input, string fileName, CancellationToken cancellationToken) =>
        ImportCoreAsync(expectedId, input, fileName, cancellationToken);

    public Task<bool> DeleteAsync(Guid runId, CancellationToken cancellationToken = default) => Run(() => Write(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_runs.TryGetValue(runId, out var run)) return false;
        if (run.Phase == RunPhase.Recording) throw new InvalidOperationException("正在记录的对局不能删除。");
        if (_directory is not null)
        {
            string path = Path.Combine(_directory, runId.ToString("N") + ".json");
            File.Delete(path);
        }
        _runs.Remove(runId);
        if (_active == runId) _active = null;
        Publish();
        return true;
    }));

    private Task<MatchRun> ImportCoreAsync(ulong? expectedId, Stream input, string fileName, CancellationToken cancellationToken) => Run(async () =>
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        var report = await _source.ImportAsync(input,fileName,cancel.Token).ConfigureAwait(false);
        if (expectedId.HasValue && report.MatchId != expectedId)
            throw new InvalidDataException($"所选文件属于比赛 {report.MatchId}，与要补全的比赛 {expectedId} 不符。原战报未更改。");
        return await Write(() => { cancel.Token.ThrowIfCancellationRequested(); return Merge(report); }).ConfigureAwait(false);
    });

    internal Task<MatchRun> ArchiveCaptureAsync(MatchReport report, CaptureRun capture, CancellationToken ct) => Run(() => Write(() =>
    {
        ct.ThrowIfCancellationRequested();
        if (report.MatchId != capture.MatchId || !report.IsConfirmedMidway || report.Coverage != ReportCoverage.Detailed)
            throw new InvalidDataException("采集结果不是同一场迷乱奇境的完整结算。");
        return Merge(report, capture);
    }));

    internal Task<MatchRun> ImportVerifiedReplayAsync(MatchReport report, CancellationToken ct) => Run(() => Write(() =>
    {
        ct.ThrowIfCancellationRequested();
        return Merge(report);
    }));

    internal Task<bool> ImportPostGameCacheAsync(MatchReport report, CancellationToken ct) => Run(() => Write(() =>
    {
        ct.ThrowIfCancellationRequested();
        if (report.MatchId == 0 || !report.IsConfirmedMidway || report.Coverage != ReportCoverage.Detailed ||
            report.Source != ReportSource.Metadata || report.ActivityTable is null)
            throw new InvalidDataException("没有可核验的活动结算。");
        // 缓存只有活动表，不能用它替换已核验的活动原表、录像阵容或更新历史排序。
        if (ByMatch(report.MatchId)?.Report is { Coverage: ReportCoverage.Detailed, ActivityTable: not null }) return false;
        Merge(report);
        return true;
    }));

    private MatchRun RestoreMetadata(MatchRun run, MatchReport report)
    {
        if (report.Players.Any(p => p is null || p.DamageSources is null || p.HealingSources is null))
            throw new InvalidDataException("战报中的玩家来源明细无效。");
        // 读入时只校正内存中的副本，不改文件或历史排序。
        if (run.Phase != RunPhase.Reference && run.LocalPlayerSlot.HasValue && run.LocalHeroId is > 0)
            report = report with { Players = MetadataRoster.RemoveLegacyHint(report.Players, report.NormalizerVersion,
                run.LocalPlayerSlot, run.LocalHeroId) };
        var resolved = MetadataRoster.Resolve(report, Catalog);
        return AlignLocalHero(run, resolved, requireMatch: false) with { Report = resolved };
    }

    private MatchRun Merge(MatchReport fresh, CaptureRun? capture = null, bool fromRefresh = false)
    {
        if(capture is null && fresh.MatchId==0 && WebsitePublicationCodec.ValidId(fresh.PublicationId))
        {
            var reference=_runs.Values.FirstOrDefault(r=>r.Phase==RunPhase.Reference && r.MatchId is null && r.Report?.PublicationId==fresh.PublicationId)
                ?? new MatchRun { Phase=RunPhase.Reference };
            var updatedRef=reference with { Report=fresh, Notice="网站作品 · 匿名参考战报", UpdatedAt=DateTimeOffset.UtcNow };
            Save(updatedRef);
            return updatedRef;
        }
        if (fresh.MatchId == 0) throw new InvalidDataException("缺少可核验的比赛编号。");
        if (fresh.CatalogBuildAtImport is null && _catalogBuild is not null) fresh = fresh with { CatalogBuildAtImport = _catalogBuild };
        var run = ByMatch(fresh.MatchId) ?? new MatchRun { MatchId = fresh.MatchId, Phase = RunPhase.Reference,
            StartedAt = fresh.StartedAt ?? fresh.RetrievedAt };
        fresh = MetadataRoster.Resolve(fresh, Catalog);
        // 刷新只用本次同号响应核对本人，不能让旧名单掩盖本次缺失或冲突。
        if (fromRefresh) run = AlignLocalHero(run, fresh, requireMatch: true);
        if (capture is not null)
        {
            bool differentSlot = run.LocalPlayerSlot.HasValue && capture.LocalSlot.HasValue && run.LocalPlayerSlot != capture.LocalSlot;
            bool sameParticipant = capture.LocalHero is > 0 && capture.LocalHero == run.LocalHeroId &&
                fresh.Players.Count(p => p.HeroId == capture.LocalHero) == 1;
            if ((run.LocalHeroId.HasValue && capture.LocalHero.HasValue && run.LocalHeroId != capture.LocalHero) ||
                (differentSlot && !sameParticipant))
                throw new InvalidDataException("本机采集与已有战报的玩家身份不一致。");
            run = run with { Phase = RunPhase.Ended, CaptureRunId = capture.CaptureRunId,
                LocalPlayerSlot = run.LocalPlayerSlot ?? capture.LocalSlot, LocalHeroId = run.LocalHeroId ?? capture.LocalHero };
        }
        if (run.Report is { } old)
        {
            if (old.Coverage == fresh.Coverage && old.Won.HasValue && fresh.Won.HasValue && old.Won != fresh.Won)
                throw new InvalidDataException("两份同级结算的胜负不符，原战报未更改。");
            // 同级战报优先保留可重新解析的活动原表，再比较读取时间。
            var detailed = old.Coverage > fresh.Coverage || (old.Coverage == fresh.Coverage &&
                ((old.ActivityTable is not null) != (fresh.ActivityTable is not null)
                    ? old.ActivityTable is not null : old.RetrievedAt > fresh.RetrievedAt)) ? old : fresh;
            var other = ReferenceEquals(detailed,old) ? fresh : old;
            fresh = detailed with { StartedAt = detailed.StartedAt ?? other.StartedAt,
                CaptureRunId = capture is not null ? capture.CaptureRunId : detailed.CaptureRunId,
                IsConfirmedMidway = detailed.IsConfirmedMidway || other.IsConfirmedMidway,
                ProviderPatch = detailed.ProviderPatch ?? other.ProviderPatch, ReplayBuild = detailed.ReplayBuild ?? other.ReplayBuild,
                Players = detailed.Players.Select(p =>
            {
                var known = other.Players.FirstOrDefault(k => k.Slot == p.Slot);
                if (p.HeroId != 0 && known?.HeroId is > 0 && p.HeroId != known.HeroId)
                    throw new InvalidDataException("同场同槽的英雄身份冲突，现有记录未更改。");
                return p with { HeroId = p.HeroId != 0 ? p.HeroId : known?.HeroId ?? 0, Level = p.Level ?? known?.Level };
            }).ToArray() };
        }
        var updated = WithRoster(run, fresh) with { UpdatedAt = DateTimeOffset.UtcNow,
            Phase = run.Phase != RunPhase.Reference && IsFinished(fresh) ? RunPhase.Ended : run.Phase, Notice = fresh.DetailNotice };
        Save(updated);
        if (_active == updated.Id && updated.Phase == RunPhase.Ended) _active = null;
        return updated;
    }

    private static bool IsFinished(MatchReport report) =>
        report.Coverage == ReportCoverage.Detailed || (report.Won.HasValue && report.DurationSeconds is > 0);

    private MatchRun AlignLocalHero(MatchRun run, MatchReport report, bool requireMatch)
    {
        var catalogId = run.HeroKey is { } key ? Catalog.HeroIdForKey(key) : null;
        var hero = run.LocalHeroId ?? catalogId;
        if (hero is not > 0) return run;
        if (catalogId.HasValue && catalogId != hero)
        {
            if (!requireMatch) return run with { LocalPlayerSlot = null };
            throw new InvalidDataException("本机记录的英雄名称与编号不一致，无法修正槽位，原战报已保留。");
        }
        var matches = report.Players.Where(p => p.HeroId == hero).Take(2).ToArray();
        if (matches.Length == 1) return run with { LocalPlayerSlot = matches[0].Slot, LocalHeroId = hero };
        if (!requireMatch) return run with { LocalPlayerSlot = null };
        throw new InvalidDataException(matches.Length == 0
            ? "结算名单中未找到本机记录的英雄，原战报已保留。"
            : "结算名单中有多名队员使用本机记录的英雄，无法确认本人，原战报已保留。");
    }

    private MatchRun WithRoster(MatchRun run, MatchReport report)
    {
        bool partial = report.Source == ReportSource.Metadata && report.Players.Any(p => p.HeroId == 0);
        run = AlignLocalHero(run, report, requireMatch: run.LocalPlayerSlot.HasValue && !partial);
        if (run.LocalPlayerSlot is { } slot && !report.Players.Any(p => p.Slot == slot))
            throw new InvalidDataException("结算与本机记录的参赛槽位不符，原记录已保留。");
        return run with { Report = report };
    }

    private MatchRun? ByMatch(ulong id) => _runs.Values.FirstOrDefault(r => r.MatchId == id);
    private void Save(MatchRun run, Guid? mergedDraft = null)
    {
        if (_directory is not null)
        {
            Directory.CreateDirectory(_directory);
            var path = Path.Combine(_directory, run.Id.ToString("N") + ".json");
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, run, OverlayJsonContext.Default.MatchRun);
                    stream.Flush(true);
                }
                File.Move(temp,path,true);
            }
            finally { File.Delete(temp); }
        }
        _runs[run.Id] = run;
        if (mergedDraft is { } id && _runs.GetValueOrDefault(id) is { MatchId: null })
        {
            if (_directory is not null) File.Delete(Path.Combine(_directory,id.ToString("N")+".json"));
            _runs.Remove(id);
        }
        Publish();
    }
    private void Publish()
    {
        Volatile.Write(ref _visible,_runs.Values.OrderByDescending(m => m.UpdatedAt).ToArray());
        Changed?.Invoke();
    }

    public ValueTask DisposeAsync()
    {
        lock (_queue)
        {
            if (!_closing)
            {
                _closing = true;
                if (_operations == 0) _drained.TrySetResult();
                _shutdown = CloseAsync();
            }
            return new(_shutdown!);
        }
    }

    private async Task CloseAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        await Ready.ConfigureAwait(false);
        await _drained.Task.ConfigureAwait(false);
        _stop.Dispose();
    }
}
