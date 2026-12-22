using System.Diagnostics;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services.ShopShelf;

/// <summary>
/// 自适应后台商店货架扫描控制器：
/// - 局内开架 450ms / 关架 750ms / 空闲或主菜单 2000ms 自适应轮询，关架超 5 秒或空闲时释放帧缓冲；
/// - 检测主窗口对游戏商店中央面板的遮挡（超过 15% 时自动扫描跳过并提示，手动扫描可临时无焦点隐藏重采）；
/// - 2 帧稳定性防抖 + 主列变动时自动区分「跨回合重置」「免费刷新」与「局内付费刷新」。
/// </summary>
public sealed class ShopShelfScanController : IDisposable
{
    internal static readonly TimeSpan IdlePollInterval = TimeSpan.FromMilliseconds(2000);
    internal static readonly TimeSpan ClosedShopPollInterval = TimeSpan.FromMilliseconds(750);
    internal static readonly TimeSpan OpenShopPollInterval = TimeSpan.FromMilliseconds(450);
    internal static readonly TimeSpan ClosedBufferReleaseDelay = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan TemporaryHideSettleDelay = TimeSpan.FromMilliseconds(70);
    internal static readonly TimeSpan ManualSecondFrameDelay = TimeSpan.FromMilliseconds(120);
    internal const double MaxDrawerOverlapRatio = 0.15;

    private readonly IScreenFrameSource _frameSource;
    private readonly ShopShelfVisionScanner _scanner;
    private readonly Action<ShopShelfTransition> _onTransition;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private readonly CancellationTokenSource _disposeCts = new();

    private ITimer? _timer;
    private bool _disposed;
    private bool _autoEnabled = true;
    private bool _isPolling;
    private int _manualScanActive;

    private HeroPoolProfile? _hero;
    private GameLiveSnapshot _live = GameLiveSnapshot.Disconnected;
    private Func<ShelfScreenRect?>? _drawerBoundsResolver;
    private Func<Func<Task>, Task>? _temporaryHideRunner;

    private ShopShelfScanResult? _committedShelf;
    private string _committedIdentitySignature = "";
    private string _committedFullSignature = "";
    private bool _wasShopOpen;
    private bool _shopClosedBetweenCommits;
    private long? _shopClosedSinceTicks;
    private int? _inferredActIndex;
    private int _inferredPaidRerollCount;

    private string _pendingIdentitySignature = "";
    private int _pendingMatchCount;
    private string _lastEmittedStatus = "";

    public ShopShelfScanController(
        IScreenFrameSource frameSource,
        ShopShelfVisionScanner scanner,
        Action<ShopShelfTransition> onTransition,
        TimeProvider? timeProvider = null,
        bool autoEnabled = true)
    {
        _frameSource = frameSource ?? throw new ArgumentNullException(nameof(frameSource));
        _scanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
        _onTransition = onTransition ?? throw new ArgumentNullException(nameof(onTransition));
        _time = timeProvider ?? TimeProvider.System;
        _autoEnabled = autoEnabled;

        _timer = _time.CreateTimer(OnTimerTick, null, GetDesiredInterval(), Timeout.InfiniteTimeSpan);
    }

    public TimeSpan CurrentPollInterval
    {
        get
        {
            lock (_gate)
            {
                return GetDesiredInterval();
            }
        }
    }

    public void SetDrawerBoundsResolver(Func<ShelfScreenRect?>? resolver) => _drawerBoundsResolver = resolver;

    public void SetTemporaryHideRunner(Func<Func<Task>, Task>? runner) => _temporaryHideRunner = runner;

    public void InvalidateIconTemplates() => _scanner.InvalidateIconTemplates();

    public void PrewarmIconTemplates() => _scanner.PrewarmIconTemplates();

    public void SetHero(HeroPoolProfile? hero)
    {
        lock (_gate)
        {
            _hero = hero;
        }
    }

    public void SetAutoEnabled(bool enabled)
    {
        ShopShelfTransition? notice = null;
        lock (_gate)
        {
            if (_disposed || _autoEnabled == enabled)
                return;
            _autoEnabled = enabled;
            if (!enabled)
            {
                _pendingIdentitySignature = "";
                _pendingMatchCount = 0;
                _wasShopOpen = false;
                _lastEmittedStatus = "自动读架已关闭 · 可用快捷键手动扫描";
                notice = new ShopShelfTransition(
                    false,
                    ShopShelfScanResult.ShopClosed,
                    CommitShelf: false,
                    IsPaidReroll: false,
                    IsRoundReset: false,
                    _inferredActIndex,
                    null,
                    [],
                    _lastEmittedStatus,
                    AutoTriggered: true);
            }
            RescheduleTimerLocked();
        }

        if (!enabled)
        {
            _frameSource.ReleaseBuffers();
            if (notice is not null)
                _onTransition(notice);
        }
    }

    public void OnGsiSnapshot(GameLiveSnapshot snapshot, HeroPoolProfile? hero, bool autoEnabled)
    {
        bool releaseBuffers = false;
        ShopShelfTransition? notice = null;
        lock (_gate)
        {
            if (_disposed)
                return;

            bool wasIdle = IsIdleOrPausedLocked();
            _live = snapshot;
            if (hero is not null)
                _hero = hero;
            _autoEnabled = autoEnabled;

            if (IsIdleOrPausedLocked())
            {
                releaseBuffers = true;
                if (_wasShopOpen)
                {
                    _wasShopOpen = false;
                    _shopClosedBetweenCommits = true;
                    _shopClosedSinceTicks ??= _time.GetTimestamp();
                    _pendingIdentitySignature = "";
                    _pendingMatchCount = 0;
                    _lastEmittedStatus = "当前非活跃迷乱奇境对局，已暂停自动读架。";
                    notice = new ShopShelfTransition(
                        false,
                        ShopShelfScanResult.ShopClosed,
                        CommitShelf: false,
                        IsPaidReroll: false,
                        IsRoundReset: false,
                        _inferredActIndex,
                        null,
                        [],
                        _lastEmittedStatus,
                        AutoTriggered: true);
                }
            }
            else if (wasIdle && _autoEnabled && _frameSource.IsSupported)
            {
                // 从大厅切回活跃对局时尽快安排首轮探测，无需傻等满 2000ms。
                _timer?.Change(TimeSpan.FromMilliseconds(50), Timeout.InfiniteTimeSpan);
                return;
            }

            RescheduleTimerLocked();
        }

        if (releaseBuffers)
            _frameSource.ReleaseBuffers();
        if (notice is not null)
            _onTransition(notice);
    }

    public void ResetMatchState()
    {
        lock (_gate)
        {
            _committedShelf = null;
            _committedIdentitySignature = "";
            _committedFullSignature = "";
            _wasShopOpen = false;
            _shopClosedBetweenCommits = false;
            _shopClosedSinceTicks = null;
            _inferredActIndex = null;
            _inferredPaidRerollCount = 0;
            _pendingIdentitySignature = "";
            _pendingMatchCount = 0;
            _lastEmittedStatus = "";
            RescheduleTimerLocked();
        }
        _frameSource.ReleaseBuffers();
    }

    /// <summary>供单元测试以同步确定性方式推进单次轮询，不依赖后台线程竞态。</summary>
    public void PollOnceForTest() => PollCore();

    public async Task ScanNowAsync(CancellationToken ct = default)
    {
        try
        {
            if (_disposed)
                return;

            if (!_frameSource.IsSupported)
            {
                EmitStatusOnly("当前平台不支持只读屏幕采样，无法扫描商店货架。", autoTriggered: false);
                return;
            }

            if (Interlocked.CompareExchange(ref _manualScanActive, 1, 0) != 0)
                return;

            try
            {
                HeroPoolProfile? hero;
                lock (_gate)
                {
                    if (_disposed) return;
                    hero = _hero;
                }

                // 热键在 UI 线程触发时先预热模板，避免进入后台线程后再跨线程调度 UI 目录。
                if (Avalonia.Application.Current is not null && Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                    _scanner.PrewarmIconTemplates();

                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _disposeCts.Token);
                var linkedCt = linkedCts.Token;

                var outcome = await Task.Run(async () =>
                {
                    await _scanGate.WaitAsync(linkedCt).ConfigureAwait(false);
                    try
                    {
                        if (_disposed)
                            return (Handled: true, Result: (ShopShelfScanResult?)null, FailureReason: (string?)null, Occluded: false);

                        bool knownClientBounds = _frameSource.TryGetGameClientBounds(out int gx, out int gy, out int gw, out int gh) && gw > 0 && gh > 0;
                        bool likelyOccluded = knownClientBounds && IsShopAreaOccludedByDrawer(gx, gy, gw, gh, gw, gh);

                        ShopShelfScanResult? finalResult = null;
                        bool usedTempHide = false;

                        if (likelyOccluded && _temporaryHideRunner is not null)
                        {
                            usedTempHide = true;
                            finalResult = await ScanWithTemporaryHideAsync(hero, linkedCt).ConfigureAwait(false);
                        }

                        if (!usedTempHide)
                        {
                            if (!_frameSource.TryCaptureGameFrame(out var frame, out string? failureReason))
                            {
                                _frameSource.ReleaseBuffers();
                                return (Handled: true, Result: (ShopShelfScanResult?)null, FailureReason: failureReason, Occluded: false);
                            }

                            bool occludedNow = knownClientBounds
                                ? IsShopAreaOccludedByDrawer(gx, gy, gw, gh, frame.Width, frame.Height)
                                : IsShopAreaOccludedByDrawer(0, 0, frame.Width, frame.Height, frame.Width, frame.Height);

                            if (occludedNow && _temporaryHideRunner is not null)
                            {
                                finalResult = await ScanWithTemporaryHideAsync(hero, linkedCt).ConfigureAwait(false);
                            }
                            else if (occludedNow)
                            {
                                return (Handled: true, Result: (ShopShelfScanResult?)null, FailureReason: (string?)null, Occluded: true);
                            }
                            else
                            {
                                finalResult = _scanner.ScanFrame(in frame, hero);
                            }
                        }

                        if (finalResult is null || !finalResult.IsShopOpen)
                            _frameSource.ReleaseBuffers();

                        return (Handled: false, Result: finalResult, FailureReason: (string?)null, Occluded: false);
                    }
                    finally
                    {
                        _scanGate.Release();
                    }
                }, linkedCt).ConfigureAwait(false);

                if (_disposed)
                    return;

                if (outcome.Handled)
                {
                    if (outcome.Occluded)
                        EmitStatusOnly(ShopShelfScanResult.Occluded.SummaryMessage, autoTriggered: false, occluded: true);
                    else
                        EmitStatusOnly(outcome.FailureReason ?? "未检测到前台 Dota 2 无边框窗口，无法扫描商店货架。", autoTriggered: false);
                    return;
                }

                var finalResult = outcome.Result;
                if (finalResult is null || !finalResult.IsShopOpen)
                {
                    bool hasCommitted;
                    lock (_gate)
                    {
                        hasCommitted = _committedShelf is not null;
                    }
                    string msg = hasCommitted
                        ? "本次扫描未检测到游戏内迷乱奇境商店（已保留上次识别货架）。"
                        : "未检测到游戏内迷乱奇境商店（请在商店展开时按快捷键扫描）。";
                    EmitManualShopClosedTransition(msg);
                    return;
                }

                var transition = CommitOrAdvanceScan(finalResult, autoTriggered: false);
                if (transition is not null)
                    _onTransition(transition);
            }
            finally
            {
                Interlocked.Exchange(ref _manualScanActive, 0);
                lock (_gate)
                {
                    if (!_disposed)
                        RescheduleTimerLocked();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested || _disposed)
        {
            if (!_disposed)
                _frameSource.ReleaseBuffers();
        }
        catch (ObjectDisposedException) when (_disposed)
        {
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"商店货架手动扫描异常（{ex.GetType().Name}）：{ex.Message}");
            if (!_disposed)
                _frameSource.ReleaseBuffers();
            EmitBackgroundFaultStatus("本次商店货架扫描遇到异常，请稍后重试。", autoTriggered: false);
        }
    }

    private async Task<ShopShelfScanResult?> ScanWithTemporaryHideAsync(HeroPoolProfile? hero, CancellationToken ct)
    {
        ShopShelfScanResult? r1 = null;
        ShopShelfScanResult? r2 = null;
        await _temporaryHideRunner!(async () =>
        {
            await Task.Delay(TemporaryHideSettleDelay, _time, ct).ConfigureAwait(false);
            if (_frameSource.TryCaptureGameFrame(out var f1, out _))
                r1 = _scanner.ScanFrame(in f1, hero);
            await Task.Delay(ManualSecondFrameDelay, _time, ct).ConfigureAwait(false);
            if (_frameSource.TryCaptureGameFrame(out var f2, out _))
                r2 = _scanner.ScanFrame(in f2, hero);
        }).ConfigureAwait(false);
        return PickBetterScan(r1, r2);
    }

    private void OnTimerTick(object? state)
    {
        try
        {
            PollCore();
        }
        catch (OperationCanceledException) when (_disposed)
        {
            _frameSource.ReleaseBuffers();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"商店货架后台自动采样异常（{ex.GetType().Name}）：{ex.Message}");
            _frameSource.ReleaseBuffers();
            EmitBackgroundFaultStatus("自动读架采样异常，稍后将自动重试。", autoTriggered: true);
        }
    }

    private void PollCore()
    {
        if (Volatile.Read(ref _manualScanActive) != 0 || !_scanGate.Wait(0))
            return;

        HeroPoolProfile? hero = null;
        bool shouldReleaseAfter = false;
        ShopShelfTransition? transitionToEmit = null;
        bool runPass = false;

        try
        {
            lock (_gate)
            {
                if (_disposed || _isPolling)
                    return;
                if (!_autoEnabled || !_frameSource.IsSupported || IsIdleOrPausedLocked())
                {
                    RescheduleTimerLocked();
                    shouldReleaseAfter = true;
                }
                else
                {
                    _isPolling = true;
                    hero = _hero;
                    runPass = true;
                }
            }

            if (runPass)
            {
                try
                {
                    transitionToEmit = ExecuteAutoPollPass(hero, out shouldReleaseAfter);
                }
                finally
                {
                    lock (_gate)
                    {
                        _isPolling = false;
                        if (!_disposed)
                            RescheduleTimerLocked();
                    }
                }
            }

            if (shouldReleaseAfter)
                _frameSource.ReleaseBuffers();
        }
        finally
        {
            _scanGate.Release();
        }

        if (transitionToEmit is not null)
            _onTransition(transitionToEmit);
    }

    private ShopShelfTransition? ExecuteAutoPollPass(HeroPoolProfile? hero, out bool shouldReleaseAfter)
    {
        // 若已知客户区坐标且工具箱正在商店正上方遮挡 >15%，直接跳过抓屏降低开销并提示。
        bool hasBounds = _frameSource.TryGetGameClientBounds(out int gx, out int gy, out int gw, out int gh) && gw > 0 && gh > 0;
        if (hasBounds && IsShopAreaOccludedByDrawer(gx, gy, gw, gh, gw, gh))
            return HandleOccludedAutoPoll(out shouldReleaseAfter);

        if (!_frameSource.TryCaptureGameFrame(out var frame, out _))
            return HandleShopClosedPoll(out shouldReleaseAfter, hasCommittedKeepNote: false);

        bool frameOccluded = hasBounds
            ? IsShopAreaOccludedByDrawer(gx, gy, gw, gh, frame.Width, frame.Height)
            : IsShopAreaOccludedByDrawer(0, 0, frame.Width, frame.Height, frame.Width, frame.Height);
        if (frameOccluded)
            return HandleOccludedAutoPoll(out shouldReleaseAfter);

        var result = _scanner.ScanFrame(in frame, hero);
        if (!result.IsShopOpen)
            return HandleShopClosedPoll(out shouldReleaseAfter, hasCommittedKeepNote: true);

        shouldReleaseAfter = false;
        return CommitOrAdvanceScan(result, autoTriggered: true);
    }

    private ShopShelfTransition? HandleOccludedAutoPoll(out bool shouldRelease)
    {
        shouldRelease = false;
        lock (_gate)
        {
            _pendingIdentitySignature = "";
            _pendingMatchCount = 0;
            if (_wasShopOpen)
            {
                _wasShopOpen = false;
                _shopClosedSinceTicks ??= _time.GetTimestamp();
            }
            if (_shopClosedSinceTicks is long t && _time.GetElapsedTime(t) >= ClosedBufferReleaseDelay)
                shouldRelease = true;

            string msg = ShopShelfScanResult.Occluded.SummaryMessage;
            if (_lastEmittedStatus == msg)
                return null;
            _lastEmittedStatus = msg;
            return new ShopShelfTransition(
                false,
                ShopShelfScanResult.Occluded,
                CommitShelf: false,
                IsPaidReroll: false,
                IsRoundReset: false,
                _inferredActIndex,
                null,
                [],
                msg,
                AutoTriggered: true);
        }
    }

    private ShopShelfTransition? HandleShopClosedPoll(out bool shouldRelease, bool hasCommittedKeepNote)
    {
        shouldRelease = false;
        lock (_gate)
        {
            bool shopJustClosed = _wasShopOpen;
            _wasShopOpen = false;
            _shopClosedBetweenCommits |= shopJustClosed || _committedShelf is not null;
            _pendingIdentitySignature = "";
            _pendingMatchCount = 0;
            _shopClosedSinceTicks ??= _time.GetTimestamp();

            if (_time.GetElapsedTime(_shopClosedSinceTicks.Value) >= ClosedBufferReleaseDelay)
                shouldRelease = true;

            string msg = hasCommittedKeepNote && _committedShelf is not null
                ? "游戏商店已关闭 · 已保留本轮货架记录"
                : _autoEnabled
                    ? "已启用自动读架 · 等待打开游戏内迷乱奇境商店"
                    : "自动读架已关闭 · 可用快捷键手动扫描";

            if (!shopJustClosed && _lastEmittedStatus == msg)
                return null;

            _lastEmittedStatus = msg;
            return new ShopShelfTransition(
                false,
                ShopShelfScanResult.ShopClosed,
                CommitShelf: false,
                IsPaidReroll: false,
                IsRoundReset: false,
                _inferredActIndex,
                null,
                [],
                msg,
                AutoTriggered: true);
        }
    }

    private ShopShelfTransition? CommitOrAdvanceScan(ShopShelfScanResult result, bool autoTriggered)
    {
        string idSig = BuildIdentitySignature(result.Items);
        string fullSig = BuildFullSignature(result, idSig);

        lock (_gate)
        {
            _wasShopOpen = true;
            _shopClosedSinceTicks = null;

            bool isSameShelf = _committedShelf is not null && idSig == _committedIdentitySignature;
            if (isSameShelf)
            {
                _pendingIdentitySignature = "";
                _pendingMatchCount = 0;
                InferRerollMetaLocked(result.RerollCost, result.HasFreeReroll, out int? sameAct, out int? samePaid);

                if (fullSig == _committedFullSignature && _shopClosedBetweenCommits == false && _lastEmittedStatus == result.SummaryMessage)
                    return null;

                _shopClosedBetweenCommits = false;
                bool dataChanged = fullSig != _committedFullSignature;
                _committedShelf = result;
                _committedFullSignature = fullSig;
                _lastEmittedStatus = result.SummaryMessage;

                return new ShopShelfTransition(
                    true,
                    result,
                    CommitShelf: dataChanged,
                    IsPaidReroll: false,
                    IsRoundReset: false,
                    sameAct ?? _inferredActIndex,
                    samePaid,
                    [],
                    result.SummaryMessage,
                    autoTriggered);
            }

            // 全新货架：自动轮询下必须连续 2 帧一致才落盘，避免刷新淡入动画抓到残帧。
            if (autoTriggered)
            {
                if (_pendingIdentitySignature != idSig)
                {
                    _pendingIdentitySignature = idSig;
                    _pendingMatchCount = 1;
                    string pendingMsg = "检测到商店界面变化，正在防抖确认货架…";
                    if (_lastEmittedStatus != pendingMsg)
                    {
                        _lastEmittedStatus = pendingMsg;
                        return new ShopShelfTransition(
                            true,
                            result,
                            CommitShelf: false,
                            IsPaidReroll: false,
                            IsRoundReset: false,
                            _inferredActIndex,
                            null,
                            [],
                            pendingMsg,
                            autoTriggered);
                    }
                    return null;
                }

                _pendingMatchCount++;
                if (_pendingMatchCount < 2)
                    return null;
            }

            _pendingIdentitySignature = "";
            _pendingMatchCount = 0;

            var prev = _committedShelf;
            bool closedBetween = _shopClosedBetweenCommits;
            _shopClosedBetweenCommits = false;

            ClassifyNewShelfTransition(
                prev,
                result,
                closedBetween,
                out bool isPaidReroll,
                out bool isRoundReset,
                out int? detectedAct,
                out int? inferredPaid,
                out IReadOnlyList<DetectedShelfItem> skippedPrimary);

            _committedShelf = result;
            _committedIdentitySignature = idSig;
            _committedFullSignature = fullSig;
            _lastEmittedStatus = result.SummaryMessage;

            return new ShopShelfTransition(
                true,
                result,
                CommitShelf: true,
                isPaidReroll,
                isRoundReset,
                detectedAct,
                inferredPaid,
                skippedPrimary,
                result.SummaryMessage,
                autoTriggered);
        }
    }

    private void ClassifyNewShelfTransition(
        ShopShelfScanResult? prev,
        ShopShelfScanResult curr,
        bool shopClosedBetween,
        out bool isPaidReroll,
        out bool isRoundReset,
        out int? detectedAct,
        out int? inferredPaid,
        out IReadOnlyList<DetectedShelfItem> skippedPrimary)
    {
        isPaidReroll = false;
        isRoundReset = false;
        skippedPrimary = [];

        if (prev is null)
        {
            InferRerollMetaLocked(curr.RerollCost, curr.HasFreeReroll, out detectedAct, out inferredPaid);
            return;
        }

        // Act 0 第 3->4 次付费刷新时价格从 140 涨到 190；绝不能误判成 Act 2 起点 200。
        bool isAct0FourthPaidStep = prev.RerollCost is >= 135 and <= 145 && curr.RerollCost is >= 185 and <= 195;

        if (prev.HasFreeReroll)
        {
            bool actJumpedUp = TryMatchActBase(curr.RerollCost, out int nextBaseAct) &&
                ((_inferredActIndex is int curAct && nextBaseAct > curAct) ||
                 (prev.RerollCost is int pc && curr.RerollCost is int cc && cc < pc));

            if (actJumpedUp || (shopClosedBetween && curr.HasFreeReroll))
            {
                isRoundReset = true;
                _inferredPaidRerollCount = 0;
                InferRerollMetaLocked(curr.RerollCost, curr.HasFreeReroll, out detectedAct, out inferredPaid);
                return;
            }

            // 免费重选：记录跳过的主列装备（仅未拥有/未售），不递增付费重选次数。
            skippedPrimary = ExtractUnboughtPrimaryItems(prev);
            InferRerollMetaLocked(curr.RerollCost, curr.HasFreeReroll, out detectedAct, out inferredPaid);
            return;
        }

        bool costDropped = prev.RerollCost is int prevCost && curr.RerollCost is int currCost && currCost < prevCost;
        bool isActBaseCost = !isAct0FourthPaidStep && TryMatchActBase(curr.RerollCost, out _);
        bool gainedFreeReroll = !prev.HasFreeReroll && curr.HasFreeReroll;

        if (costDropped || isActBaseCost || gainedFreeReroll)
        {
            isRoundReset = true;
            _inferredPaidRerollCount = 0;
            InferRerollMetaLocked(curr.RerollCost, curr.HasFreeReroll, out detectedAct, out inferredPaid);
            return;
        }

        // 局内付费刷新：上轮未买的主列成装/古董按权重规则记为已见及潜在跳过冷宫。
        isPaidReroll = true;
        skippedPrimary = ExtractUnboughtPrimaryItems(prev);

        if (isAct0FourthPaidStep)
        {
            _inferredActIndex = 0;
            _inferredPaidRerollCount = 4;
            detectedAct = 0;
            inferredPaid = 4;
            return;
        }

        if (curr.RerollCost is int rc && TryInferActAndPaidCount(rc, _inferredActIndex, out int infAct, out int infPaid))
        {
            _inferredActIndex = infAct;
            _inferredPaidRerollCount = Math.Max(_inferredPaidRerollCount + 1, infPaid);
            detectedAct = infAct;
            inferredPaid = _inferredPaidRerollCount;
            return;
        }

        _inferredPaidRerollCount++;
        detectedAct = _inferredActIndex;
        inferredPaid = _inferredPaidRerollCount;
    }

    private void InferRerollMetaLocked(int? rerollCost, bool hasFreeReroll, out int? detectedAct, out int? inferredPaid)
    {
        if (TryMatchActBase(rerollCost, out int baseAct))
        {
            _inferredActIndex = baseAct;
            _inferredPaidRerollCount = 0;
            detectedAct = baseAct;
            inferredPaid = 0;
            return;
        }

        if (!hasFreeReroll && rerollCost is int rc && TryInferActAndPaidCount(rc, _inferredActIndex, out int infAct, out int infPaid))
        {
            _inferredActIndex = infAct;
            _inferredPaidRerollCount = infPaid;
            detectedAct = infAct;
            inferredPaid = infPaid;
            return;
        }

        detectedAct = _inferredActIndex;
        inferredPaid = null;
    }

    private static bool TryMatchActBase(int? cost, out int actIndex)
    {
        switch (cost)
        {
            case >= 47 and <= 50:
                actIndex = 0;
                return true;
            case >= 118 and <= 125:
                actIndex = 1;
                return true;
            case >= 190 and <= 200:
                actIndex = 2;
                return true;
            default:
                actIndex = 0;
                return false;
        }
    }

    private static bool TryInferActAndPaidCount(int cost, int? preferredAct, out int actIndex, out int paidCount)
    {
        Span<int> order = preferredAct switch
        {
            0 => [0, 1, 2],
            1 => [1, 0, 2],
            2 => [2, 1, 0],
            _ => [0, 1, 2],
        };

        foreach (int act in order)
        {
            for (int n = 0; n <= 8; n++)
            {
                int expected = MidwayMechanicsCalculator.CalculateNextRerollCost(act, n);
                if (Math.Abs(cost - expected) <= 2)
                {
                    actIndex = act;
                    paidCount = n;
                    return true;
                }
            }
        }

        actIndex = 0;
        paidCount = 0;
        return false;
    }

    private static IReadOnlyList<DetectedShelfItem> ExtractUnboughtPrimaryItems(ShopShelfScanResult shelf) =>
        shelf.Items
            .Where(i => i.SlotKind == ShelfOfferSlotKind.PrimaryTree && !i.IsSoldOrOwned)
            .ToArray();

    private static string BuildIdentitySignature(IReadOnlyList<DetectedShelfItem> items)
    {
        var primaries = items
            .Where(i => i.SlotKind == ShelfOfferSlotKind.PrimaryTree)
            .OrderBy(i => i.ColumnIndex)
            .ThenBy(i => i.Key, StringComparer.Ordinal)
            .Select(i => $"{i.ColumnIndex}:{i.Key}")
            .ToArray();

        if (primaries.Length > 0)
            return string.Join('|', primaries);

        return string.Join('|', items
            .Where(i => i.SlotKind != ShelfOfferSlotKind.EnchantmentScroll)
            .OrderBy(i => i.SlotKind)
            .ThenBy(i => i.ColumnIndex)
            .ThenBy(i => i.Key, StringComparer.Ordinal)
            .Select(i => $"{(int)i.SlotKind}:{i.Key}"));
    }

    private static string BuildFullSignature(ShopShelfScanResult result, string idSig)
    {
        var itemStates = result.Items
            .OrderBy(i => i.SlotKind)
            .ThenBy(i => i.ColumnIndex)
            .ThenBy(i => i.Key, StringComparer.Ordinal)
            .Select(i => $"{i.Key}@{(int)i.SlotKind}:{i.QuotedPrice?.ToString() ?? "?"}:{(i.IsSoldOrOwned ? 1 : 0)}:{(i.IsCantAfford ? 1 : 0)}:{(int)i.AffixRarity}:{(i.HasEldritchAffix ? 1 : 0)}");
        return $"{idSig}||{result.RerollCost?.ToString() ?? "?"}:{(result.HasFreeReroll ? 1 : 0)}||{string.Join(';', itemStates)}";
    }

    private static ShopShelfScanResult? PickBetterScan(ShopShelfScanResult? first, ShopShelfScanResult? second)
    {
        if (first is null) return second;
        if (second is null) return first;
        if (second.IsShopOpen && !first.IsShopOpen) return second;
        if (first.IsShopOpen && !second.IsShopOpen) return first;
        return second.Items.Count >= first.Items.Count ? second : first;
    }

    private bool IsShopAreaOccludedByDrawer(int gx, int gy, int gw, int gh, int frameW, int frameH)
    {
        var drawer = _drawerBoundsResolver?.Invoke();
        if (drawer is not { Width: > 0, Height: > 0 } d || frameW <= 0 || frameH <= 0)
            return false;

        double u = frameH / 1080.0;
        int bodyH = Math.Max(1, (int)Math.Round(800 * u));
        int bodyW = Math.Clamp((int)Math.Round(1244 * u), 1, Math.Max(1, frameW - (int)Math.Round(20 * u)));
        int nominalTop = Math.Clamp(
            (frameH - (int)Math.Round(72 * u) - bodyH) / 2,
            (int)Math.Round(24 * u),
            Math.Max((int)Math.Round(24 * u), frameH - bodyH - (int)Math.Round(20 * u)));
        int bx = Math.Clamp(frameW / 2 + (int)Math.Round(-4 * u) - bodyW / 2, 0, Math.Max(0, frameW - bodyW));

        double sx = (double)gw / frameW;
        double sy = (double)gh / frameH;
        double sL = gx + bx * sx;
        double sT = gy + nominalTop * sy;
        double sR = sL + bodyW * sx;
        double sB = sT + bodyH * sy;
        double shopArea = (sR - sL) * (sB - sT);
        if (shopArea <= 1.0)
            return false;

        double ix0 = Math.Max(sL, d.X);
        double iy0 = Math.Max(sT, d.Y);
        double ix1 = Math.Min(sR, d.X + d.Width);
        double iy1 = Math.Min(sB, d.Y + d.Height);
        if (ix1 <= ix0 || iy1 <= iy0)
            return false;

        return ((ix1 - ix0) * (iy1 - iy0)) / shopArea > MaxDrawerOverlapRatio;
    }

    private void EmitStatusOnly(string status, bool autoTriggered, bool occluded = false)
    {
        int? act;
        lock (_gate)
        {
            _lastEmittedStatus = status;
            act = _inferredActIndex;
        }
        _onTransition(new ShopShelfTransition(
            false,
            occluded ? ShopShelfScanResult.Occluded : ShopShelfScanResult.ShopClosed,
            CommitShelf: false,
            IsPaidReroll: false,
            IsRoundReset: false,
            act,
            null,
            [],
            status,
            autoTriggered));
    }

    private void EmitBackgroundFaultStatus(string status, bool autoTriggered)
    {
        int? act;
        lock (_gate)
        {
            if (_disposed)
                return;
            _pendingIdentitySignature = "";
            _pendingMatchCount = 0;
            if (autoTriggered && _lastEmittedStatus == status)
                return;
            _lastEmittedStatus = status;
            act = _inferredActIndex;
        }

        try
        {
            _onTransition(new ShopShelfTransition(
                false,
                ShopShelfScanResult.ShopClosed,
                CommitShelf: false,
                IsPaidReroll: false,
                IsRoundReset: false,
                act,
                null,
                [],
                status,
                autoTriggered));
        }
        catch (Exception callbackEx)
        {
            Trace.TraceWarning($"商店货架状态回调异常（{callbackEx.GetType().Name}）：{callbackEx.Message}");
        }
    }

    private void EmitManualShopClosedTransition(string status)
    {
        int? act;
        lock (_gate)
        {
            _wasShopOpen = false;
            _lastEmittedStatus = status;
            act = _inferredActIndex;
        }
        _onTransition(new ShopShelfTransition(
            false,
            ShopShelfScanResult.ShopClosed,
            CommitShelf: false,
            IsPaidReroll: false,
            IsRoundReset: false,
            act,
            null,
            [],
            status,
            AutoTriggered: false));
    }

    private bool IsIdleOrPausedLocked() =>
        _live.IsMenu ||
        _live.GameState == "DOTA_GAMERULES_STATE_POST_GAME" ||
        _live.NamesOtherActivity;

    private TimeSpan GetDesiredInterval()
    {
        if (!_autoEnabled || !_frameSource.IsSupported || IsIdleOrPausedLocked())
            return IdlePollInterval;
        if (_wasShopOpen)
            return OpenShopPollInterval;
        if (_live.IsConnected)
            return ClosedShopPollInterval;
        return IdlePollInterval;
    }

    private void RescheduleTimerLocked()
    {
        if (_disposed || _timer is null)
            return;
        _timer.Change(GetDesiredInterval(), Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        ITimer? timer;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            timer = _timer;
            _timer = null;
        }
        _disposeCts.Cancel();
        _scanner.DisposeMatcher();
        timer?.Dispose();

        bool entered = _scanGate.Wait(TimeSpan.FromMilliseconds(500));
        try
        {
            _frameSource.Dispose();
        }
        finally
        {
            if (entered)
                _scanGate.Release();
        }
    }
}
