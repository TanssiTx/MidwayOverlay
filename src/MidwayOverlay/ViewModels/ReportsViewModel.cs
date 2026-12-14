using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed record ReportHistoryRow(
    Guid Id,
    string Title,
    string Meta,
    string Status,
    string ShortLabel = "",
    string SourceBadge = "",
    bool IsSelected = false,
    bool IsDetailed = false,
    bool IsPending = false);
public enum ReportPanel { Detail, History, Import, Share }
public enum ReportDetailSection { Items, Stats, Rounds, Timeline }

public sealed partial class ReportsViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan DefaultAutoPollInterval = TimeSpan.FromMinutes(15);
    private const int MaxAutoPollAttempts = 24;

    private sealed class AutoPollEntry(DateTimeOffset? lastCheckedAt, DateTimeOffset nextDueAt, int unchangedAttempts, bool pausedByFailure)
    {
        public DateTimeOffset? LastCheckedAt { get; set; } = lastCheckedAt;
        public DateTimeOffset NextDueAt { get; set; } = nextDueAt;
        public int UnchangedAttempts { get; set; } = unchangedAttempts;
        public bool PausedByFailure { get; set; } = pausedByFailure;
    }

    private readonly IMatchJournal _journal;
    private readonly ActivityCatalog _catalog;
    private readonly IIconCatalog _icons;
    private readonly Action<MatchPlayer,string?> _saveAsBuild;
    private readonly Action<string>? _inspectEquipment;
    private readonly TimeSpan _autoPollInterval;
    private readonly CancellationTokenSource _pollCts = new();
    private readonly AutomaticRequests _autoLookup = new();
    internal CancellationToken AutoLookupToken => _autoLookup.Token;
    private readonly object _pollLock = new();
    private readonly Dictionary<ulong, AutoPollEntry> _pollEntries = [];
    private ulong? _autoPollingMatchId;
    private CancellationTokenSource? _job;
    private int _updateQueued, _renderVersion;
    private bool _disposed;
    private bool _syncingCaptureFlag;
    private bool _choseImport;
    private Guid? _browsingRun;
    private byte[]? _png;
    private byte[]? _exportBytes;

    public event Action<int>? CarrierJumped;
    public event Action? ScrollResetRequested;
    private double _availableWidth;
    internal Action<bool>? SetAutoCaptureCallback { get; set; }
    internal Action? RetryCaptureCallback { get; set; }
    internal Action? OpenCaptureFolderCallback { get; set; }

    [ObservableProperty] private ReportHistoryRow[] _history = [];
    [ObservableProperty] private ReportRunDisplay? _current;
    [ObservableProperty] private ReportPlayerCard? _selectedPlayer;
    [ObservableProperty] private ReportPanel _panel;
    [ObservableProperty] private ReportDetailSection _section;
    [ObservableProperty] private bool _groupByEffect;
    [ObservableProperty] private string _matchNumber = "";
    [ObservableProperty] private string _sharedSummaryInput = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSummaryPreview))] private ReportRunDisplay? _summaryPreview;
    public bool HasSummaryPreview => SummaryPreview is not null;
    partial void OnSharedSummaryInputChanged(string value) => SummaryPreview = null;
    [ObservableProperty] private string _feedback = "";
    [ObservableProperty] private bool _feedbackIsError;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private ReportImageScope _imageScope;
    [ObservableProperty] private bool _includeMatchId;
    [ObservableProperty] private bool _useWebpFormat;
    [ObservableProperty] private Bitmap? _preview;
    [ObservableProperty] private int _pageIndex;
    [ObservableProperty] private int _pageCount;
    [ObservableProperty] private bool _rendering;
    [ObservableProperty] private Guid? _pendingDeleteHistoryId;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanChangeCapture))] private bool _autoCaptureGameCache;
    [ObservableProperty] private string _captureStatusText = "已关闭";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowGsiUnavailableHint), nameof(AutoCaptureTooltip), nameof(CanChangeCapture))]
    private bool _isGsiLaunchAvailable;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AutoCaptureTooltip))]
    private string _gsiUnavailableReason = "";
    [ObservableProperty] private bool _isCaptureExpanded;
    [ObservableProperty,
     NotifyPropertyChangedFor(
         nameof(UseSideBySideLoadout),
         nameof(ShowCarrierPane),
         nameof(ShowOverviewPane),
         nameof(ShowGroupingToggle),
         nameof(IsCompactNarrow),
         nameof(EquipmentColumns),
         nameof(KpiColumns),
         nameof(RosterColumns),
         nameof(ShowWideToolbarCaption))]
    private bool _isWideLayout;

    public string ReplayDirectoryPath { get; }
    public bool HasDetectedReplayDirectory { get; }
    public string OpenDotaUrlTemplate => "https://api.opendota.com/api/matches/<比赛编号>?meta=1";
    public bool ShowGsiUnavailableHint => !IsGsiLaunchAvailable;
    public string AutoCaptureTooltip => IsGsiLaunchAvailable
        ? "实验功能：侦测到对局结束后自动读取本机同场录像/元数据，无需手动导入。"
        : GsiUnavailableReason;
    public bool CaptureActive => AutoCaptureGameCache;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowCaptureIndicator))]
    private bool _otherCaptureEnabled;
    public bool ShowCaptureIndicator => CaptureActive || OtherCaptureEnabled;
    public bool CanChangeCapture => IsGsiLaunchAvailable || CaptureActive;
    public bool NeedsDeleteHistoryConfirm => PendingDeleteHistoryId.HasValue;
    public string DeleteHistoryPrompt => History.FirstOrDefault(h => h.Id == PendingDeleteHistoryId) is { } h
        ? $"删除历史记录「{h.ShortLabel}」？此操作会移除本地战报文件。" : "";

    public bool HasRun => Current is not null;
    public bool HasPlayer => SelectedPlayer is not null;
    public bool HasHistory => History.Length > 0;
    public bool ShowDetail => Panel == ReportPanel.Detail && HasRun;
    public bool ShowHistory => Panel == ReportPanel.History;
    public bool ShowImport => Panel == ReportPanel.Import;
    public bool ShowShare => Panel == ReportPanel.Share;
    public bool ShowTopRefreshButton => ShowDetail && Current?.Run.MatchId is > 0;
    public bool ShowItems => Section == ReportDetailSection.Items;
    public bool ShowStats => Section == ReportDetailSection.Stats;
    public bool ShowRounds => Section == ReportDetailSection.Rounds;
    public bool ShowTimeline => Section == ReportDetailSection.Timeline;
    public bool UseSideBySideLoadout => IsWideLayout && (_availableWidth <= 0 || _availableWidth >= 600);
    public bool ShowCarrierPane => UseSideBySideLoadout || !GroupByEffect;
    public bool ShowOverviewPane => UseSideBySideLoadout || GroupByEffect;
    public bool ShowGroupingToggle => !UseSideBySideLoadout;
    public bool IsCompactNarrow => !IsWideLayout && _availableWidth > 0 && _availableWidth < 330;
    public int EquipmentColumns => IsCompactNarrow ? 2 : 3;
    public int KpiColumns => UseSideBySideLoadout && (_availableWidth <= 0 || _availableWidth >= 740) ? 6
        : IsCompactNarrow ? 2 : 3;
    public int RosterColumns
    {
        get
        {
            int count = Current?.Players.Length ?? 0;
            if (count <= 1) return 1;
            if (UseSideBySideLoadout) return Math.Min(count, 4);
            return 2;
        }
    }
    public string CurrentRunToolbarLabel => Current?.HistoryLabel ?? "";
    public bool ShowWideToolbarCaption => UseSideBySideLoadout && ShowDetail && CurrentRunToolbarLabel.Length > 0;
    public bool HasFeedback => Feedback.Length > 0;
    public bool CanExport => _exportBytes is not null && !Rendering && ShowShare;
    public bool CanShareCurrent => Current?.Run.Report is { IsConfirmedMidway: true, MatchId: > 0 };
    public string SummaryShareLink => Current?.Run.Report is { Players.Length: > 0 } r && SelectedPlayer is { } p
        ? PortableSettlementCodec.PackSummaryLink(r, p.Player.Slot) : "";
    public bool HasSummaryShareLink => SummaryShareLink.Length > 0;
    public bool HasMultiplePages => PageCount > 1;
    public bool CanPreviousPage => PageIndex > 0 && !Rendering;
    public bool CanNextPage => PageIndex+1 < PageCount && !Rendering;
    public bool CanRefresh => !Busy && Current?.Run.MatchId is >0;
    public bool NeedsDetail => Current is { Detailed:false,Run.Phase:not RunPhase.Recording };
    public bool ShowNotice => Current?.HasNotice == true && !NeedsDetail;
    public bool IsCurrentAutoPolling
    {
        get
        {
            if (Current?.Run.MatchId is not { } mid) return false;
            lock (_pollLock) return _autoPollingMatchId == mid;
        }
    }
    public string PendingStatusTitle => BuildPendingStatusTitle();
    public string PendingNotice => Current?.Run.Report?.PublicationId is not null ? "这份网站作品只包含发布者提供的基础资料；未公开比赛号。"
        : Current?.Run.MatchId is null
        ? "本段记录没有比赛号，无法自动匹配录像。可以另作参考战报导入。"
        : Current is { } current && CaptureStatus(current.Run) is not null ? "可在选项 → 采集查看进度，或导入同场完整录像。"
        : Current?.Notice is { Length: > 0 } n ? n : "OpenDota 详细结算可能延迟返回，可手动刷新或导入同场 .dem 录像补全。";
    public string AutoPollStatusText => BuildAutoPollStatusText();
    public bool HasAutoPollStatus => AutoPollStatusText.Length > 0;
    public bool SummaryCardImage => ImageScope == ReportImageScope.SummaryCard;
    public bool TeamImage => ImageScope == ReportImageScope.Team;
    public bool PlayerImage => ImageScope == ReportImageScope.Player;
    public bool RoundImage => ImageScope == ReportImageScope.Rounds;
    public bool IsPngFormat => !UseWebpFormat;
    public bool IsWebpFormat => UseWebpFormat;
    public string SaveImageButtonLabel => UseWebpFormat ? "保存 WebP" : "保存 PNG";
    public string PageText => Rendering ? "正在排版…" : PageCount > 0 ? $"第 {PageIndex+1} / {PageCount} 张" : "";
    public string HistoryButton => History.Length > 0 ? $"历史 {History.Length}" : "历史";
    public bool CanSaveAsBuild => SelectedPlayer is { Items.Length: > 0 };

    public ReportsViewModel(
        IMatchJournal journal,
        ActivityCatalog catalog,
        IIconCatalog icons,
        Action<MatchPlayer,string?> saveAsBuild,
        TimeSpan? autoPollInterval = null,
        Action<string>? inspectEquipment = null)
    {
        _journal = journal; _catalog = catalog; _icons = icons; _saveAsBuild = saveAsBuild;
        _inspectEquipment = inspectEquipment;
        _autoPollInterval = autoPollInterval ?? DefaultAutoPollInterval;
        string? detectedDota = null;
        try { if (GsiConfigInstaller.FindSteamRoot() is { } root) detectedDota = GsiConfigInstaller.FindDotaDirectory(root); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { Trace.TraceWarning($"未能定位本机录像目录：{ex.GetType().Name}"); }
        if (detectedDota is not null)
        {
            ReplayDirectoryPath = Path.Combine(detectedDota, "replays");
            HasDetectedReplayDirectory = true;
        }
        else
        {
            ReplayDirectoryPath = @"<Steam库>\steamapps\common\dota 2 beta\game\dota\replays";
            HasDetectedReplayDirectory = false;
        }
        _autoLookup.SetEnabled(true);
        _journal.Changed += OnJournalChanged;
        Reload();
        if (!HasRun) Panel = ReportPanel.Import;
        if (_autoPollInterval > TimeSpan.Zero)
            _ = RunAutoPollLoopAsync(_pollCts.Token);
    }

    public void UpdateAvailableWidth(double width)
    {
        if (width <= 0 || double.IsNaN(width) || double.IsInfinity(width) || Math.Abs(_availableWidth - width) < 1) return;
        bool prevSideBySide = UseSideBySideLoadout;
        bool prevCompact = IsCompactNarrow;
        int prevEquip = EquipmentColumns;
        int prevKpi = KpiColumns;
        int prevRoster = RosterColumns;
        bool prevCaption = ShowWideToolbarCaption;
        _availableWidth = width;
        if (prevSideBySide != UseSideBySideLoadout)
        {
            OnPropertyChanged(nameof(UseSideBySideLoadout));
            OnPropertyChanged(nameof(ShowCarrierPane));
            OnPropertyChanged(nameof(ShowOverviewPane));
            OnPropertyChanged(nameof(ShowGroupingToggle));
        }
        if (prevCompact != IsCompactNarrow) OnPropertyChanged(nameof(IsCompactNarrow));
        if (prevEquip != EquipmentColumns) OnPropertyChanged(nameof(EquipmentColumns));
        if (prevKpi != KpiColumns) OnPropertyChanged(nameof(KpiColumns));
        if (prevRoster != RosterColumns) OnPropertyChanged(nameof(RosterColumns));
        if (prevCaption != ShowWideToolbarCaption) OnPropertyChanged(nameof(ShowWideToolbarCaption));
    }

    public void UpdateGsiLaunchAvailability(bool available, string reason)
    {
        IsGsiLaunchAvailable = available;
        GsiUnavailableReason = reason;
    }

    public void SyncAutoCaptureState(bool enabled, string status)
    {
        _syncingCaptureFlag = true;
        try
        {
            AutoCaptureGameCache = enabled;
            CaptureStatusText = status;
            OnPropertyChanged(nameof(CaptureActive));
        }
        finally { _syncingCaptureFlag = false; }
    }

    partial void OnAutoCaptureGameCacheChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowCaptureIndicator));
        OnPropertyChanged(nameof(CaptureActive));
        if (!_syncingCaptureFlag) SetAutoCaptureCallback?.Invoke(value);
    }

    [RelayCommand] private void RetryCapture() => RetryCaptureCallback?.Invoke();
    [RelayCommand] private void OpenCaptureFolder() => OpenCaptureFolderCallback?.Invoke();

    internal static bool IsEligibleForAutoPoll(MatchRun run) =>
        run.MatchId is > 0 &&
        run.Report?.Coverage != ReportCoverage.Detailed &&
        run.Phase != RunPhase.Recording &&
        (run.Report?.IsConfirmedMidway == true ||
         run.Report?.Won is not null ||
         (run.Phase is RunPhase.Ended or RunPhase.Interrupted && run.Timeline.Length > 0));

    private bool CanAutoPoll(MatchRun run) =>
        IsEligibleForAutoPoll(run) && (AutoLookupEnabled?.Invoke() ?? true);

    internal Func<bool>? AutoLookupEnabled { get; set; }
    internal Func<ulong, string?>? DirectCaptureStatus { get; set; }
    private string? CaptureStatus(MatchRun run) => run.MatchId is { } id ? DirectCaptureStatus?.Invoke(id) : null;
    internal void CaptureChanged()
    {
        if (_disposed) return;
        _autoLookup.SetEnabled(AutoLookupEnabled?.Invoke() ?? true);
        Reload();
        OnPropertyChanged(nameof(PendingNotice));
    }

    private string BuildPendingStatusTitle()
    {
        if (Current is not { } cur || !NeedsDetail) return "";
        if (cur.Run.Report?.PublicationId is not null) return "网站参考 · 基础战绩";
        if (cur.Run.MatchId is not { } mid) return "本地记录缺少比赛号";
        if (CaptureStatus(cur.Run) is not null) return "赛后自动采集";
        if (IsCurrentAutoPolling) return "正在检测 OpenDota 数据更新…";
        if (CanAutoPoll(cur.Run))
        {
            lock (_pollLock)
            {
                if (_pollEntries.TryGetValue(mid, out var entry) && entry.PausedByFailure)
                    return "自动刷新已暂停，可手动刷新";
            }
            return "等待 OpenDota 同步活动详情";
        }
        if (IsEligibleForAutoPoll(cur.Run)) return "等待手动补全结算";
        return cur.Run.Report is not null ? "基础战绩（未确认活动身份）" : "等待补全完整活动结算";
    }

    private string BuildAutoPollStatusText()
    {
        if (Current is not { } cur || !NeedsDetail || cur.Run.MatchId is not { } mid) return "";
        if (CaptureStatus(cur.Run) is { } capture) return capture;
        if (IsCurrentAutoPolling) return "正在向 OpenDota 查询本场最新结算数据…";
        if (!(AutoLookupEnabled?.Invoke() ?? true))
            return "未开启自动查询 OpenDota。可点击「立即刷新」或导入本地 .dem 录像补全。";
        if (!CanAutoPoll(cur.Run))
            return "未确认有效迷乱奇境对局，不启用自动刷新（可手动刷新或导入本地 .dem 录像）。";
        if (_autoPollInterval <= TimeSpan.Zero)
            return "自动定时检测未启用，请点击「立即刷新」或导入本地 .dem 录像。";
        string cadence = FormatInterval(_autoPollInterval);
        lock (_pollLock)
        {
            if (_pollEntries.TryGetValue(mid, out var entry))
            {
                if (entry.PausedByFailure)
                    return "上次自动检测返回无效或未收录状态，已停止自动刷新；可手动点击刷新重试。";
                if (entry.UnchangedAttempts >= MaxAutoPollAttempts)
                    return "已连续自动检测 6 小时仍未返回详细结算，请手动点击刷新或导入同场 .dem 录像。";
                string checkedText = entry.LastCheckedAt is { } lc ? $"上次检测 {lc.ToLocalTime():HH:mm}" : "已加入自动检测";
                return $"有效对局 · 每 {cadence} 自动刷新 · {checkedText} · 下次约 {entry.NextDueAt.ToLocalTime():HH:mm}";
            }
        }
        return $"有效对局 · 每 {cadence} 自动刷新一次，取得完整详情后自动停止。";
    }

    private static string FormatInterval(TimeSpan span) =>
        span.TotalMinutes >= 1 ? $"{Math.Max(1, (int)Math.Round(span.TotalMinutes))} 分钟" : $"{Math.Max(1, (int)Math.Ceiling(span.TotalSeconds))} 秒";

    private void SyncAutoPollEntries(MatchRun[] runs)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_pollLock)
        {
            HashSet<ulong> keep = [];
            foreach (var run in runs)
            {
                if (!CanAutoPoll(run) || run.MatchId is not { } mid) continue;
                if (CaptureStatus(run) is not null) continue;
                keep.Add(mid);
                if (!_pollEntries.ContainsKey(mid))
                    _pollEntries[mid] = new AutoPollEntry(run.Report?.RetrievedAt, now + _autoPollInterval, 0, false);
            }
            foreach (ulong stale in _pollEntries.Keys.Where(k => !keep.Contains(k)).ToArray())
                _pollEntries.Remove(stale);
        }
    }

    private void RecordManualCheck(MatchRun run)
    {
        if (run.MatchId is not { } mid) return;
        var now = DateTimeOffset.UtcNow;
        lock (_pollLock)
        {
            if (CanAutoPoll(run))
                _pollEntries[mid] = new AutoPollEntry(now, now + _autoPollInterval, 0, false);
            else
                _pollEntries.Remove(mid);
        }
    }

    private async Task RunAutoPollLoopAsync(CancellationToken ct)
    {
        TimeSpan tick = _autoPollInterval < TimeSpan.FromSeconds(15) ? _autoPollInterval : TimeSpan.FromSeconds(15);
        if (tick < TimeSpan.FromMilliseconds(20)) tick = TimeSpan.FromMilliseconds(20);
        using var timer = new PeriodicTimer(tick);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (_disposed || Busy) continue;
                var lookupToken = AutoLookupToken;
                if (lookupToken.IsCancellationRequested) continue;
                ulong? dueMatchId = PickNextDueMatchId();
                if (dueMatchId is not { } matchId) continue;

                lock (_pollLock)
                {
                    if (_disposed || Busy) continue;
                    _autoPollingMatchId = matchId;
                }
                NotifyAutoPollChanged();
                try
                {
                    lookupToken.ThrowIfCancellationRequested();
                    var updated = await _journal.RefreshAsync(matchId, lookupToken).ConfigureAwait(false);
                    lookupToken.ThrowIfCancellationRequested();
                    var now = DateTimeOffset.UtcNow;
                    bool becameDetailed = updated.Report?.Coverage == ReportCoverage.Detailed;
                    lock (_pollLock)
                    {
                        if (becameDetailed || !CanAutoPoll(updated))
                        {
                            _pollEntries.Remove(matchId);
                        }
                        else if (_pollEntries.TryGetValue(matchId, out var entry))
                        {
                            entry.LastCheckedAt = now;
                            entry.NextDueAt = now + _autoPollInterval;
                            entry.UnchangedAttempts++;
                            entry.PausedByFailure = false;
                        }
                    }
                    if (becameDetailed)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (!_disposed && Current?.Run.MatchId == matchId)
                                SetFeedback("已自动检测到 OpenDota 活动详情并完成更新。");
                        });
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException) when (lookupToken.IsCancellationRequested)
                {
                    // 取消本轮请求，但保留定时器以便用户重新开启。
                    continue;
                }
                catch (Exception ex) when (ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound }
                                           or InvalidDataException or NotSupportedException or FormatException)
                {
                    Trace.TraceWarning($"战报自动检测停止（比赛 {matchId}）：{ex.Message}");
                    lock (_pollLock)
                    {
                        if (_pollEntries.TryGetValue(matchId, out var entry))
                        {
                            entry.LastCheckedAt = DateTimeOffset.UtcNow;
                            entry.PausedByFailure = true;
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TimeoutException or OperationCanceledException or IOException or UnauthorizedAccessException or JsonException or ObjectDisposedException)
                {
                    Trace.TraceWarning($"战报自动检测暂未成功（比赛 {matchId}）：{ex.Message}");
                    var now = DateTimeOffset.UtcNow;
                    lock (_pollLock)
                    {
                        if (_pollEntries.TryGetValue(matchId, out var entry))
                        {
                            entry.LastCheckedAt = now;
                            entry.NextDueAt = now + _autoPollInterval;
                            entry.UnchangedAttempts++;
                        }
                    }
                }
                finally
                {
                    lock (_pollLock) _autoPollingMatchId = null;
                    NotifyAutoPollChanged();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            _pollCts.Dispose();
        }
    }

    private ulong? PickNextDueMatchId()
    {
        var runs = _journal.Runs;
        var now = DateTimeOffset.UtcNow;
        lock (_pollLock)
        {
            foreach (var run in runs)
            {
                if (!CanAutoPoll(run) || run.MatchId is not { } mid) continue;
                if (CaptureStatus(run) is not null) continue;
                if (!_pollEntries.TryGetValue(mid, out var entry)) continue;
                if (entry.PausedByFailure || entry.UnchangedAttempts >= MaxAutoPollAttempts) continue;
                if (now >= entry.NextDueAt) return mid;
            }
        }
        return null;
    }

    private void NotifyAutoPollChanged()
    {
        void Notify()
        {
            if (_disposed) return;
            OnPropertyChanged(nameof(IsCurrentAutoPolling));
            OnPropertyChanged(nameof(PendingStatusTitle));
            OnPropertyChanged(nameof(AutoPollStatusText));
            OnPropertyChanged(nameof(HasAutoPollStatus));
        }
        if (Dispatcher.UIThread.CheckAccess()) Notify();
        else Dispatcher.UIThread.Post(Notify);
    }

    private void OnJournalChanged()
    {
        if (_disposed || Interlocked.Exchange(ref _updateQueued,1) == 1) return;
        Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref _updateQueued,0); if (!_disposed) Reload(); });
    }

    private void Reload(Guid? preferred = null)
    {
        var runs = _journal.Runs.OrderByDescending(r=>r.UpdatedAt).ToArray();
        SyncAutoPollEntries(runs);
        // 默认跟随新收到的比赛；查看旧战报、分享或主动导入时保留玩家的位置。
        var incoming = (_browsingRun is null || _browsingRun != Current?.Run.Id) && Panel == ReportPanel.Detail
            ? runs.FirstOrDefault(r => !History.Any(h => h.Id == r.Id)) : null;
        var key = preferred ?? incoming?.Id ?? Current?.Run.Id;
        var run = runs.FirstOrDefault(r=>r.Id == key) ?? runs.FirstOrDefault();
        History = runs.Select(r =>
        {
            var localKey = r.HeroKey ?? (r.LocalHeroId is { } heroId ? _catalog.HeroKey(heroId) : null);
            string heroName = localKey is { } k ? ReportRunDisplay.Name(_catalog, k, "活动对局")
                : r.Report?.Players.FirstOrDefault() is { } p
                    ? (_catalog.HeroKey(p.HeroId) is null ? $"玩家槽位 {p.Slot}" : _catalog.HeroName(p.HeroId))
                    : "活动对局";
            bool detailed = r.Report?.Coverage == ReportCoverage.Detailed;
            bool pending = r.Phase != RunPhase.Recording && !detailed;
            string status = r.Phase == RunPhase.Recording ? "记录中"
                : detailed ? "完整详情"
                : CaptureStatus(r) is not null ? "采集中"
                : CanAutoPoll(r) ? "等待更新"
                : r.Report is not null ? "基础战绩"
                : r.Phase == RunPhase.Interrupted ? "中断"
                : "待补全";
            string sourceBadge = r.Report?.Source switch
            {
                ReportSource.Replay => "本地录像",
                ReportSource.Metadata => "赛后元数据",
                ReportSource.SavedJson => "本地 JSON",
                ReportSource.OpenDota => "OpenDota",
                _ => "本机记录",
            };
            if(r.Report?.PublicationId is not null)sourceBadge="网站作品";
            string shortLabel = r.MatchId is { } mid ? $"{heroName} · {mid}" : r.Report?.PublicationId is not null ? $"{heroName} · 网站作品" : $"{heroName} · 本地记录";
            return new ReportHistoryRow(
                r.Id,
                heroName + (r.Report?.DurationSeconds is { } sec ? $"  ·  {ReportRunDisplay.Clock(sec)}" : ""),
                $"{r.StartedAt.ToLocalTime():MM-dd HH:mm}   ·   {(r.MatchId is { } id ? $"比赛 {id}" : r.Report?.PublicationId is not null ? "网站匿名参考" : "比赛号待确认")}",
                status,
                ShortLabel: shortLabel,
                SourceBadge: r.Report?.CaptureRunId.HasValue == true ? "自动采集 · " + sourceBadge : sourceBadge,
                IsSelected: run is not null && r.Id == run.Id,
                IsDetailed: detailed,
                IsPending: pending);
        }).ToArray();
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryButton));
        OnPropertyChanged(nameof(CurrentRunToolbarLabel));
        OnPropertyChanged(nameof(ShowWideToolbarCaption));
        if (ReferenceEquals(run, Current?.Run))
        {
            NotifyAutoPollChanged();
            return;
        }
        bool same = run is not null && run.Id == Current?.Run.Id;
        var slot = same ? SelectedPlayer?.Player.Slot : null;
        bool correctedSelf = slot.HasValue && slot == Current?.Run.LocalPlayerSlot &&
            run?.LocalPlayerSlot is not null && slot != run.LocalPlayerSlot;
        if (correctedSelf) slot = run!.LocalPlayerSlot;
        var openItems = same && !correctedSelf && SelectedPlayer is not null
            ? SelectedPlayer.Items.Where(i=>i.Expanded).Select(i=>i.Item.RecordIndex).ToHashSet() : [];
        Current = run is null ? null : new ReportRunDisplay(run,_catalog,_icons);
        var roster = Current?.Players ?? [];
        SelectedPlayer = roster.FirstOrDefault(p=>p.Player.Slot==(slot ?? run?.Report?.PublicationPlayerSlot ?? run?.LocalPlayerSlot)) ?? roster.FirstOrDefault();
        if (SelectedPlayer is { } selected)
        {
            selected.IsSelected = true;
            foreach(var item in selected.Items) item.Expanded=openItems.Contains(item.Item.RecordIndex);
        }
        if (!same) { GroupByEffect=false; Section = roster.Length>0 ? ReportDetailSection.Items : ReportDetailSection.Timeline; }
        if (run is null && Panel != ReportPanel.History) Panel = ReportPanel.Import;
        else if (run is not null && Panel == ReportPanel.Import && !_choseImport && !Busy &&
            MatchNumber.Length == 0 && SharedSummaryInput.Length == 0) Panel = ReportPanel.Detail;
        else if (same && ShowShare) _ = RefreshPreviewAsync();
        NotifyRun();
        if (!same && run is not null) ScrollResetRequested?.Invoke();
    }

    private void NotifyRun()
    {
        foreach(string property in new[] { nameof(HasRun),nameof(HasPlayer),nameof(ShowDetail),nameof(ShowTopRefreshButton),
                    nameof(CanRefresh),nameof(NeedsDetail),nameof(ShowNotice),
                    nameof(PendingStatusTitle),nameof(PendingNotice),nameof(AutoPollStatusText),nameof(HasAutoPollStatus),
                    nameof(IsCurrentAutoPolling),nameof(CanSaveAsBuild),nameof(CanShareCurrent),
                    nameof(SummaryShareLink),nameof(HasSummaryShareLink),nameof(RosterColumns),
                    nameof(CurrentRunToolbarLabel),nameof(ShowWideToolbarCaption) }) OnPropertyChanged(property);
    }
    partial void OnSelectedPlayerChanged(ReportPlayerCard? oldValue,ReportPlayerCard? newValue)
    {
        if(oldValue is not null) oldValue.IsSelected=false;
        if(newValue is not null) newValue.IsSelected=true;
        OnPropertyChanged(nameof(HasPlayer)); OnPropertyChanged(nameof(CanSaveAsBuild));
        OnPropertyChanged(nameof(SummaryShareLink)); OnPropertyChanged(nameof(HasSummaryShareLink));
    }
    partial void OnPanelChanged(ReportPanel value)
    {
        foreach(string p in new[]{ nameof(ShowDetail),nameof(ShowHistory),nameof(ShowImport),nameof(ShowShare),
                    nameof(ShowTopRefreshButton),nameof(CanExport),
                    nameof(ShowWideToolbarCaption) }) OnPropertyChanged(p);
        if(value!=ReportPanel.Share) ClearPreview();
        if(value!=ReportPanel.History) CancelDeleteHistory();
    }
    partial void OnSectionChanged(ReportDetailSection value)
    {
        OnPropertyChanged(nameof(ShowItems)); OnPropertyChanged(nameof(ShowStats));OnPropertyChanged(nameof(ShowRounds));OnPropertyChanged(nameof(ShowTimeline));
    }
    partial void OnFeedbackChanged(string value)=>OnPropertyChanged(nameof(HasFeedback));
    partial void OnBusyChanged(bool value)=>OnPropertyChanged(nameof(CanRefresh));
    partial void OnIncludeMatchIdChanged(bool value){if(ShowShare)_=RefreshPreviewAsync();}
    partial void OnUseWebpFormatChanged(bool value)
    {
        OnPropertyChanged(nameof(IsPngFormat)); OnPropertyChanged(nameof(IsWebpFormat)); OnPropertyChanged(nameof(SaveImageButtonLabel));
        if(ShowShare) _=RefreshPreviewAsync();
    }
    partial void OnImageScopeChanged(ReportImageScope value)
    { OnPropertyChanged(nameof(SummaryCardImage)); OnPropertyChanged(nameof(TeamImage));OnPropertyChanged(nameof(PlayerImage));OnPropertyChanged(nameof(RoundImage)); }
    partial void OnPendingDeleteHistoryIdChanged(Guid? value)
    { OnPropertyChanged(nameof(NeedsDeleteHistoryConfirm)); OnPropertyChanged(nameof(DeleteHistoryPrompt)); }

    public void SetFeedback(string message,bool error=false){if(_disposed)return;FeedbackIsError=error;Feedback=message;}
    [RelayCommand] private void ToggleCapturePanel() => IsCaptureExpanded = !IsCaptureExpanded;
    internal bool CloseSubpage()
    {
        if (IsCaptureExpanded) IsCaptureExpanded = false;
        else if (NeedsDeleteHistoryConfirm) CancelDeleteHistory();
        else if (ShowHistory || ShowShare || ShowImport && HasRun) BackToReport();
        else return false;
        return true;
    }
    [RelayCommand] private void OpenHistory() { SetFeedback(""); Panel=ReportPanel.History; }
    [RelayCommand] private void OpenImport() { SetFeedback(""); _choseImport=true; Panel=ReportPanel.Import; }
    [RelayCommand] private void BackToReport() { SetFeedback(""); Panel=HasRun ? ReportPanel.Detail : ReportPanel.Import; }
    [RelayCommand] private void SelectHistory(ReportHistoryRow? row)
    {
        if (row is null) return;
        _browsingRun = row.Id;
        Reload(row.Id);
        SetFeedback("");
        Panel = ReportPanel.Detail;
        ScrollResetRequested?.Invoke();
    }
    [RelayCommand] private void RequestDeleteHistory(ReportHistoryRow? row) { if (row is not null) PendingDeleteHistoryId = row.Id; }
    [RelayCommand] private void CancelDeleteHistory() => PendingDeleteHistoryId = null;
    [RelayCommand] private async Task ConfirmDeleteHistoryAsync()
    {
        if (PendingDeleteHistoryId is not { } id) return;
        PendingDeleteHistoryId = null;
        try
        {
            bool deleted = await _journal.DeleteAsync(id);
            if (deleted) SetFeedback("已删除本地战报记录。");
            else SetFeedback("未能删除该条记录。", true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetFeedback("删除失败，请检查文件权限。", true);
            Trace.TraceWarning($"删除战报失败：{ex.Message}");
        }
        catch (InvalidOperationException ex) { SetFeedback(ex.Message, true); }
    }
    [RelayCommand] private void InspectEquipment(string? itemKey)
    {
        if (!string.IsNullOrWhiteSpace(itemKey)) _inspectEquipment?.Invoke(itemKey);
    }
    [RelayCommand] private void ImportSummaryLink()
    {
        try
        {
            var (report, selectedSlot) = PortableSettlementCodec.UnpackSummaryLink(SharedSummaryInput);
            var previewRun = new MatchRun { MatchId = null, Phase = RunPhase.Reference, Report = report, LocalPlayerSlot = selectedSlot };
            var preview = new ReportRunDisplay(previewRun, _catalog, _icons);
            foreach (var card in preview.Players) card.IsSelected = card.Player.Slot == selectedSlot;
            SummaryPreview = preview;
            SetFeedback("");
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or FormatException)
        {
            SetFeedback(ex.Message, true);
        }
    }
    [RelayCommand] private void PickPlayer(ReportPlayerCard? player)
    {
        if (player is null) return;
        bool changed = !ReferenceEquals(SelectedPlayer, player);
        SelectedPlayer = player;
        if (changed) ScrollResetRequested?.Invoke();
    }
    [RelayCommand] private void PickSection(string section)
    {
        Section=section switch {"Stats"=>ReportDetailSection.Stats,"Rounds"=>ReportDetailSection.Rounds,
            "Timeline"=>ReportDetailSection.Timeline,_=>ReportDetailSection.Items};
    }
    [RelayCommand] private void ToggleItem(ReportItemCard? item)
    {
        if(item is null || SelectedPlayer is null) return;
        bool open=!item.Expanded;
        foreach(var i in SelectedPlayer.Items)
        {
            i.Expanded = open && ReferenceEquals(i,item);
            i.Highlighted = false;
        }
    }
    [RelayCommand] private void PickGrouping(string group) => GroupByEffect = group == "Effect";
    partial void OnGroupByEffectChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowCarrierPane));
        OnPropertyChanged(nameof(ShowOverviewPane));
    }
    [RelayCommand] private void JumpToCarrier(int itemRecordIndex)
    {
        if (SelectedPlayer is null) return;
        Section = ReportDetailSection.Items;
        GroupByEffect = false;
        foreach (var item in SelectedPlayer.Items)
        {
            bool match = item.Item.RecordIndex == itemRecordIndex;
            item.Expanded = match;
            item.Highlighted = match;
        }
        CarrierJumped?.Invoke(itemRecordIndex);
    }
    [RelayCommand] private void ExpandAllItems()
    {
        if (SelectedPlayer is null) return;
        bool anyCollapsed = SelectedPlayer.MainItems.Any(i => !i.Expanded && i.HasAffixes);
        foreach (var item in SelectedPlayer.MainItems)
        {
            item.Expanded = anyCollapsed && item.HasAffixes;
            item.Highlighted = false;
        }
    }
    [RelayCommand] private void SaveAsBuild()
    {
        if(SelectedPlayer is not { } p || !CanSaveAsBuild) return;
        _saveAsBuild(p.Player,p.HeroKey);
    }

    [RelayCommand] private async Task QueryAsync()
    {
        if(!ulong.TryParse(MatchNumber.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out var id) || id==0)
        {SetFeedback("请输入大于零的十进制比赛编号。",true);return;}
        await RunAsync(ct=>_journal.RefreshAsync(id,ct));
    }
    [RelayCommand] private async Task RefreshAsync()
    {
        if(Current?.Run.MatchId is { } id) await RunAsync(ct=>_journal.RefreshAsync(id,ct));
    }
    public Task ImportFileAsync(Stream stream,string fileName,ulong? expectedMatch = null) =>
        RunAsync(ct=>expectedMatch is { } id ? _journal.ImportForMatchAsync(id,stream,fileName,ct) : _journal.ImportAsync(stream,fileName,ct));
    [RelayCommand] private void CancelJob() => _job?.Cancel();
    private async Task RunAsync(Func<CancellationToken,Task<MatchRun>> work)
    {
        if (_disposed || Busy) return;
        using var cts = new CancellationTokenSource();
        _job=cts; Busy=true;SetFeedback("正在读取战报…");
        try
        {
            var run=await work(cts.Token); cts.Token.ThrowIfCancellationRequested();
            if(_disposed)return;
            RecordManualCheck(run);
            Reload(run.Id);Panel=ReportPanel.Detail;SetFeedback("");
        }
        catch(OperationCanceledException) when (cts.IsCancellationRequested) { if(!_disposed)SetFeedback("已取消。"); }
        catch(OperationCanceledException) { if(!_disposed)SetFeedback("查询超时，可以稍后再试或导入本地录像。",true); }
        catch(TimeoutException) { if(!_disposed)SetFeedback("查询超时，可以稍后再试或导入本地录像。",true); }
        catch(HttpRequestException ex)
        {
            Trace.TraceWarning($"战报查询失败：{ex.StatusCode} {ex.HttpRequestError}");
            SetFeedback(ex.StatusCode switch
            { HttpStatusCode.TooManyRequests=> ex.Message.StartsWith("OpenDota 请求受限",StringComparison.Ordinal) ? ex.Message : "OpenDota 暂时限流，请稍后再试或导入录像。", HttpStatusCode.NotFound=>"OpenDota 尚未收录这场比赛，可导入本地录像。",
                _=>"未能连接 OpenDota，请检查网络或导入本地录像。" },true);
        }
        catch(Exception ex) when(ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
        {
            Trace.TraceWarning($"战报读取失败：{ex.GetType().Name} {ex.Message}");
            SetFeedback(ex switch {
                NotSupportedException => "暂不支持这份战报的版本或格式。", JsonException or FormatException => "数据格式不正确，未替换原战报。",
                UnauthorizedAccessException => "无法访问文件，请检查读写权限。",
                InvalidDataException => ex.Message.Contains('_') ? "数据缺少有效的活动字段，未替换原战报。" : ex.Message,
                IOException => "文件读取或保存失败，请检查目录并重试。", _=>"输入数据无效，未能导入。" },true);
        }
        finally{_job=null;Busy=false;}
    }

    [RelayCommand] private async Task OpenShareAsync()
    {
        if(Current is null)return;
        SetFeedback("");ImageScope=ReportImageScope.SummaryCard;IncludeMatchId=false;UseWebpFormat=false;PageIndex=0;Panel=ReportPanel.Share;
        await RefreshPreviewAsync();
    }
    [RelayCommand] private async Task PickImageScopeAsync(string scope)
    {
        ImageScope=scope switch{"SummaryCard"=>ReportImageScope.SummaryCard,"Player"=>ReportImageScope.Player,"Rounds"=>ReportImageScope.Rounds,_=>ReportImageScope.Team};
        PageIndex=0;await RefreshPreviewAsync();
    }
    [RelayCommand] private void PickImageFormat(string format) => UseWebpFormat = string.Equals(format, "webp", StringComparison.OrdinalIgnoreCase);
    public byte[]? ExportPortableJsonBytes()
        => CanShareCurrent && Current?.Run.Report is { } r ? PortableSettlementCodec.WritePortableJson(r, _catalog) : null;
    public string SuggestedJsonFileName
        => $"迷乱奇境-战报-{(Current?.Run.MatchId is > 0 and var id ? id.ToString(CultureInfo.InvariantCulture) : DateTime.Now.ToString("yyyyMMdd-HHmmss"))}.json";
    [RelayCommand] private async Task PreviousPageAsync(){if(CanPreviousPage){PageIndex--;await RefreshPreviewAsync();}}
    [RelayCommand] private async Task NextPageAsync(){if(CanNextPage){PageIndex++;await RefreshPreviewAsync();}}
    public byte[]? CurrentPng => CanExport ? _png : null;
    public byte[]? CurrentExportImageBytes => CanExport ? _exportBytes : null;
    public ReportImageDocument CreateImageDocument() => new(Current ?? throw new InvalidOperationException("没有可导出的战报。"),SelectedPlayer,ImageScope,IncludeMatchId);
    public string SuggestedFileName
    {
        get
        {
            string label=ImageScope switch { ReportImageScope.SummaryCard => (SelectedPlayer?.Name ?? "综合") + "-战报", ReportImageScope.Player => SelectedPlayer?.Name+"-配装",ReportImageScope.Rounds=>"逐关记录",_=>"队伍战报" };
            string ext = UseWebpFormat ? ".webp" : ".png";
            return "迷乱奇境-"+label+(IncludeMatchId && Current?.Run.MatchId is { } id ? $"-{id}" : "")+
                   (PageCount>1 ? $"-{PageIndex+1:00}" : "")+ext;
        }
    }
    private async Task RefreshPreviewAsync()
    {
        if(Current is null || !ShowShare || _disposed)return;
        var run=Current;var player=SelectedPlayer;var scope=ImageScope;bool include=IncludeMatchId;bool webp=UseWebpFormat;
        int gen=++_renderVersion, requested=PageIndex;
        Rendering=true;_png=null;_exportBytes=null;NotifyImage();
        try
        {
            var (pngData, exportData, count, index)=await Task.Run(() => {
                using var document = new ReportImageDocument(run,player,scope,include);
                int valid=Math.Clamp(requested,0,document.PageCount-1);
                byte[] png = document.Render(valid, webp: false);
                byte[] exp = webp ? document.Render(valid, webp: true) : png;
                return (png, exp, document.PageCount, valid);
            });
            if(_disposed || _renderVersion!=gen)return;
            using var stream=new MemoryStream(pngData,writable:false);
            var next=new Bitmap(stream); var previous=Preview;Preview=next;previous?.Dispose();
            _png=pngData;_exportBytes=exportData;PageCount=count;PageIndex=index;
        }
        catch(Exception ex) when(ex is IOException or InvalidOperationException or ArgumentException)
        {
            if(_renderVersion!=gen)return;
            Trace.TraceWarning($"战报图片生成失败：{ex.GetType().Name}");
            SetFeedback("图片生成失败，战报仍然保留。",true);
        }
        finally{if(_renderVersion==gen){Rendering=false;NotifyImage();}}
    }
    private void NotifyImage()
    {
        foreach(string p in new[]{nameof(PageText),nameof(CanExport),nameof(CanPreviousPage),nameof(CanNextPage),nameof(HasMultiplePages),nameof(SaveImageButtonLabel)})OnPropertyChanged(p);
    }
    private void ClearPreview()
    {
        _renderVersion++;_png=null;_exportBytes=null;var old=Preview;Preview=null;old?.Dispose();Rendering=false;PageCount=0;PageIndex=0;NotifyImage();
    }
    public void Dispose()
    {
        if(_disposed)return;
        _disposed=true;_journal.Changed-=OnJournalChanged;_job?.Cancel();
        if (_autoPollInterval > TimeSpan.Zero) _pollCts.Cancel();
        else _pollCts.Dispose();
        _autoLookup.Dispose();
        ClearPreview();
    }
}
