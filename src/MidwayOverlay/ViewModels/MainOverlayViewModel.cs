using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.Services.ShopShelf;

namespace MidwayOverlay.ViewModels;

public enum OverlayTabSection
{
    Shop = 0,
    Bonus = 1,
    Stages = 2,
    Options = 3,
    Build = 4,
    Reports = 5,
    Codex = 6,
    Souvenirs = 7,
    Bosses = 8,
    Intermission = 9,
    Augments = 10,
    Route = 11,
    Hero = 12,
}

public enum EquipmentPoolFilter
{
    AllCraftable = 0,
    ShopPool = 1,
    DirectAntique = 2,
    CrossPoolAntique = 3,
    LtoOnly = 4,
    ComponentsOnly = 5,
    UncraftedAntique = 6,
    OwnedProgress = 7,
}

public sealed partial class ShopShelfCandidateViewModel : ObservableObject
{
    public string Key { get; }
    public string Name { get; }
    public string CostText { get; }
    public string RoleHint { get; }
    public IImage? Icon { get; }
    public bool HasIcon => Icon is not null;
    public bool HasRoleHint => RoleHint.Length > 0;

    [ObservableProperty]
    private bool _isOnShelf;

    public ShopShelfCandidateViewModel(string key, string name, int cost, string roleHint, IImage? icon, bool isOnShelf)
    {
        Key = key;
        Name = name;
        CostText = cost > 0 ? $"{cost:N0}" : "";
        RoleHint = roleHint;
        Icon = icon;
        _isOnShelf = isOnShelf;
    }
}

public sealed partial class HeroOptionViewModel : ObservableObject
{
    public HeroPoolProfile Profile { get; }
    public string Name => Profile.Name;
    public string PrimaryAttr => Profile.PrimaryAttr;
    public string UnlockLabel => Profile.UnlockLabel;
    public bool RequiresChapter2 => Profile.RequiresChapter2;
    public string PickerTooltip => $"{Name} · {UnlockLabel}";
    public string PoolSummary => $"商店 {Profile.ShopItems.Count} · 古董 {Profile.Antiques.Count} (+{Profile.ExtraAntiques.Count + (Profile.LtoAntiques?.Count ?? 0)} 可合)";
    public IImage? Portrait { get; }

    [ObservableProperty]
    private bool _isSelected;

    public HeroOptionViewModel(HeroPoolProfile profile, IImage? portrait)
    {
        Profile = profile;
        Portrait = portrait;
    }
}

public sealed class BonusSkillDisplayViewModel(BonusSkillEntry entry, IImage? icon)
{
    public string Name { get; } = entry.Name;
    public string CooldownText { get; } = string.IsNullOrWhiteSpace(entry.Cooldown) ? "被动" : $"冷却 {entry.Cooldown}";
    public string Description { get; } = entry.Description;
    public IImage? Icon { get; } = icon;
}

public sealed class NpcDealViewModel(NpcDealEntry entry, IImage? icon)
{
    public string Category => entry.Category;
    public string Name => entry.Name;
    public string WindowText => entry.WindowText;
    public IImage? Icon => icon;
    public bool HasIcon => Icon is not null;
    public string Benefit => $"{entry.BenefitLabel}：{entry.Benefit}";
    public string Penalty => $"{entry.PenaltyLabel}：{entry.Penalty}";
    public bool HasPenalty => entry.Penalty.Length > 0;
    public bool IsCost => entry.PenaltyLabel == "代价";
    public bool IsBenefit => entry.BenefitLabel == "收益";
}

public sealed partial class BonusRoundItemViewModel : ObservableObject
{
    public BonusRoundEntry Entry { get; }
    public string Key => Entry.Key;
    public string Name => Entry.Name;
    public string ActBadge => $"第 {Entry.Act} 幕";
    public string DurationText => Entry.DurationSeconds > 0 ? $"限时 {Entry.DurationSeconds} 秒" : "不限时";
    public string FirstPlaceGoldText => Entry.FirstPlaceGold > 0 ? $"头名 +{Entry.FirstPlaceGold:N0} 金" : "按表现结算";
    public string Objective => Entry.Objective;
    public IReadOnlyList<MetricPair> Metrics => Entry.Metrics;
    public IReadOnlyList<string> Rules => Entry.Rules;
    public IReadOnlyList<BonusSkillDisplayViewModel> Skills { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isPinned;

    public string PinLabel => IsPinned ? "取消钉住" : "钉住口诀";

    public BonusRoundItemViewModel(BonusRoundEntry entry, IReadOnlyList<BonusSkillDisplayViewModel> skills)
    {
        Entry = entry;
        Skills = skills;
    }

    partial void OnIsPinnedChanged(bool value) => OnPropertyChanged(nameof(PinLabel));
}

public sealed partial class BossItemViewModel : ObservableObject
{
    public BossEntry Entry { get; }
    public string Key => Entry.Key;
    public string Name => Entry.Name;
    public string BossName => Entry.BossName;
    public string RoundBadge => $"第 {Entry.Act} 幕 · {Entry.RoundName}";
    public string UnlockNote => Entry.UnlockNote;
    public string CogsText => Entry.CogsReward > 0 ? $"胜利 +{Entry.CogsReward} 齿轮" : "按星结算齿轮";
    public IReadOnlyList<string> Mechanics => Entry.Mechanics;
    public IImage? Icon { get; }

    [ObservableProperty]
    private bool _isSelected;

    public BossItemViewModel(BossEntry entry, IImage? icon)
    {
        Entry = entry;
        Icon = icon;
    }
}

public sealed partial class RoundNodeViewModel : ObservableObject
{
    public RoundSlotEntry Entry { get; }
    public int Round => Entry.Round;
    public string Label => Entry.Label;
    public string Name => Entry.Name;
    public string Kind => Entry.Kind;
    public bool HasVipWindow => Entry.HasVipWindow;
    public bool HasShrine => Entry.HasShrine;
    public string Summary => Entry.Summary;
    public bool IsBossRound => Kind is "boss" or "finale";
    public bool IsBonusRound => Kind == "bonus";
    public string KindTag => Kind switch
    {
        "finale" => Round == 15 ? "安可" : "终场",
        "boss" => "首领",
        "bonus" => "奖励关",
        _ => HasVipWindow ? "含 VIP" : "常规战",
    };

    [ObservableProperty]
    private bool _isSelected;

    public RoundNodeViewModel(RoundSlotEntry entry)
    {
        Entry = entry;
    }
}

public sealed partial class MainOverlayViewModel : ObservableObject, IDisposable
{
    private const string InvalidShortcutNotice = "保存的快捷键无效，已使用默认键位。其他偏好保留。";

    private readonly OverlayDataPack _pack;
    private readonly IIconCatalog _icons;
    private readonly IWindowOverlayService _windowService;
    private readonly IGsiStateFeed _gsiFeed;
    private readonly IUserPreferencesStore _prefsStore;
    private readonly IMatchRecorder _journal;
    private readonly ILiveMatchCapture? _capture;
    private bool _captureEnabled;
    public bool ReplayVerificationEnabled { get; private set; }
    internal event Action<bool>? ReplayVerificationChanged;
    public bool AutoCollectPostGame { get; private set; }
    private readonly ShopShelfScanController _shopShelfController;
    private bool _applyingAutoScanPref;
    [ObservableProperty] private bool _autoScanShopShelf = true;
    [ObservableProperty] private string _shopShelfAutoStatusText = "已启用自动读架 · 等待打开游戏内迷乱奇境商店";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ScanShopShelfTooltip))]
    private string _shopShelfScanHotkeyHint = OverlayShortcuts.DefaultShopShelfScan.ToString();
    public string ScanShopShelfTooltip =>
        $"立即扫描游戏商店货架（快捷键：{ShopShelfScanHotkeyHint}）；若主窗口正遮挡商店将自动瞬时避让并重采。";

    partial void OnAutoScanShopShelfChanged(bool value)
    {
        if (_applyingAutoScanPref) return;
        _shopShelfController?.SetAutoEnabled(value);
        PersistPrefs();
    }
    public bool IsSteamCacheCollectorActive => _captureEnabled || AutoCollectPostGame;
    internal event Action<bool>? PostGameSettingChanged;
    [ObservableProperty] private string _postGameStatus = "";

    [RelayCommand]
    private void TogglePostGame()
    {
        bool enabled = !AutoCollectPostGame;
        try
        {
            if (!_canSavePrefs) throw new IOException("本次未能读取偏好。");
            _prefsStore.Save(CurrentPrefs() with { AutoCollectPostGame = enabled });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Reports.SetFeedback("未能保存赛后采集开关：" + e.Message, true);
            OnPropertyChanged(nameof(AutoCollectPostGame));
            return;
        }
        AutoCollectPostGame = enabled;
        UpdateCaptureIndicator();
        OnPropertyChanged(nameof(AutoCollectPostGame));
        PostGameSettingChanged?.Invoke(IsSteamCacheCollectorActive);
    }
    private static readonly HttpClient ReportHttp = new() { Timeout = TimeSpan.FromSeconds(20) };
    private GameLiveSnapshot _lastBuildSnapshot = GameLiveSnapshot.Disconnected;
    private ulong? _lastLiveMatch;
    private ulong? _lastShelfMatchId;
    private ulong? _lastFinishedBuildMatch;
    private (string? id,int? revision) _referenceIdentity;
    private string _journalNotice = "";
    public ActivityCatalog Catalog { get; }
    private readonly WebsitePublicationService _website;
    internal WebsitePublishViewModel WebsiteDraft(BuildPlan? plan=null,MatchReport? report=null,int? slot=null)=>
        new(_website,Catalog,_pack,plan,report,slot);
    public BuildWorkspaceViewModel Builds { get; }
    public ReportsViewModel Reports { get; }
    public CodexBrowserViewModel Codex { get; }
    public SouvenirsViewModel Souvenirs { get; }
    public AugmentsViewModel Augments { get; }
    public EncountersViewModel Encounters { get; }
    public bool GuideAutoSync { get; private set; } = true;
    private readonly AutomaticRequests _guideRequests = new();
    internal CancellationToken AutomaticGuideToken => _guideRequests.Token;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowGuideUpdateBanner))] private bool _hasPendingGuideUpdate;
    [ObservableProperty] private string _pendingGuideUpdateNotice = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowGuideUpdateBanner))] private bool _guideUpdateDismissed;
    public bool ShowGuideUpdateBanner => HasPendingGuideUpdate && !GuideUpdateDismissed;
    public event Action? RestartForGuideUpdateRequested;

    public void NotifyPendingGuideUpdate(string buildId, string revision)
    {
        string shortRev = revision.Length >= 8 ? revision[..8] : revision;
        PendingGuideUpdateNotice = $"发现新图鉴资料（Build {buildId} · {shortRev}），重启后生效";
        HasPendingGuideUpdate = true;
        GuideUpdateDismissed = false;
        Options.HasPendingGuideRestart = true;
    }

    public void ToggleGuideAutoSync()
    {
        GuideAutoSync = !GuideAutoSync;
        _guideRequests.SetEnabled(GuideAutoSync);
        Options.GuideAutoSync = GuideAutoSync;
        PersistPrefs();
    }

    [RelayCommand] private void DismissGuideUpdateBanner() => GuideUpdateDismissed = true;
    [RelayCommand] private void RestartForGuideUpdate() => RestartForGuideUpdateRequested?.Invoke();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanChangeAutoLookup))] private bool _autoLookupReports;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(WideModeButtonLabel), nameof(WideModeTooltip), nameof(IsWideLayout), nameof(ShowNarrowTabs), nameof(ShowWideRail), nameof(HudButtonLabel), nameof(ShowMaximizeButton))]
    private bool _isWideMode;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsExpanded), nameof(MaximizeTooltip))]
    private bool _isWideMaximized;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsExpanded), nameof(MaximizeTooltip))]
    private bool _isFullScreen;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TopmostTooltip))]
    private bool _isTopmost = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HudVisibilityTooltip))]
    private bool _hudHidden;
    public bool IsExpanded => IsWideMaximized || IsFullScreen;
    public bool IsGsiLaunchAvailable => IsGsiConnected || _launchOptionDetected == true;
    private bool CanStartCapture => _capture is not null && (IsGsiConnected || (_launchOptionDetected == true && _gsiConfigState == GsiConfigState.Installed));
    public bool CanChangeAutoLookup => IsGsiLaunchAvailable || AutoLookupReports ||
        _journal.Runs.Any(ReportsViewModel.IsEligibleForAutoPoll);
    [ObservableProperty, NotifyPropertyChangedFor(nameof(WindowModeLabel),nameof(WindowModeTip))]
    private bool _normalWindow;
    public string WindowModeLabel => NormalWindow ? "常显" : "随游戏";
    public string WindowModeTip => NormalWindow ? "切换应用时保持显示。点击改为随游戏。" : "游戏未开时按常显模式使用；游戏运行时，切到其他应用会自动隐藏。点击改为常显。";
    [RelayCommand] private void ToggleWindowMode() => NormalWindow = !NormalWindow;
    partial void OnNormalWindowChanged(bool value)
    {
        _windowService.SetAnchorSide(!value && IsGsiLaunchAvailable ? AnchorSide : OverlayAnchorSide.Manual);
        PersistPrefs();
    }
    public string GsiUnavailableReason => _launchOptionDetected == false
        ? "未检测到 Dota 2 启动项 -gamestateintegration，当前不可用。添加该启动项并重启游戏后自动启用。"
        : "未能确认 Dota 2 启动项 -gamestateintegration，当前不可用。请确认启动项并重启游戏或重新检测。";
    public string AutoLookupTooltip => CanChangeAutoLookup
        ? "赛后或记录中断时查询，并定时补全已有基础战报。只发送比赛号；关闭后仍可手动刷新。"
        : GsiUnavailableReason;
    private double _currentWindowWidth = 424;
    public bool ShowTitleName => _currentWindowWidth >= 415 * Appearance.ScalePercent / 100d;
    public bool IsWideLayout => IsWideMode && _currentWindowWidth >= 820 * Math.Max(1.0, Appearance.ScalePercent / 100d);
    public bool ShowNarrowTabs => !IsWideLayout;
    public bool ShowWideRail => IsWideLayout;
    public bool ShowMaximizeButton => IsWideMode;
    public string WideModeButtonLabel => IsWideMode ? "紧凑" : "宽屏";
    public string WideModeTooltip => IsWideMode
        ? $"切换到紧凑模式（{Shortcuts.EffectiveWideMode}）"
        : $"切换到宽屏模式，分栏查看图鉴和战报（{Shortcuts.EffectiveWideMode}）";
    public string MaximizeTooltip => IsFullScreen ? "退出全屏" : IsWideMaximized ? "还原窗口" : "最大化窗口，保留任务栏";
    public string TopmostTooltip => $"{(IsTopmost ? "取消置顶" : "置顶")}工具箱和挂件（{Shortcuts.EffectiveTopmost}）";
    public string HudVisibilityTooltip => $"{(HudHidden ? "显示" : "隐藏")}全部挂件（{Shortcuts.EffectiveHudVisibility}）";
    public event Action? DisplayModeChanged;
    public event Action? WideMaximizeChanged;
    public string JournalShortcutText => _journal.Runs.FirstOrDefault(r => r.Phase != RunPhase.Reference) switch
    {
        { Phase: RunPhase.Recording } => "记录中",
        { Phase: RunPhase.Ended, Report.Coverage: not ReportCoverage.Detailed } or
            { Phase: RunPhase.Ended, Report: null } => "战报待补",
        _ => "战报"
    };
    public string JournalStatusBadge => _journal.Runs.FirstOrDefault(r => r.Phase != RunPhase.Reference) switch
    {
        { Phase: RunPhase.Recording } => "记录中",
        { Phase: RunPhase.Ended, Report.Coverage: not ReportCoverage.Detailed } or
            { Phase: RunPhase.Ended, Report: null } => "待补全",
        _ => ""
    };
    public bool HasJournalStatusBadge => JournalStatusBadge.Length > 0;
    private readonly Dictionary<string, EquipmentEntry> _equipByKey;
    private readonly Dictionary<string, HeroOptionViewModel> _heroByName;
    private readonly Dictionary<string, HeroOptionViewModel> _heroByInternalName;
    private readonly HashSet<string> _craftedAntiques = new(StringComparer.Ordinal);
    private Dictionary<string, int> _ownedComponents = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, PinnedEquipmentStatus> _pinnedStatuses = new Dictionary<string, PinnedEquipmentStatus>(StringComparer.Ordinal);
    private IEnumerable<string> PinnedEquipmentKeys => HudGroups.SelectMany(g => g.EquipmentKeys);
    private OverlayTabSection _lastInGameSection = OverlayTabSection.Shop;
    private OverlayTabSection _lastEncyclopediaSection = OverlayTabSection.Codex;
    private OverlayTabSection _lastEncounterSection = OverlayTabSection.Route;

    private List<EquipmentCardViewModel> _heroEquipmentCatalog = [];
    private readonly Dictionary<string, EquipmentCardViewModel> _otherPinnedCards = new(StringComparer.Ordinal);
    private string? PinnedBonusKey => HudGroups.FirstOrDefault(g => g.BonusKey is not null)?.BonusKey;
    private string? _lastHeroName;
    private string? _pendingHeroSection;
    private bool _disposed;
    private bool _canSavePrefs = true;
    private bool _applyingSnapshot;
    private bool _applyingOptions;
    private OverlayTabSection _returnSection = OverlayTabSection.Shop;
    public PixelPoint? SavedHudPosition => PinnedHud.Position;
    [ObservableProperty] private string _platformNotice = "";
    [ObservableProperty] private string _shortcutNotice = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowCopyGsiArgButton))] private string _operationNotice = "";
    private GsiConfigState? _gsiConfigState;
    private bool? _launchOptionDetected;
    private string _gsiDiagnosticNotice = "";
    private bool _lastGsiHadHero;
    private bool _lastGsiHadGold;
    private bool _lastGsiHadInventory;
    public bool ShowCopyGsiArgButton => OperationNotice.Contains(GsiConfigInstaller.LaunchOption, StringComparison.Ordinal);

    public ObservableCollection<PinnedHudViewModel> HudGroups { get; } = [];
    public PinnedHudViewModel PinnedHud => HudGroups[0];
    public bool HasPinnedContent => HudGroups.Any(g => g.HasAnyContent);
    internal event Action? HudContentChanged;
    public OverlayOptionsViewModel Options { get; }
    public OverlayShortcuts Shortcuts { get; private set; } = OverlayShortcuts.Default;
    public OverlayStyleSettings Appearance { get; private set; } = OverlayStyleSettings.Default;
    public OverlayWindowSizes WindowSizes { get; private set; } = OverlayWindowSizes.Default;
    public event Action? WindowDefaultsApplied;
    public string DrawerShortcutHint => $"{Shortcuts.Drawer} 抽屉";
    public string HudShortcutHint => $"{Shortcuts.Hud} 挂件锁";
    public string WideShortcutHint => $"{Shortcuts.EffectiveWideMode} 紧凑/宽屏";
    public string DrawerTooltip => $"收起到系统托盘（{Shortcuts.Drawer}{(IsOptionsTab ? "" : " 或 Esc")}）。要常显托盘图标，可将它从折叠区拖到时钟旁。";
    public string HudButtonLabel => IsWideMode
        ? (IsClickThroughLocked ? "挂件穿透" : "挂件可拖")
        : "挂件锁";
    public string HudTooltip => IsClickThroughLocked
        ? $"挂件当前为鼠标穿透，点击解锁并拖动位置（{Shortcuts.Hud}）"
        : $"挂件当前可拖动调整，点击恢复鼠标穿透（{Shortcuts.Hud}）";
    public bool ShowSearchShortcut => Shortcuts.EnableSlashSearch && !IsInputPage && !IsHeroPickerOpen;
    public string SearchShortcutHint => $"{Shortcuts.EffectiveSearch} 搜索";

    public ObservableCollection<HeroOptionViewModel> FilteredHeroes { get; } = [];
    public ObservableCollection<ComponentQuickChipViewModel> QuickComponents { get; } = [];
    public ObservableCollection<EquipmentCardViewModel> FilteredEquipment { get; } = [];
    public ObservableCollection<PinnedAlertBannerItem> PinnedShopAlerts { get; } = [];
    public ObservableCollection<OwnedUpgradeChipViewModel> OwnedUpgradeChips { get; } = [];
    public ObservableCollection<ShopShelfCandidateViewModel> ShopShelfQuickCandidates { get; } = [];
    public ObservableCollection<BonusRoundItemViewModel> BonusRounds { get; } = [];
    public ObservableCollection<BossItemViewModel> Bosses { get; } = [];
    public ObservableCollection<RoundNodeViewModel> RoundTimeline { get; } = [];
    public IReadOnlyList<NpcDealViewModel> NpcDeals { get; }
    [ObservableProperty] private string _dealFilter = "npc";
    public IEnumerable<NpcDealViewModel> VisibleDeals => NpcDeals.Where(n => n.Category == DealFilter);
    public bool ShowNpcDeals => DealFilter == "npc";
    public bool ShowVipDeals => DealFilter == "vip";
    public bool ShowEventDeals => DealFilter == "event";
    [RelayCommand] private void FilterDeals(string? category) => DealFilter = category is "event" or "vip" ? category : "npc";
    partial void OnDealFilterChanged(string value)
    {
        OnPropertyChanged(nameof(VisibleDeals)); OnPropertyChanged(nameof(ShowNpcDeals));
        OnPropertyChanged(nameof(ShowVipDeals)); OnPropertyChanged(nameof(ShowEventDeals));
    }

    [ObservableProperty]
    private OverlayTabSection _activeSection = OverlayTabSection.Shop;

    [ObservableProperty]
    private EquipmentPoolFilter _activePoolFilter = EquipmentPoolFilter.AllCraftable;

    [ObservableProperty]
    private bool _sortEquipmentByWeight;

    [ObservableProperty]
    private HeroOptionViewModel? _selectedHero;
    public bool HasHero => SelectedHero is not null;
    public string HeroCaption => SelectedHero?.Name ?? "选择英雄";
    public string HeroSummary => SelectedHero?.PoolSummary ?? $"当前浏览全部 {_pack.Equipment.Count} 件装备";
    public string AllFilterLabel => HasHero ? "全部可出" : "全部装备";

    [ObservableProperty]
    private bool _isHeroPickerOpen;

    [ObservableProperty]
    private string _heroPickerQuery = string.Empty;

    [ObservableProperty]
    private string _equipmentQuery = string.Empty;

    [ObservableProperty]
    private bool _isShopShelfOpen;

    private readonly HashSet<string> _seenUnboughtShopKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> _skippedAffordableShopKeys = new(StringComparer.Ordinal);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsShopAct1), nameof(IsShopAct2), nameof(IsShopAct3))]
    private int _shopActIndex;
    public bool IsShopAct1 => ShopActIndex == 0;
    public bool IsShopAct2 => ShopActIndex == 1;
    public bool IsShopAct3 => ShopActIndex == 2;

    [ObservableProperty]
    private int _shopPaidRerollCount;

    [ObservableProperty]
    private string _shopMechanicsSummaryText = "";

    partial void OnShopActIndexChanged(int value) => RefreshPinnedAndShelfFeedback();

    private void ResetShopMechanicsState()
    {
        _seenUnboughtShopKeys.Clear();
        _skippedAffordableShopKeys.Clear();
        ShopPaidRerollCount = 0;
    }

    [ObservableProperty]
    private string _shopShelfQuery = string.Empty;

    [ObservableProperty]
    private int _crossSouvenirMatches;

    [ObservableProperty]
    private int _crossAugmentMatches;

    [ObservableProperty]
    private string? _reverseLookupComponentKey;

    [ObservableProperty]
    private string? _reverseLookupComponentName;

    [ObservableProperty]
    private EquipmentCardViewModel? _selectedEquipment;

    [ObservableProperty]
    private BonusRoundItemViewModel? _selectedBonus;

    [ObservableProperty]
    private BossItemViewModel? _selectedBoss;

    [ObservableProperty]
    private RoundNodeViewModel? _selectedRound;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(GsiStatusText), nameof(GsiStatusHint), nameof(IsWaitingForGsiData))]
    private bool _isGsiConnected;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(GsiStatusText), nameof(GsiStatusHint), nameof(IsWaitingForGsiData))]
    private bool _isGsiSynchronized;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ComponentOwnershipHint)),
        NotifyCanExecuteChangedFor(nameof(ToggleComponentOwnedManualCommand))]
    private bool _hasLiveInventory;

    [ObservableProperty]
    private int? _currentGold;

    [ObservableProperty]
    private OverlayAnchorSide _anchorSide = OverlayAnchorSide.Manual;

    [ObservableProperty]
    private bool _isClickThroughLocked = true;

    public event EventHandler? HideDrawerRequested;
    public event EventHandler<bool>? ClickThroughChanged;

    public bool IsShopTab => ActiveSection == OverlayTabSection.Shop;
    public bool IsSouvenirsTab => ActiveSection == OverlayTabSection.Souvenirs;
    public bool IsAugmentsTab => ActiveSection == OverlayTabSection.Augments;
    public bool IsRouteTab => ActiveSection == OverlayTabSection.Route;
    public bool IsBonusTab => ActiveSection == OverlayTabSection.Bonus;
    public bool IsStagesTab => ActiveSection == OverlayTabSection.Stages;
    public bool IsBossesTab => ActiveSection == OverlayTabSection.Bosses;
    public bool IsIntermissionTab => ActiveSection == OverlayTabSection.Intermission;
    public bool IsEncounterGroup => IsRouteTab || IsStagesTab || IsBossesTab || IsBonusTab || IsIntermissionTab;
    public bool IsHeroTab => ActiveSection == OverlayTabSection.Hero;
    public bool IsEnhancementTab => IsHeroTab || IsSouvenirsTab || IsAugmentsTab;
    public bool ShowCodexContent => IsHeroTab || IsCodexTab;
    public bool IsInGameGroup => IsShopTab || IsEnhancementTab;
    public bool IsEncyclopediaGroup => IsCodexTab || IsEncounterGroup;
    public bool IsOptionsTab => ActiveSection == OverlayTabSection.Options;
    public bool IsBuildTab => ActiveSection == OverlayTabSection.Build;
    public bool IsReportsTab => ActiveSection == OverlayTabSection.Reports;
    public bool IsCodexTab => ActiveSection == OverlayTabSection.Codex;
    public bool IsHeroesCodexNav => IsCodexTab && Codex.IsHeroesTab;
    public bool IsBlessingsCodexNav => IsCodexTab && Codex.IsBlessingsTab;
    public bool IsAchievementsCodexNav => IsCodexTab && Codex.IsAchievementsTab;
    public bool IsMechanicsCodexNav => IsCodexTab && Codex.IsMechanicsTab;
    public bool IsUpdatesCodexNav => IsCodexTab && Codex.IsUpdatesTab;
    public bool IsWorkspaceTab => IsBuildTab || IsReportsTab;
    public bool ShowSecondaryNarrowBar => ShowNarrowTabs && (IsInGameGroup || IsEncyclopediaGroup);
    public bool ShowWideInGameTopBar => ShowWideRail && IsShopTab;
    public bool IsInputPage => IsOptionsTab || IsWorkspaceTab || IsCodexTab;
    public bool ShowShopDetailPanel => HasSelectedEquipment || IsWideLayout;
    public bool ShowShopDetailPlaceholder => !HasSelectedEquipment && IsWideLayout;

    public bool IsFilterAll => ActivePoolFilter == EquipmentPoolFilter.AllCraftable;
    public bool IsFilterShop => ActivePoolFilter == EquipmentPoolFilter.ShopPool;
    public bool IsFilterDirectAntique => ActivePoolFilter == EquipmentPoolFilter.DirectAntique;
    public bool IsFilterCrossAntique => ActivePoolFilter == EquipmentPoolFilter.CrossPoolAntique;
    public bool IsFilterLto => ActivePoolFilter == EquipmentPoolFilter.LtoOnly;
    public bool IsFilterComponents => ActivePoolFilter == EquipmentPoolFilter.ComponentsOnly;
    public bool IsFilterUncraftedAntique => ActivePoolFilter == EquipmentPoolFilter.UncraftedAntique;
    public bool IsFilterOwnedProgress => ActivePoolFilter == EquipmentPoolFilter.OwnedProgress;
    public bool ShowUncraftedAntiquePill => IsFilterUncraftedAntique || !HasHero;
    public bool ShowOwnedProgressPill => IsFilterOwnedProgress || OwnedUpgradeChips.Count > 0;
    public string ShopFilterLabel => HasHero ? "商店池" : "普通装备";
    public string AntiqueFilterLabel => HasHero ? "直出古董" : "古董";

    public int ActiveShopShelfCount => Builds.FreshOffers.Count(o => _equipByKey.ContainsKey(o.Key));
    public bool HasActiveShopShelf => ActiveShopShelfCount > 0;
    public string ShopShelfPillLabel => !Builds.CanRecordShopRefresh ? "货架待确认" : HasActiveShopShelf ? $"本轮货架 ({ActiveShopShelfCount})" : "本轮货架";
    public bool HasPinnedShopAlerts => PinnedShopAlerts.Count > 0;
    public bool HasOwnedUpgrades => OwnedUpgradeChips.Count > 0;
    public string OwnedUpgradeSummary => HasOwnedUpgrades
        ? $"身上材料可推进 {OwnedUpgradeChips.Count} 件合成" + (OwnedUpgradeChips.Count(c => c.IsReadyOrAffordable) is int ready and > 0 ? $"（{ready} 件够钱/齐备）" : "")
        : "";
    public bool HasCrossSouvenirMatches => HasEquipmentQuery && CrossSouvenirMatches > 0;
    public bool HasCrossAugmentMatches => HasEquipmentQuery && CrossAugmentMatches > 0;
    public bool HasAnyShopCrossMatches => HasCrossSouvenirMatches || HasCrossAugmentMatches;
    public string CrossSouvenirLabel => $"纪念品命中 {CrossSouvenirMatches} 项 ›";
    public string CrossAugmentLabel => $"强化命中 {CrossAugmentMatches} 项 ›";
    public bool IsShopTabPlain => IsShopTab && !IsShopShelfOpen;

    public bool HasReverseLookup => !string.IsNullOrWhiteSpace(ReverseLookupComponentKey);
    public bool HasEquipmentQuery => !string.IsNullOrWhiteSpace(EquipmentQuery);
    public bool HasSelectedEquipment => SelectedEquipment is not null;
    public bool IsFilteredEquipmentEmpty => FilteredEquipment.Count == 0;

    public bool IsWaitingForGsiData => IsGsiConnected && !IsGsiSynchronized;
    public string GsiStatusText => IsGsiSynchronized ? "数据已同步" : IsGsiConnected ? "已收到推送" : "手动模式";
    public string GsiStatusHint => BuildGsiStatusHint();
    private string BuildGsiStatusHint()
    {
        if (IsGsiSynchronized) return "英雄、金币和背包均已同步。";
        if (IsGsiConnected)
        {
            List<string> missing = [];
            if (!_lastGsiHadHero) missing.Add("英雄");
            if (!_lastGsiHadGold) missing.Add("金币");
            if (!_lastGsiHadInventory) missing.Add("背包");
            return missing.Count > 0
                ? $"已收到游戏推送，等待同步：{string.Join("、", missing)}（进入对局选人后自动更新）。"
                : "已收到游戏推送，英雄、金币或背包数据尚不完整。";
        }
        if (_gsiDiagnosticNotice.Length > 0) return _gsiDiagnosticNotice;
        return _gsiConfigState switch
        {
            GsiConfigState.TokenMismatch => "检测到 Dota 2 联动配置令牌不一致，请点击重新安装联动配置并重启 Dota 2。",
            GsiConfigState.NeedsUpgrade => "当前 Dota 2 联动配置为旧版本，点击「安装 Dota 2 联动配置」升级并重启 Dota 2 可防止掉回手动模式。",
            GsiConfigState.Installed => "联动配置已安装；请确认 Steam 启动选项已添加 -gamestateintegration，进入对局后将自动同步。",
            _ => "点击可安装 Dota 2 联动配置、复制启动参数或退出工具箱。",
        };
    }

    public void RefreshGsiConfigState(GsiConfigState state)
    {
        _gsiConfigState = state;
        OnPropertyChanged(nameof(GsiStatusHint));
    }

    public void RefreshGsiReadiness(GsiConfigState state, bool? launchOptionDetected)
    {
        _gsiConfigState = state;
        _launchOptionDetected = launchOptionDetected;
        NotifyGsiAvailabilityChanged();
    }

    private void NotifyGsiAvailabilityChanged()
    {
        bool available = IsGsiLaunchAvailable;
        string reason = GsiUnavailableReason;
        OnPropertyChanged(nameof(IsGsiLaunchAvailable));
        OnPropertyChanged(nameof(CanChangeAutoLookup));
        OnPropertyChanged(nameof(GsiUnavailableReason));
        OnPropertyChanged(nameof(AutoLookupTooltip));
        OnPropertyChanged(nameof(GsiStatusHint));
        _windowService.SetAnchorSide(available && !NormalWindow ? AnchorSide : OverlayAnchorSide.Manual);
        string captureReason = !available ? reason : _capture is null ? "本机采集接收器不可用，请检查联动配置和端口。" : "请在选项中安装联动配置，并重启 Dota 2。";
        Options.UpdateGsiLaunchAvailability(available, reason, CanStartCapture, captureReason);
        Reports.UpdateGsiLaunchAvailability(CanStartCapture, captureReason);
    }

    partial void OnIsGsiConnectedChanged(bool value) => NotifyGsiAvailabilityChanged();

    public void SetAutoCaptureEnabled(bool enabled)
    {
        if (_captureEnabled == enabled) return;
        string? error = !_canSavePrefs ? "本次无法读取偏好，未保存采集开关。"
            : enabled && !CanStartCapture ? Reports.AutoCaptureTooltip : null;
        if (error is null)
        {
            try { _prefsStore.Save(CurrentPrefs() with { AutoCaptureGameCache = enabled }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { error = "未能保存采集开关，请检查目录权限或剩余空间。"; Trace.TraceWarning($"保存采集偏好失败：{e.Message}"); }
        }
        if (error is not null)
        {
            Reports.SyncAutoCaptureState(_captureEnabled, Options.CaptureStatus);
            Reports.SetFeedback(error, true);
            return;
        }
        ApplySavedCapture(enabled);
    }

    [RelayCommand]
    private void ToggleReplayCapture()
    {
        bool enabled = !ReplayVerificationEnabled;
        if (!_canSavePrefs) { Reports.SetFeedback("本次无法读取偏好，未更改录像采集。", true); OnPropertyChanged(nameof(ReplayVerificationEnabled)); return; }
        try { _prefsStore.Save(CurrentPrefs() with { VerifyReplaySettlement = enabled }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Reports.SetFeedback("录像采集设置未保存，请检查偏好目录的写入权限。", true); OnPropertyChanged(nameof(ReplayVerificationEnabled)); return; }
        Options.SyncSavedReplay(enabled);
        ApplyReplayMode(enabled);
    }

    private void ApplyReplayMode(bool enabled)
    {
        ReplayVerificationEnabled = enabled;
        UpdateCaptureIndicator();
        ReplayVerificationChanged?.Invoke(enabled);
        OnPropertyChanged(nameof(ReplayVerificationEnabled));
    }

    private void RefreshCaptureStatus()
    {
        var status = _capture?.Status ?? (_captureEnabled ? "当前没有可用的采集接收器。" : "已关闭");
        Options.CaptureStatus = status;
        Reports.SyncAutoCaptureState(_captureEnabled, status);
    }

    private void ApplySavedCapture(bool enabled)
    {
        _captureEnabled = enabled;
        _capture?.Enable(enabled);
        RefreshCaptureStatus();
        Options.SyncAutoCaptureState(enabled, Options.CaptureStatus);
        Reports.CaptureChanged();
        PostGameSettingChanged?.Invoke(IsSteamCacheCollectorActive);
    }

    public void UpdateGsiDiagnostic(string notice)
    {
        void Apply()
        {
            if (_disposed) return;
            string prev = _gsiDiagnosticNotice;
            _gsiDiagnosticNotice = notice ?? "";
            if (_gsiDiagnosticNotice.Length > 0)
                OperationNotice = _gsiDiagnosticNotice;
            else if (prev.Length > 0 && OperationNotice == prev)
                OperationNotice = "";
            OnPropertyChanged(nameof(GsiStatusHint));
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    public void NotifyGsiLaunchOptionCopied()
    {
        OperationNotice = $"已复制 {GsiConfigInstaller.LaunchOption}，请粘贴到 Steam → Dota 2 属性 → 启动选项并重启游戏。";
    }
    private bool CanMarkComponentsManually => !HasLiveInventory;
    public string ComponentOwnershipHint => HasLiveInventory ? "已有配件随游戏背包更新。"
        : "点击可勾选或取消已有配件，重新计算差价。";
    public bool HasCurrentGold => CurrentGold.HasValue;
    public string CurrentGoldText => CurrentGold.HasValue ? $"{CurrentGold.Value:N0} 金" : string.Empty;
    public string ReverseLookupBannerText => HasReverseLookup
        ? $"散件反查：{ReverseLookupComponentName}（命中 {FilteredEquipment.Count} 件可合成目标）"
        : string.Empty;
    public string ResultSummaryText => $"{SelectedHero?.Name ?? "全部装备"} · {FilteredEquipment.Count} / {_heroEquipmentCatalog.Count} 件"
        + (HasHero && SortEquipmentByWeight ? " · 按权重" : "");
    public string DataScopeBadge => _pack.PackKind == "seed"
        ? $"种子数据（{_pack.Heroes.Count} 英雄 / {_pack.Equipment.Count} 装备）"
        : $"全量图鉴 Build {_pack.SourceBuildId}";

    public MainOverlayViewModel(
        IOverlayDataProvider dataProvider,
        IIconCatalog iconCatalog,
        IWindowOverlayService windowService,
        IGsiStateFeed gsiFeed,
        IUserPreferencesStore prefsStore,
        string? workspaceDirectory = null,
        IMatchRecorder? journal = null, ILiveMatchCapture? liveCapture = null, ActivityCatalog? activityCatalog = null,Uri? websiteEndpoint=null,
        TimeProvider? shelfClock = null,
        IScreenFrameSource? screenFrameSource = null,
        TimeProvider? shopShelfClock = null)
    {
        _icons = iconCatalog;
        _windowService = windowService;
        _gsiFeed = gsiFeed;
        _prefsStore = prefsStore;
        _pack = dataProvider.LoadPack();
        Catalog = activityCatalog ?? new(_pack);
        _website=new(workspaceDirectory,websiteEndpoint);
        _capture = liveCapture;
        _journal = journal ?? new MatchJournal(new MatchSettlementSource(ReportHttp), workspaceDirectory, catalog: Catalog);
        Builds = new(_pack, Catalog, workspaceDirectory, iconCatalog, shelfClock);
        Reports = new(_journal, Catalog, iconCatalog, (player, heroKey) =>
        {
            Builds.CreateFromReport(player, heroKey,Reports?.Current?.Run.Report);
            ActiveSection = OverlayTabSection.Build;
        }, inspectEquipment: equipKey => JumpToEquipmentByKey(equipKey));
        Builds.ReviewReport = async origin =>
        {
            ActiveSection=OverlayTabSection.Reports;
            byte[] source=origin.PublicationId is { } id
                ? System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new PublicationFile(WebsitePublicationCodec.FileFormat,id,
                    new(WebsitePublicationCodec.Format,"来源战报","","","unknown",null,origin.Settlement)),OverlayJsonContext.Default.PublicationFile)
                : System.Text.Encoding.UTF8.GetBytes(origin.Settlement.GetRawText());
            using var input=new MemoryStream(source);
            await Reports.ImportFileAsync(input,"随附战报.json");
            if((origin.PublicationId is not null ? Reports.Current?.Run.Report?.PublicationId==origin.PublicationId : Reports.Current?.Run.MatchId==origin.Settlement.Id("match_id")) &&
                Reports.Current?.Players.FirstOrDefault(p=>p.Player.Slot==origin.PlayerSlot) is { } selected)
                Reports.PickPlayerCommand.Execute(selected);
        };
        _equipByKey = _pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        _heroByName = new Dictionary<string, HeroOptionViewModel>(StringComparer.Ordinal);
        _heroByInternalName = new Dictionary<string, HeroOptionViewModel>(StringComparer.OrdinalIgnoreCase);

        foreach (HeroPoolProfile hero in _pack.Heroes)
        {
            HeroOptionViewModel vm = new(hero, _icons.GetIcon(hero.IconKey));
            _heroByName[hero.Name] = vm;
            _heroByInternalName[hero.InternalName] = vm;
        }

        foreach (BonusRoundEntry br in _pack.BonusRounds)
        {
            List<BonusSkillDisplayViewModel> skills = br.Skills
                .Select(s => new BonusSkillDisplayViewModel(s, _icons.GetIcon(s.IconKey)))
                .ToList();
            BonusRounds.Add(new BonusRoundItemViewModel(br, skills));
        }

        foreach (BossEntry boss in _pack.Bosses)
        {
            Bosses.Add(new BossItemViewModel(boss, _icons.GetIcon(boss.IconKey)));
        }

        foreach (RoundSlotEntry round in _pack.RoundTimeline)
        {
            RoundTimeline.Add(new RoundNodeViewModel(round));
        }

        NpcDeals = DealCards(_pack.NpcDeals).Select(n => new NpcDealViewModel(n, _icons.GetIcon(n.IconKey))).ToList();
        UserOverlayPrefs prefs;
        try { prefs = _prefsStore.Load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            prefs = UserOverlayPrefs.Default;
            _canSavePrefs = false;
            Trace.TraceWarning($"读取偏好失败：{e.Message}");
            OperationNotice = "无法读取偏好；本次使用默认设置，不覆盖原文件。";
        }
        _applyingAutoScanPref = true;
        try { AutoScanShopShelf = prefs.AutoScanShopShelf; }
        finally { _applyingAutoScanPref = false; }
        ShopShelfAutoStatusText = AutoScanShopShelf
            ? "已启用自动读架 · 等待打开游戏内迷乱奇境商店"
            : "自动读架已关闭 · 可用快捷键手动扫描";
        var shopMatcher = new ShopShelfIconMatcher(_pack, _icons);
        var shopScanner = new ShopShelfVisionScanner(shopMatcher);
        _shopShelfController = new ShopShelfScanController(
            screenFrameSource ?? new NoOpScreenFrameSource(),
            shopScanner,
            OnShopShelfTransition,
            shopShelfClock ?? shelfClock,
            AutoScanShopShelf);
        Builds.ManualScanHandler = () => _shopShelfController.ScanNowAsync();
        Souvenirs = new(_pack, iconCatalog, heroName => SelectHero(heroName));
        Augments = new(_pack, Catalog, iconCatalog,
            jumpToSouvenir: souvenirIdOrName =>
            {
                ActiveSection = OverlayTabSection.Souvenirs;
                if (!string.IsNullOrWhiteSpace(souvenirIdOrName))
                    Souvenirs.SelectByIdOrName(souvenirIdOrName);
            },
            jumpSearchToShop: JumpSearchToShopCore,
            jumpSearchToSouvenirs: JumpSearchToSouvenirsCore);
        Souvenirs.ConfigureCrossSearch(
            CountEquipmentMatches,
            Augments.CountMatches,
            JumpSearchToShopCore,
            JumpSearchToAugmentsCore);
        Augments.ConfigureCrossSearch(CountEquipmentMatches, Souvenirs.CountMatches);
        Encounters = new(_pack, iconCatalog, bonusKey => TogglePinBonusByKey(bonusKey),
            openCodexHeroes: () => SwitchSection("Codex:Heroes"));
        Codex = new(_pack, Catalog, iconCatalog,
            equipKey => JumpToEquipmentByKey(equipKey),
            heroName => { SelectHero(heroName); ActiveSection = OverlayTabSection.Shop; },
            jumpToSouvenir: souvenirIdOrName =>
            {
                if (!string.IsNullOrWhiteSpace(souvenirIdOrName) && souvenirIdOrName.StartsWith("HERO:", StringComparison.Ordinal))
                {
                    SelectHero(souvenirIdOrName["HERO:".Length..]);
                    ActiveSection = OverlayTabSection.Souvenirs;
                    return;
                }
                ActiveSection = OverlayTabSection.Souvenirs;
                if (!string.IsNullOrWhiteSpace(souvenirIdOrName))
                    Souvenirs.SelectByIdOrName(souvenirIdOrName);
            },
            openUncraftedAntiques: ShowUncraftedAntiquesInShop,
            progressChanged: () =>
            {
                if (Codex is not null) Augments.SyncSavedBlessingDepths(Codex.ExportTrackDepths());
                PersistPrefs();
            },
            savedAchievements: prefs.CompletedAchievementKeys,
            savedBlessingDepths: prefs.BlessingTrackDepths,
            jumpToAugments: heroName =>
            {
                if (!string.IsNullOrWhiteSpace(heroName)) SelectHero(heroName);
                ActiveSection = OverlayTabSection.Augments;
            },
            openEncounters: () => ActiveSection = _lastEncounterSection);
        Augments.SyncSavedBlessingDepths(Codex.ExportTrackDepths());
        Codex.PropertyChanged += OnCodexPropertyChanged;
        Builds.ReadBlessings = Codex.ExportTrackDepths;
        Builds.SelectInitialHero = name => { if (SelectedHero is null) SelectHero(name); };
        Encounters.PropertyChanged += OnEncountersPropertyChanged;
        GuideAutoSync = prefs.GuideAutoSync;
        _guideRequests.SetEnabled(GuideAutoSync);
        _isTopmost = prefs.IsTopmost;
        _normalWindow = prefs.NormalWindow;
        _autoLookupReports = prefs.AutoLookupReports;
        _isWideMode = prefs.IsWideMode;
        _windowService.SetWideMode(_isWideMode);
        Reports.IsWideLayout = IsWideLayout;
        Builds.IsWideLayout = IsWideLayout;
        Souvenirs.IsWideLayout = IsWideLayout;
        Codex.IsWideLayout = IsWideLayout;
        Encounters.IsWideLayout = IsWideLayout;
        if (_journal.StartupNotice.Length > 0)
        {
            _journalNotice = _journal.StartupNotice;
            OperationNotice = (OperationNotice + " " + _journalNotice).Trim();
        }
        _anchorSide = prefs.AnchorSide == OverlayAnchorSide.TopLeft ? prefs.AnchorSide : OverlayAnchorSide.Manual;
        Shortcuts = (prefs.Shortcuts ?? OverlayShortcuts.Default).CompleteLegacyBindings();
        if (Shortcuts.ValidationError is not null)
        {
            Shortcuts = OverlayShortcuts.Default;
            OperationNotice = InvalidShortcutNotice;
        }
        var startupError = _windowService.TrySetShortcuts(Shortcuts);
        if (startupError is not null) ShortcutNotice = startupError;
        _windowService.SetSlashSearchEnabled(Shortcuts.EnableSlashSearch);
        ShopShelfScanHotkeyHint = Shortcuts.EffectiveShopShelfScan.ToString();
        Appearance = (prefs.Style ?? OverlayStyleSettings.Default).Normalize();
        WindowSizes = prefs.WindowSizes is { Error: null } sizes ? sizes : OverlayWindowSizes.Default;
        if (prefs.WindowSizes?.Error is not null)
            OperationNotice = (OperationNotice + " 已忽略无效的窗口尺寸，请在选项中重新设置。").Trim();
        Options = new(ApplyOptions) { GuideAutoSync = GuideAutoSync };
        _captureEnabled = prefs.AutoCaptureGameCache;
        ReplayVerificationEnabled = prefs.VerifyReplaySettlement;
        AutoCollectPostGame = prefs.AutoCollectPostGame;
        UpdateCaptureIndicator();
        Reports.AutoLookupEnabled = () => AutoLookupReports;
        Reports.DirectCaptureStatus = id => !AutoLookupReports ? _capture?.MatchStatus(id) : null;
        Reports.SetAutoCaptureCallback = SetAutoCaptureEnabled;
        Reports.RetryCaptureCallback = OnRetryCaptureRequested;
        Reports.OpenCaptureFolderCallback = () => Options.OpenCaptureFolderCommand.Execute(null);
        Options.Open(Shortcuts, _anchorSide, Appearance, WindowSizes, _captureEnabled,ReplayVerificationEnabled);
        NotifyGsiAvailabilityChanged();
        Options.RetryCaptureRequested += OnRetryCaptureRequested;
        if (_capture is not null)
        {
            _capture.StatusChanged += OnCaptureStatus;
            if (_captureEnabled) _capture.Enable(true);
            Options.CaptureStatus = _capture.Status;
        }
        RefreshCaptureStatus();
        Reports.CaptureChanged();
        _isClickThroughLocked = prefs.IsClickThroughLocked;

        foreach (string crafted in prefs.CraftedAntiqueKeys)
        {
            _craftedAntiques.Add(crafted);
        }
        Codex.SyncCraftedAntiques(_craftedAntiques);

        RestoreHudGroups(prefs);
        Encounters.SyncPinnedBonusKey(PinnedBonusKey);

        // 上次玩的英雄不等于本局英雄。保留旧偏好的含义，但不据此进行选择。
        _lastHeroName = prefs.SelectedHeroName;

        RefreshFilteredHeroes();
        RebuildHeroEquipmentCatalog();
        SelectDefaultBonusAndStageItems();
        SyncPinnedHud();

        _referenceIdentity = (Builds.ActivePlan?.Id, Builds.ActivePlan?.Revision);
        Builds.ReferenceChanged += OnReferenceChanged;
        Builds.ShelfOffersChanged += OnBuildShelfOffersChanged;
        Builds.OpenWorkspaceRequested += OpenBuildWorkspace;
        _journal.Changed += OnJournalChanged;
        if (_journal.Runs.Count > 0 || _journal.StartupNotice.Length > 0) OnJournalChanged();
        _gsiFeed.SnapshotReceived += OnGsiSnapshotReceived;
        _windowService.TogglePassThroughRequested += OnTogglePassThroughRequested;
        _windowService.ToggleWideModeRequested += OnToggleWideModeRequested;
        _windowService.ToggleFullScreenRequested += OnToggleFullScreenRequested;
        _windowService.ToggleTopmostRequested += OnToggleTopmostRequested;
        _windowService.ToggleHudVisibilityRequested += OnToggleHudVisibilityRequested;
        _windowService.ScanShopShelfRequested += OnScanShopShelfRequested;
    }

    partial void OnActiveSectionChanging(OverlayTabSection oldValue, OverlayTabSection newValue)
    {
        if (newValue == OverlayTabSection.Options) _returnSection = oldValue;
    }

    public void LeaveOptions() => ActiveSection = _returnSection;

    private void OnCodexPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodexBrowserViewModel.ActiveTab))
        {
            OnPropertyChanged(nameof(IsHeroesCodexNav));
            OnPropertyChanged(nameof(IsBlessingsCodexNav));
            OnPropertyChanged(nameof(IsAchievementsCodexNav));
            OnPropertyChanged(nameof(IsMechanicsCodexNav));
            OnPropertyChanged(nameof(IsUpdatesCodexNav));
        }
    }

    private void OnEncountersPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EncountersViewModel.Mode)) return;
        OverlayTabSection mapped = Encounters.Mode switch
        {
            EncounterViewMode.Route => OverlayTabSection.Route,
            EncounterViewMode.Bosses => OverlayTabSection.Bosses,
            EncounterViewMode.Bonus => OverlayTabSection.Bonus,
            EncounterViewMode.Intermission => OverlayTabSection.Intermission,
            _ => OverlayTabSection.Stages,
        };
        _lastEncounterSection = mapped;
        if (IsEncounterGroup && ActiveSection != mapped)
            ActiveSection = mapped;
    }

    partial void OnActiveSectionChanged(OverlayTabSection value)
    {
        Options.CancelRecording();
        if (IsHeroTab) Codex.FocusHero(SelectedHero?.Name);
        else Codex.LeaveHeroFocus();
        if (IsOptionsTab) Options.Open(Shortcuts, AnchorSide, Appearance, WindowSizes, _captureEnabled,ReplayVerificationEnabled);
        if (IsReportsTab && Reports.HasRun && Reports.ShowImport && !Reports.Busy)
            Reports.BackToReportCommand.Execute(null);
        if (value == OverlayTabSection.Route) Encounters.Mode = EncounterViewMode.Route;
        else if (value == OverlayTabSection.Stages) Encounters.Mode = EncounterViewMode.Stages;
        else if (value == OverlayTabSection.Bosses) Encounters.Mode = EncounterViewMode.Bosses;
        else if (value == OverlayTabSection.Bonus) Encounters.Mode = EncounterViewMode.Bonus;
        else if (value == OverlayTabSection.Intermission) Encounters.Mode = EncounterViewMode.Intermission;
        if (IsInGameGroup) _lastInGameSection = value;
        if (IsEncyclopediaGroup) _lastEncyclopediaSection = value;
        if (IsEncounterGroup) _lastEncounterSection = value;
        if (!IsShopTab && IsShopShelfOpen) IsShopShelfOpen = false;
        if (!IsReportsTab) Reports.IsCaptureExpanded = false;
        _windowService.SetSlashSearchEnabled(ShowSearchShortcut);
        OnPropertyChanged(nameof(IsShopTab));
        OnPropertyChanged(nameof(IsShopTabPlain));
        OnPropertyChanged(nameof(IsSouvenirsTab));
        OnPropertyChanged(nameof(IsAugmentsTab));
        OnPropertyChanged(nameof(IsHeroTab));
        OnPropertyChanged(nameof(IsEnhancementTab));
        OnPropertyChanged(nameof(ShowCodexContent));
        OnPropertyChanged(nameof(IsRouteTab));
        OnPropertyChanged(nameof(IsBonusTab));
        OnPropertyChanged(nameof(IsStagesTab));
        OnPropertyChanged(nameof(IsBossesTab));
        OnPropertyChanged(nameof(IsIntermissionTab));
        OnPropertyChanged(nameof(IsEncounterGroup));
        OnPropertyChanged(nameof(IsInGameGroup));
        OnPropertyChanged(nameof(IsEncyclopediaGroup));
        OnPropertyChanged(nameof(IsOptionsTab));
        OnPropertyChanged(nameof(IsBuildTab));
        OnPropertyChanged(nameof(IsReportsTab));
        OnPropertyChanged(nameof(IsCodexTab));
        OnPropertyChanged(nameof(IsHeroesCodexNav));
        OnPropertyChanged(nameof(IsBlessingsCodexNav));
        OnPropertyChanged(nameof(IsAchievementsCodexNav));
        OnPropertyChanged(nameof(IsMechanicsCodexNav));
        OnPropertyChanged(nameof(IsUpdatesCodexNav));
        OnPropertyChanged(nameof(IsWorkspaceTab));
        OnPropertyChanged(nameof(ShowSecondaryNarrowBar));
        OnPropertyChanged(nameof(ShowWideInGameTopBar));
        OnPropertyChanged(nameof(IsInputPage));
        OnPropertyChanged(nameof(ShowSearchShortcut));
        OnPropertyChanged(nameof(DrawerTooltip));
    }

    public void UpdateWindowWidth(double width)
    {
        bool before = IsWideLayout;
        bool title = ShowTitleName;
        _currentWindowWidth = width;
        if (title != ShowTitleName) OnPropertyChanged(nameof(ShowTitleName));
        if (before != IsWideLayout) NotifyLayoutChanged();
    }

    [RelayCommand]
    public void ToggleWideMode()
    {
        IsFullScreen = IsWideMaximized = false;
        IsWideMode = !IsWideMode;
        _windowService.SetWideMode(IsWideMode);
        NotifyLayoutChanged();
        DisplayModeChanged?.Invoke();
        PersistPrefs();
    }

    [RelayCommand]
    public void ToggleWideMaximize()
    {
        if (!IsWideMode) return;
        if (IsFullScreen) IsFullScreen = false;
        else IsWideMaximized = !IsWideMaximized;
        WideMaximizeChanged?.Invoke();
    }

    [RelayCommand]
    public void ToggleFullScreen()
    {
        if (!IsWideMode || Options.IsRecording) return;
        IsFullScreen = !IsFullScreen;
        WideMaximizeChanged?.Invoke();
    }

    [RelayCommand] private void ToggleTopmost() => IsTopmost = !IsTopmost;
    partial void OnIsTopmostChanged(bool value) => PersistPrefs();
    [RelayCommand] private void ToggleHudVisibility() { if (HasPinnedContent) HudHidden = !HudHidden; }
    partial void OnHudHiddenChanged(bool value) => HudContentChanged?.Invoke();

    private void NotifyLayoutChanged()
    {
        bool wide = IsWideLayout;
        Reports.IsWideLayout = wide;
        Builds.IsWideLayout = wide;
        Souvenirs.IsWideLayout = wide;
        Codex.IsWideLayout = wide;
        Encounters.IsWideLayout = wide;
        OnPropertyChanged(nameof(IsWideLayout));
        OnPropertyChanged(nameof(ShowNarrowTabs));
        OnPropertyChanged(nameof(ShowWideRail));
        OnPropertyChanged(nameof(ShowSecondaryNarrowBar));
        OnPropertyChanged(nameof(ShowWideInGameTopBar));
        OnPropertyChanged(nameof(ShowShopDetailPanel));
        OnPropertyChanged(nameof(ShowShopDetailPlaceholder));
    }

    partial void OnActivePoolFilterChanged(EquipmentPoolFilter value)
    {
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterShop));
        OnPropertyChanged(nameof(IsFilterDirectAntique));
        OnPropertyChanged(nameof(IsFilterCrossAntique));
        OnPropertyChanged(nameof(IsFilterLto));
        OnPropertyChanged(nameof(IsFilterComponents));
        OnPropertyChanged(nameof(IsFilterUncraftedAntique));
        OnPropertyChanged(nameof(IsFilterOwnedProgress));
        OnPropertyChanged(nameof(ShowUncraftedAntiquePill));
        OnPropertyChanged(nameof(ShowOwnedProgressPill));
        ApplyEquipmentFilters();
    }

    partial void OnSortEquipmentByWeightChanged(bool value)
    {
        RefreshPinnedAndShelfFeedback();
        ApplyEquipmentFilters();
    }

    partial void OnEquipmentQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasEquipmentQuery));
        ApplyEquipmentFilters();
        RefreshShopCrossMatches();
    }

    partial void OnIsShopShelfOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsShopTabPlain));
        if (value) RebuildShopShelfQuickCandidates();
    }

    partial void OnShopShelfQueryChanged(string value) => RebuildShopShelfQuickCandidates();

    partial void OnHeroPickerQueryChanged(string value) => RefreshFilteredHeroes();

    partial void OnReverseLookupComponentKeyChanged(string? value)
    {
        OnPropertyChanged(nameof(HasReverseLookup));
        OnPropertyChanged(nameof(ReverseLookupBannerText));
        foreach (ComponentQuickChipViewModel chip in QuickComponents)
        {
            chip.IsActive = string.Equals(chip.Key, value, StringComparison.Ordinal);
        }

        RecalculateAllOwnership();
        ApplyEquipmentFilters();
    }

    partial void OnSelectedEquipmentChanged(EquipmentCardViewModel? oldValue, EquipmentCardViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }

        OnPropertyChanged(nameof(HasSelectedEquipment));
        OnPropertyChanged(nameof(ShowShopDetailPanel));
        OnPropertyChanged(nameof(ShowShopDetailPlaceholder));
    }

    partial void OnCurrentGoldChanged(int? value)
    {
        OnPropertyChanged(nameof(HasCurrentGold));
        OnPropertyChanged(nameof(CurrentGoldText));
        if (!_applyingSnapshot) RecalculateAllOwnership();
    }

    partial void OnAnchorSideChanged(OverlayAnchorSide value)
    {
        _windowService.SetAnchorSide(IsGsiLaunchAvailable && !NormalWindow ? value : OverlayAnchorSide.Manual);
        if (!_applyingOptions) PersistPrefs();
    }

    partial void OnIsClickThroughLockedChanged(bool value)
    {
        foreach (var group in HudGroups) group.IsClickThroughLocked = value;
        OnPropertyChanged(nameof(HudButtonLabel));
        OnPropertyChanged(nameof(HudTooltip));
        ClickThroughChanged?.Invoke(this, value);
        PersistPrefs();
    }

    [RelayCommand]
    private void SwitchSection(string? sectionName)
    {
        _pendingHeroSection = null;
        if (sectionName == "Build") Builds.EnterWorkshop();
        if (sectionName is "Enhance" || sectionName?.StartsWith("Hero:", StringComparison.Ordinal) == true)
        {
            if (SelectedHero is null)
            {
                ActiveSection = OverlayTabSection.Souvenirs;
                if (sectionName != "Enhance")
                {
                    _pendingHeroSection = sectionName;
                    IsHeroPickerOpen = true;
                }
                return;
            }
            ActiveSection = OverlayTabSection.Hero;
            Codex.FocusHero(SelectedHero.Name, sectionName == "Enhance" ? "Overview" : sectionName[5..]);
            return;
        }
        if (sectionName is not null && sectionName.StartsWith("Codex:", StringComparison.Ordinal))
        {
            Codex.SwitchTabCommand.Execute(sectionName["Codex:".Length..]);
            ActiveSection = OverlayTabSection.Codex;
            return;
        }
        if (string.Equals(sectionName, "InGameRoot", StringComparison.Ordinal))
        {
            if (!IsInGameGroup) ActiveSection = _lastInGameSection == OverlayTabSection.Hero && !HasHero
                ? OverlayTabSection.Souvenirs : _lastInGameSection;
            return;
        }
        if (string.Equals(sectionName, "EncyclopediaRoot", StringComparison.Ordinal))
        {
            if (!IsEncyclopediaGroup) ActiveSection = _lastEncyclopediaSection;
            return;
        }
        if (string.Equals(sectionName, "EncountersLast", StringComparison.Ordinal))
        {
            if (!IsEncounterGroup) ActiveSection = _lastEncounterSection;
            return;
        }
        if (string.Equals(sectionName, "Shop:Shelf", StringComparison.Ordinal))
        {
            ActiveSection = OverlayTabSection.Shop;
            IsShopShelfOpen = !IsShopShelfOpen;
            return;
        }
        if (string.Equals(sectionName, "Shop", StringComparison.Ordinal))
        {
            IsShopShelfOpen = false;
            ActiveSection = OverlayTabSection.Shop;
            return;
        }
        ActiveSection = sectionName switch
        {
            "Souvenirs" => OverlayTabSection.Souvenirs,
            "Augments" => OverlayTabSection.Augments,
            "Route" or "Stages:Route" => OverlayTabSection.Route,
            "Bonus" => OverlayTabSection.Bonus,
            "Stages" or "Encounters" => OverlayTabSection.Stages,
            "Bosses" => OverlayTabSection.Bosses,
            "Intermission" => OverlayTabSection.Intermission,
            "Options" => OverlayTabSection.Options,
            "Build" => OverlayTabSection.Build,
            "Reports" => OverlayTabSection.Reports,
            "Codex" => OverlayTabSection.Codex,
            _ => OverlayTabSection.Shop,
        };
    }

    [RelayCommand]
    private void SetPoolFilter(string? filterName)
    {
        ActivePoolFilter = filterName switch
        {
            "ShopPool" => EquipmentPoolFilter.ShopPool,
            "DirectAntique" => EquipmentPoolFilter.DirectAntique,
            "CrossPoolAntique" => EquipmentPoolFilter.CrossPoolAntique,
            "ComponentsOnly" => EquipmentPoolFilter.ComponentsOnly,
            "LtoOnly" => EquipmentPoolFilter.LtoOnly,
            "UncraftedAntique" => EquipmentPoolFilter.UncraftedAntique,
            "OwnedProgress" => EquipmentPoolFilter.OwnedProgress,
            _ => EquipmentPoolFilter.AllCraftable,
        };
    }

    [RelayCommand]
    public void ToggleSortEquipmentByWeight()
    {
        if (!HasHero) return;
        SortEquipmentByWeight = !SortEquipmentByWeight;
    }

    [RelayCommand]
    private void ToggleShopShelfPanel()
    {
        if (!IsShopTab)
        {
            ActiveSection = OverlayTabSection.Shop;
            IsShopShelfOpen = true;
            return;
        }
        IsShopShelfOpen = !IsShopShelfOpen;
        RefreshPinnedAndShelfFeedback();
    }

    [RelayCommand]
    public void SelectShopAct(string? actIndexText)
    {
        if (int.TryParse(actIndexText, out int act))
            ShopActIndex = Math.Clamp(act, 0, 2);
    }

    [RelayCommand]
    public void RecordPaidShopReroll() => RecordShopRefreshCore(isPaid: true);

    [RelayCommand]
    public void RecordFreeShopRefresh() => RecordShopRefreshCore(isPaid: false);

    [RelayCommand] private void CountPaidRefreshOnly() => FinishShopRefresh(isPaid: true);
    [RelayCommand] private void CountFreeRefreshOnly() => FinishShopRefresh(isPaid: false);

    [RelayCommand]
    public void AdvanceShopNextRound()
    {
        ResetShopMechanicsState();
        ClearShopShelf();
        RefreshPinnedAndShelfFeedback();
    }

    [RelayCommand]
    private void StartNewShopMatch()
    {
        _shopShelfController?.ResetMatchState();
        ResetShopMechanicsState();
        ShopActIndex = 0;
        Augments.ResetMatchSimulation();
        if (!HasLiveInventory) _ownedComponents.Clear();
        ClearShopShelf();
        RecalculateAllOwnership();
    }

    private void RecordShopRefreshCore(bool isPaid)
    {
        // 即使计时器的 UI 回调尚未执行，也不能把已过期的货架当成空架记账。
        if (!Builds.CanRecordShopRefresh) { Builds.CheckShelfExpiry(); return; }
        foreach (var (key, quote) in GetShopShelfQuotes())
        {
            if (_ownedComponents.GetValueOrDefault(key) > 0 || !_equipByKey.TryGetValue(key, out EquipmentEntry? eq))
                continue;
            _seenUnboughtShopKeys.Add(key);
            int? price = quote ?? (eq.Cost > 0 && !eq.UsesReferencePrice() ? eq.Cost : null);
            if (CurrentGold is int gold && price is int cost && gold >= cost)
                _skippedAffordableShopKeys.Add(key);
        }
        FinishShopRefresh(isPaid);
    }

    private void FinishShopRefresh(bool isPaid)
    {
        if (Builds.HasPendingShelfOffer) return;
        if (isPaid) ShopPaidRerollCount++;
        if (Builds.HasOffers) Builds.ResetShelfCommand.Execute(null);
        else NotifyShopShelfChanged();
    }

    [RelayCommand]
    public void ToggleShopShelfItem(string? equipKey)
    {
        if (string.IsNullOrWhiteSpace(equipKey) || !_equipByKey.ContainsKey(equipKey)) return;
        Builds.ToggleQuickOffer(equipKey);
        if (Builds.HasPendingShelfOffer) IsShopShelfOpen = true;
    }

    [RelayCommand]
    public void ClearShopShelf()
    {
        if (Builds.HasOffers) Builds.ResetShelfCommand.Execute(null);
    }

    [RelayCommand]
    private void JumpSearchToSouvenirs()
    {
        if (HasEquipmentQuery) JumpSearchToSouvenirsCore(EquipmentQuery);
    }

    [RelayCommand]
    private void JumpSearchToAugments()
    {
        if (HasEquipmentQuery) JumpSearchToAugmentsCore(EquipmentQuery);
    }

    private void JumpSearchToShopCore(string query)
    {
        ActiveSection = OverlayTabSection.Shop;
        IsShopShelfOpen = false;
        ReverseLookupComponentKey = null;
        ReverseLookupComponentName = null;
        ActivePoolFilter = EquipmentPoolFilter.AllCraftable;
        EquipmentQuery = query;
    }

    private void JumpSearchToSouvenirsCore(string query)
    {
        ActiveSection = OverlayTabSection.Souvenirs;
        Souvenirs.ApplyExternalQuery(query);
    }

    private void JumpSearchToAugmentsCore(string query)
    {
        ActiveSection = OverlayTabSection.Augments;
        Augments.ApplyExternalQuery(query);
    }

    private int CountEquipmentMatches(string query)
    {
        string[] tokens = Tokenize(query);
        if (tokens.Length == 0) return 0;
        return _heroEquipmentCatalog.Count(c => MatchesEquipmentTokens(c, tokens));
    }

    private void RefreshShopCrossMatches()
    {
        CrossSouvenirMatches = HasEquipmentQuery ? Souvenirs.CountMatches(EquipmentQuery) : 0;
        CrossAugmentMatches = HasEquipmentQuery ? Augments.CountMatches(EquipmentQuery) : 0;
        OnPropertyChanged(nameof(HasCrossSouvenirMatches));
        OnPropertyChanged(nameof(HasCrossAugmentMatches));
        OnPropertyChanged(nameof(HasAnyShopCrossMatches));
        OnPropertyChanged(nameof(CrossSouvenirLabel));
        OnPropertyChanged(nameof(CrossAugmentLabel));
    }

    private Dictionary<string, int?> GetShopShelfQuotes() => Builds.FreshOffers
        .Where(o => _equipByKey.ContainsKey(o.Key)).GroupBy(o => o.Key, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.Min(o => o.Price), StringComparer.Ordinal);

    private void NotifyShopShelfChanged()
    {
        OnPropertyChanged(nameof(ActiveShopShelfCount));
        OnPropertyChanged(nameof(HasActiveShopShelf));
        OnPropertyChanged(nameof(ShopShelfPillLabel));
        RefreshPinnedAndShelfFeedback();
        if (IsShopShelfOpen) RebuildShopShelfQuickCandidates();
    }

    private void OnBuildShelfOffersChanged() => NotifyShopShelfChanged();

    private void RebuildShopShelfQuickCandidates()
    {
        var shelfKeys = GetShopShelfQuotes().Keys;
        string[] tokens = Tokenize(ShopShelfQuery);
        List<ShopShelfCandidateViewModel> items = [];

        var neededByPinned = new HashSet<string>(StringComparer.Ordinal);
        void CollectPinnedParts(string itemKey, int depth)
        {
            if (depth > 4 || !neededByPinned.Add(itemKey)) return;
            if (_equipByKey.TryGetValue(itemKey, out var peq) && peq.Recipe is { Components: var comps })
                foreach (string ck in comps) CollectPinnedParts(ck, depth + 1);
        }
        foreach (string pk in PinnedEquipmentKeys) CollectPinnedParts(pk, 0);

        // 优先展示：已标记在售 -> 钉住装备缺失配件/本体 -> 当前英雄常用散件与商店池装备
        IEnumerable<EquipmentEntry> pinnedAndShelf = shelfKeys
            .Concat(neededByPinned)
            .Where(_equipByKey.ContainsKey)
            .Select(k => _equipByKey[k]);
        IEnumerable<EquipmentEntry> source = HasHero
            ? pinnedAndShelf
                .Concat(_heroEquipmentCatalog.Select(c => c.Entry))
                .Concat(QuickComponents.Select(q => _equipByKey[q.Key]))
                .Concat(_pack.Equipment.Where(e => e.IsLto))
                .DistinctBy(e => e.Key)
            : pinnedAndShelf.Concat(_pack.Equipment).DistinctBy(e => e.Key);

        foreach (var eq in source
            .Where(e => tokens.Length == 0 || tokens.All(t => e.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(e => shelfKeys.Contains(e.Key) ? 1 : 0)
            .ThenByDescending(e => neededByPinned.Contains(e.Key) ? 1 : 0)
            .ThenByDescending(e => e.IsLto ? 1 : 0)
            .ThenBy(e => e.Kind == "component" ? 0 : 1)
            .ThenBy(e => e.Cost)
            .Take(32))
        {
            bool onShelf = shelfKeys.Contains(eq.Key);
            string role = onShelf ? "在售" : neededByPinned.Contains(eq.Key) ? "钉住相关" : eq.IsLto ? "特惠" : "";
            items.Add(new ShopShelfCandidateViewModel(eq.Key, eq.Name, eq.Cost, role, _icons.GetIcon(eq.IconKey), onShelf));
        }

        ShopShelfQuickCandidates.Clear();
        foreach (var it in items) ShopShelfQuickCandidates.Add(it);
    }

    public void ShowUncraftedAntiquesInShop()
    {
        if (SelectedHero is not null) SelectHero(null);
        EquipmentQuery = string.Empty;
        ReverseLookupComponentKey = null;
        ReverseLookupComponentName = null;
        ActivePoolFilter = EquipmentPoolFilter.UncraftedAntique;
        ActiveSection = OverlayTabSection.Shop;
    }

    [RelayCommand]
    private void ToggleHeroPicker()
    {
        IsHeroPickerOpen = !IsHeroPickerOpen;
        if (IsHeroPickerOpen)
        {
            HeroPickerQuery = string.Empty;
            RefreshFilteredHeroes();
        }
    }

    [RelayCommand]
    public void SelectHero(string? heroName)
    {
        HeroOptionViewModel? target = null;
        if (heroName is not null && !_heroByName.TryGetValue(heroName, out target)) return;

        if (!ReferenceEquals(SelectedHero, target))
        {
            if (SelectedHero is not null) SelectedHero.IsSelected = false;
            SelectedHero = target;
            if (target is not null) target.IsSelected = true;
            _lastHeroName = target?.Name;
            OnPropertyChanged(nameof(HasHero)); OnPropertyChanged(nameof(HeroCaption));
            OnPropertyChanged(nameof(HeroSummary)); OnPropertyChanged(nameof(AllFilterLabel));
            OnPropertyChanged(nameof(ShopFilterLabel)); OnPropertyChanged(nameof(AntiqueFilterLabel));
            OnPropertyChanged(nameof(ShowUncraftedAntiquePill));
            SelectedEquipment = null;
            ActivePoolFilter = EquipmentPoolFilter.AllCraftable;
            if (target is null) SortEquipmentByWeight = false;
            ReverseLookupComponentKey = null;
            ReverseLookupComponentName = null;
            Souvenirs.SyncSelectedHero(target?.Name);
            Augments.SyncSelectedHero(target?.Profile, _lastBuildSnapshot);
            Codex.SyncSelectedHero(target?.Name);
            if (target is null && IsHeroTab) ActiveSection = OverlayTabSection.Souvenirs;
            Builds.SyncSelectedHero(target?.Profile);
            Builds.UpdateLive(_lastBuildSnapshot, target?.Profile.InternalName);
            _shopShelfController.SetHero(target?.Profile);
            RebuildHeroEquipmentCatalog();
            OnPropertyChanged(nameof(ActiveShopShelfCount));
            OnPropertyChanged(nameof(HasActiveShopShelf));
            OnPropertyChanged(nameof(ShopShelfPillLabel));
            if (IsShopShelfOpen) RebuildShopShelfQuickCandidates();
            PersistPrefs();
        }

        if (target is not null && IsHeroPickerOpen && _pendingHeroSection is { } section) SwitchSection(section);
        IsHeroPickerOpen = false;
    }

    partial void OnIsHeroPickerOpenChanged(bool value)
    {
        _windowService.SetSlashSearchEnabled(ShowSearchShortcut);
        OnPropertyChanged(nameof(ShowSearchShortcut));
        if (!value) _pendingHeroSection = null;
    }

    [RelayCommand]
    public void ToggleReverseLookupComponent(string? componentKey)
    {
        if (string.IsNullOrWhiteSpace(componentKey))
        {
            ClearReverseLookup();
            return;
        }

        if (string.Equals(ReverseLookupComponentKey, componentKey, StringComparison.Ordinal))
        {
            ClearReverseLookup();
            return;
        }

        if (_equipByKey.TryGetValue(componentKey, out EquipmentEntry? comp))
        {
            ReverseLookupComponentName = comp.Name;
            ReverseLookupComponentKey = comp.Key;
            ActiveSection = OverlayTabSection.Shop;
        }
    }

    [RelayCommand]
    public void ClearReverseLookup()
    {
        ReverseLookupComponentName = null;
        ReverseLookupComponentKey = null;
    }

    [RelayCommand]
    private void ClearEquipmentQuery() => EquipmentQuery = string.Empty;

    [RelayCommand]
    public void SelectEquipment(EquipmentCardViewModel? card)
    {
        if (card is not null)
        {
            SelectedEquipment = card;
        }
    }

    [RelayCommand]
    private void ToggleEquipmentDetail(EquipmentCardViewModel? card) =>
        SelectedEquipment = ReferenceEquals(card, SelectedEquipment) ? null : card;

    [RelayCommand]
    public void JumpToEquipmentByKey(string? equipKey)
    {
        if (string.IsNullOrWhiteSpace(equipKey))
        {
            return;
        }

        ActiveSection = OverlayTabSection.Shop;
        EquipmentCardViewModel? card = _heroEquipmentCatalog.FirstOrDefault(c => c.Key == equipKey);
        if (card is not null)
        {
            if (!FilteredEquipment.Contains(card))
            {
                EquipmentQuery = string.Empty;
                ReverseLookupComponentKey = null;
                ReverseLookupComponentName = null;
                ActivePoolFilter = EquipmentPoolFilter.AllCraftable;
            }

            SelectedEquipment = card;
        }
    }

    [RelayCommand(CanExecute = nameof(CanMarkComponentsManually))]
    public void ToggleComponentOwnedManual(string? componentKey)
    {
        if (!CanMarkComponentsManually || string.IsNullOrWhiteSpace(componentKey)) return;
        if (!_ownedComponents.Remove(componentKey)) _ownedComponents.Add(componentKey, 1);
        RecalculateAllOwnership();
    }

    [RelayCommand]
    private void CycleRecipe(EquipmentCardViewModel? card)
    {
        if (card is null || !card.HasAlternativeRoutes) return;
        card.PreferNextRoute(ReverseLookupComponentKey);
        RecalculateAllOwnership();
    }

    [RelayCommand]
    public void TogglePinEquipment(EquipmentCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        if (HudGroups.FirstOrDefault(g => g.EquipmentKeys.Contains(card.Key)) is { } group)
        {
            group.EquipmentKeys.Remove(card.Key);
            card.IsPinned = false;
        }
        else
        {
            PinnedHud.EquipmentKeys.Add(card.Key);
            card.IsPinned = true;
        }
        CommitHudChange();
    }

    [RelayCommand]
    public void ToggleCraftedAntique(EquipmentCardViewModel? card)
    {
        if (card is null || !card.IsAntique)
        {
            return;
        }

        if (!_craftedAntiques.Add(card.Key))
        {
            _craftedAntiques.Remove(card.Key);
        }

        card.IsCraftedAntique = _craftedAntiques.Contains(card.Key);
        Codex.SyncCraftedAntiques(_craftedAntiques);
        if (ActivePoolFilter == EquipmentPoolFilter.UncraftedAntique) ApplyEquipmentFilters();
        PersistPrefs();
    }

    [RelayCommand]
    public void SelectBonusRound(BonusRoundItemViewModel? bonus)
    {
        if (bonus is null)
        {
            return;
        }

        if (SelectedBonus is not null)
        {
            SelectedBonus.IsSelected = false;
        }

        SelectedBonus = bonus;
        SelectedBonus.IsSelected = true;
    }

    [RelayCommand]
    public void TogglePinBonusRound(BonusRoundItemViewModel? bonus)
    {
        if (bonus is null)
        {
            return;
        }
        TogglePinBonusByKey(bonus.Key);
    }

    public void TogglePinBonusByKey(string? bonusKey)
    {
        if (string.IsNullOrWhiteSpace(bonusKey)) return;
        var group = HudGroups.FirstOrDefault(g => g.BonusKey is not null) ?? PinnedHud;
        group.BonusKey = group.BonusKey == bonusKey ? null : bonusKey;
        CommitHudChange();
    }

    [RelayCommand]
    public void SelectBoss(BossItemViewModel? boss)
    {
        if (boss is null)
        {
            return;
        }

        if (SelectedBoss is not null)
        {
            SelectedBoss.IsSelected = false;
        }

        SelectedBoss = boss;
        SelectedBoss.IsSelected = true;
    }

    [RelayCommand]
    public void SelectRound(RoundNodeViewModel? round)
    {
        if (round is null)
        {
            return;
        }

        if (SelectedRound is not null)
        {
            SelectedRound.IsSelected = false;
        }

        SelectedRound = round;
        SelectedRound.IsSelected = true;
    }

    [RelayCommand]
    public void TogglePassThrough()
    {
        IsClickThroughLocked = !IsClickThroughLocked;
    }

    [RelayCommand]
    private void RequestHideDrawer() => HideDrawerRequested?.Invoke(this, EventArgs.Empty);

    public void ApplyLiveSnapshot(GameLiveSnapshot snapshot)
    {
        if (_disposed) return;
        bool postGame = snapshot.GameState == "DOTA_GAMERULES_STATE_POST_GAME";
        bool alreadyEnded = snapshot.MatchId is { } number && (number == _lastFinishedBuildMatch ||
            _journal.Runs.Any(r => r.MatchId == number && r.Phase == RunPhase.Ended));
        // 旧局的终局重发仍交给战报归档，但不能把正在看的新局英雄、库存或参考模板切回去。
        if (_lastLiveMatch is { } current && snapshot.MatchId is { } incoming && incoming != current &&
            (postGame || alreadyEnded))
        {
            _ = TrackJournalAsync(_journal.ObserveAsync(snapshot, null, AutoLookupReports, Reports.AutoLookupToken));
            return;
        }
        bool sameRun = snapshot.MatchId is { } mid && mid == _lastLiveMatch;
        bool ownEvent = snapshot.IsLocalParticipant == true && snapshot.HasMidwayEvidence;
        bool ownEnd = postGame && (ownEvent || sameRun) && snapshot.IsLocalParticipant != false;
        // 只结束已随这场对局使用的计划。留在结算页时，玩家可以为下一局另选参考。
        bool finishReference = ownEnd && (Builds.ReferenceMatchId is { } bound ? snapshot.MatchId == bound :
            _lastBuildSnapshot is { IsLocalParticipant: true, HasMidwayEvidence: true, MatchId: null });
        if (snapshot.IsConnected && snapshot.IsLocalParticipant != false && !postGame && !alreadyEnded)
        {
            bool newMatch = snapshot.MatchId is > 0 && _lastShelfMatchId is > 0 && snapshot.MatchId != _lastShelfMatchId;
            bool timeRestarted = snapshot.HasGameTime && _lastBuildSnapshot.HasGameTime && snapshot.GameTimeSeconds < _lastBuildSnapshot.GameTimeSeconds;
            if (newMatch || timeRestarted) StartNewShopMatch();
            if (snapshot.MatchId is > 0) _lastShelfMatchId = snapshot.MatchId;
        }
        if (ownEvent && snapshot.MatchId is { } eventId) _lastLiveMatch = eventId;
        if (ownEnd && snapshot.MatchId.HasValue) _lastFinishedBuildMatch = snapshot.MatchId;
        _lastBuildSnapshot = postGame || alreadyEnded || snapshot.IsLocalParticipant == false ||
            (snapshot.MatchId.HasValue && !ownEvent && !sameRun) ? GameLiveSnapshot.Disconnected : snapshot;
        Builds.UpdateLive(_lastBuildSnapshot, SelectedHero?.Profile.InternalName);
        Augments.SyncSelectedHero(SelectedHero?.Profile, _lastBuildSnapshot);
        var observedPlan = (postGame || alreadyEnded) && !finishReference ? null : Builds.ActivePlan;
        _ = TrackJournalAsync(_journal.ObserveAsync(snapshot, observedPlan, AutoLookupReports, Reports.AutoLookupToken));
        if (finishReference) Builds.EndReference();
        var hero = snapshot.IsConnected && snapshot.HeroInternalName is { } name ? _heroByInternalName.GetValueOrDefault(name) : null;
        int? gold = snapshot.IsConnected ? snapshot.CurrentGold : null;
        bool goldChanged = CurrentGold != gold;
        bool inventoryChanged = ApplyInventory(snapshot);
        _lastGsiHadHero = hero is not null;
        _lastGsiHadGold = gold.HasValue;
        _lastGsiHadInventory = HasLiveInventory;
        if (snapshot.IsConnected && _gsiDiagnosticNotice.Length > 0)
        {
            string prev = _gsiDiagnosticNotice;
            _gsiDiagnosticNotice = "";
            if (OperationNotice == prev) OperationNotice = "";
        }
        IsGsiConnected = snapshot.IsConnected;
        IsGsiSynchronized = hero is not null && gold.HasValue && HasLiveInventory;
        OnPropertyChanged(nameof(GsiStatusHint));
        _applyingSnapshot = true;
        try { CurrentGold = gold; }
        finally { _applyingSnapshot = false; }
        if (hero is not null && hero != SelectedHero) SelectHero(hero.Name);
        else
        {
            if (inventoryChanged || goldChanged) RecalculateAllOwnership();
        }
        _shopShelfController.OnGsiSnapshot(snapshot, SelectedHero?.Profile, AutoScanShopShelf);
    }

    private void OpenBuildWorkspace() => ActiveSection = OverlayTabSection.Build;
    private void OnReferenceChanged()
    {
        foreach (var card in _heroEquipmentCatalog) card.BuildHint = Builds.HintFor(card.Key);
        var next = (Builds.ActivePlan?.Id, Builds.ActivePlan?.Revision);
        if (_referenceIdentity == next) return;
        _referenceIdentity = next;
        _ = TrackJournalAsync(_journal.ReferenceChangedAsync(Builds.ActivePlan));
    }
    private void OnJournalChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed) return;
        // 断线后也可能由同场录像或在线结算确认结束，无需等游戏再发一次终局。
        if ((_lastBuildSnapshot.MatchId ?? Builds.ReferenceMatchId) is { } id &&
            _journal.Runs.Any(r => r.MatchId == id && r.Phase == RunPhase.Ended))
        {
            _lastFinishedBuildMatch = id;
            if (_lastBuildSnapshot.MatchId == id)
            {
                _lastBuildSnapshot = GameLiveSnapshot.Disconnected;
                Builds.UpdateLive(_lastBuildSnapshot, SelectedHero?.Profile.InternalName);
            }
            if (Builds.ReferenceMatchId == id) Builds.EndReference();
        }
        OnPropertyChanged(nameof(JournalShortcutText));
        OnPropertyChanged(nameof(JournalStatusBadge));
        OnPropertyChanged(nameof(HasJournalStatusBadge));
        OnPropertyChanged(nameof(CanChangeAutoLookup));
        OnPropertyChanged(nameof(AutoLookupTooltip));
        if (_journal.StartupNotice.Length > 0 && _journalNotice != _journal.StartupNotice)
        {
            _journalNotice = _journal.StartupNotice;
            OperationNotice = (OperationNotice + " " + _journalNotice).Trim();
        }
    });

    private async Task TrackJournalAsync(Task operation)
    {
        try { await operation.ConfigureAwait(false); }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            Trace.TraceWarning($"写入对局记录失败：{e.Message}");
            Dispatcher.UIThread.Post(() => { if (!_disposed) OperationNotice = $"无法保存战报：{e.Message}"; });
        }
    }
    private void UpdateCaptureIndicator() =>
        Reports.OtherCaptureEnabled = AutoCollectPostGame || AutoLookupReports || ReplayVerificationEnabled;
    partial void OnAutoLookupReportsChanged(bool value)
    {
        UpdateCaptureIndicator();
        Reports.CaptureChanged();
        OnPropertyChanged(nameof(AutoLookupTooltip));
        PersistPrefs();
    }

    private bool ApplyInventory(GameLiveSnapshot snapshot)
    {
        bool wasLive = HasLiveInventory;
        HasLiveInventory = snapshot.IsConnected && snapshot.HasInventoryData;
        if (!wasLive && !HasLiveInventory) return false; // 没有游戏背包接管时，保留玩家的手动勾选。

        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        if (HasLiveInventory)
            foreach (string key in snapshot.OwnedItemKeys)
                counts[key] = counts.GetValueOrDefault(key) + 1;
        if (counts.Count == _ownedComponents.Count && counts.All(kv => _ownedComponents.GetValueOrDefault(kv.Key) == kv.Value))
            return false;
        _ownedComponents = counts;
        return true;
    }

    private void OnGsiSnapshotReceived(object? sender, GameLiveSnapshot snapshot)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplyLiveSnapshot(snapshot);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplyLiveSnapshot(snapshot));
        }
    }

    private void OnTogglePassThroughRequested(object? sender, EventArgs e) => RunShortcut(TogglePassThrough);
    private void OnToggleWideModeRequested(object? sender, EventArgs e) => RunShortcut(ToggleWideMode);

    private void RunShortcut(Action action)
    {
        void Run()
        {
            if (!_disposed && !Options.IsRecording) action();
        }
        if (Dispatcher.UIThread.CheckAccess()) Run();
        else Dispatcher.UIThread.Post(Run);
    }
    private void OnToggleFullScreenRequested(object? sender, EventArgs e) => RunShortcut(ToggleFullScreen);
    private void OnToggleTopmostRequested(object? sender, EventArgs e) => RunShortcut(ToggleTopmost);
    private void OnToggleHudVisibilityRequested(object? sender, EventArgs e) => RunShortcut(ToggleHudVisibility);
    private void OnScanShopShelfRequested(object? sender, EventArgs e) => RunShortcut(() => _ = ScanShopShelfNowAsync());

    [RelayCommand]
    public Task ScanShopShelfNowAsync() => _shopShelfController.ScanNowAsync();

    internal void SetShopShelfDrawerHooks(Func<ShelfScreenRect?>? boundsResolver, Func<Func<Task>, Task>? temporaryHideRunner)
    {
        _shopShelfController.SetDrawerBoundsResolver(boundsResolver);
        _shopShelfController.SetTemporaryHideRunner(temporaryHideRunner);
    }

    internal void NotifyGameArtReloaded()
    {
        _shopShelfController.InvalidateIconTemplates();
        _shopShelfController.PrewarmIconTemplates();
    }

    public void PollShopShelfForTest() => _shopShelfController.PollOnceForTest();

    public TimeSpan CurrentShopShelfPollIntervalForTest => _shopShelfController.CurrentPollInterval;

    private void OnShopShelfTransition(ShopShelfTransition transition)
    {
        void Apply()
        {
            if (_disposed) return;
            ApplyShopShelfTransition(transition);
        }

        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    private void ApplyShopShelfTransition(ShopShelfTransition transition)
    {
        ShopShelfAutoStatusText = transition.StatusText;

        if (!transition.CommitShelf)
        {
            if (!transition.AutoTriggered && transition.StatusText.Length > 0 &&
                (transition.ScanResult.IsOccludedByDrawer || !transition.ShopOpen))
            {
                OperationNotice = $"商店货架：{transition.StatusText}";
            }
            return;
        }

        if (OperationNotice.StartsWith("商店货架：", StringComparison.Ordinal))
            OperationNotice = "";

        if (transition.IsRoundReset)
            ResetShopMechanicsState();

        if (transition.DetectedActIndex is int detectedAct)
            ShopActIndex = Math.Clamp(detectedAct, 0, 2);

        if (!transition.IsRoundReset && transition.SkippedPrimaryItems.Count > 0)
        {
            foreach (var skipped in transition.SkippedPrimaryItems)
            {
                if (_ownedComponents.GetValueOrDefault(skipped.Key) > 0 ||
                    !_equipByKey.TryGetValue(skipped.Key, out EquipmentEntry? eq))
                    continue;

                _seenUnboughtShopKeys.Add(skipped.Key);
                int? price = skipped.QuotedPrice ?? (eq.Cost > 0 && !eq.UsesReferencePrice() ? eq.Cost : null);
                if (CurrentGold is int gold && price is int cost && gold >= cost && !skipped.IsCantAfford)
                    _skippedAffordableShopKeys.Add(skipped.Key);
            }
        }

        if (transition.IsPaidReroll)
        {
            ShopPaidRerollCount = transition.InferredPaidRerollCount is int n
                ? Math.Max(ShopPaidRerollCount + 1, n)
                : ShopPaidRerollCount + 1;
        }
        else if (!transition.IsRoundReset &&
                 transition.InferredPaidRerollCount is int currentPaid &&
                 currentPaid > ShopPaidRerollCount)
        {
            ShopPaidRerollCount = currentPaid;
        }

        bool replaceCycle = transition.IsRoundReset ||
                            transition.IsPaidReroll ||
                            transition.SkippedPrimaryItems.Count > 0;
        Builds.ApplyAutoDetectedShelf(transition.ScanResult.Items, replaceCycle);
        NotifyShopShelfChanged();
    }

    private void RefreshFilteredHeroes()
    {
        string[] tokens = Tokenize(HeroPickerQuery);
        FilteredHeroes.Clear();
        foreach (HeroPoolProfile profile in _pack.Heroes)
        {
            var hero = _heroByName[profile.Name];
            if (tokens.Length == 0 || tokens.All(t => hero.Profile.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                FilteredHeroes.Add(hero);
            }
        }
    }

    private void RebuildHeroEquipmentCatalog()
    {
        Dictionary<string, (EquipmentSourceKind Kind, string Badge, string? ExtraVia)> roleMap = new(StringComparer.Ordinal);
        if (SelectedHero is not { Profile: var hp })
        {
            foreach (var e in _pack.Equipment)
                roleMap.Add(e.Key, e.IsAntique ? (EquipmentSourceKind.DirectAntique, "古董", null) :
                    e.IsLto ? (EquipmentSourceKind.LtoItem, "限时特惠", null) :
                    e.Kind == "component" ? (EquipmentSourceKind.Component, "配件", null) : (EquipmentSourceKind.ShopPool, "商店装备", null));
        }
        else
        {
            HashSet<string> seenNames = new(StringComparer.Ordinal);
            void Track(string key, EquipmentSourceKind kind, string badge, string? extraVia)
            {
                if (roleMap.TryAdd(key, (kind, badge, extraVia)) && _equipByKey.TryGetValue(key, out var found))
                {
                    seenNames.Add(found.Name);
                }
            }

            foreach (string key in hp.ShopItems)
                Track(key, EquipmentSourceKind.ShopPool, "商店池", null);
            foreach (string key in hp.Antiques)
                Track(key, EquipmentSourceKind.DirectAntique, "直出古董", null);
            foreach (var extra in hp.ExtraAntiques)
                Track(extra.Key, EquipmentSourceKind.CrossPoolAntique, "跨池可合", extra.ViaLabel);
            foreach (string key in hp.LtoAntiques ?? [])
                Track(key, EquipmentSourceKind.CrossPoolAntique, "特惠材料可合", "需要从限时特惠补齐材料");
            foreach (var eq in _pack.Equipment.Where(e => e.IsLto && e.IsEquippable))
            {
                // 同名装备（如宽容之靴 item_dc_boots_of_bearing 与原版 item_boots_of_bearing）不重复展示。
                if (!seenNames.Contains(eq.Name))
                    Track(eq.Key, EquipmentSourceKind.LtoItem, "8折特惠", "可从八折特惠槽购买");
            }

            // 池外目标需要凑齐全部配件，且不需要购买池外卷轴。
            var obtainable = roleMap.Keys.ToHashSet(StringComparer.Ordinal);
            foreach (var eq in _pack.Equipment)
            {
                if (!eq.IsAntique && !roleMap.ContainsKey(eq.Key) && !seenNames.Contains(eq.Name) && eq.Recipe is { ScrollCost: 0 } &&
                    eq.Recipe.Components.All(obtainable.Contains) &&
                    eq.Recipe.Components.Any(c => _equipByKey.TryGetValue(c, out var comp) && comp.IsLto))
                    Track(eq.Key, EquipmentSourceKind.LtoCraft, "特惠合成", "需要从限时特惠补齐材料");
            }
        }
        List<EquipmentCardViewModel> cards = [];
        Dictionary<string, int> componentUsage = new(StringComparer.Ordinal);

        EquipmentCardViewModel MakeCard(EquipmentEntry eq, EquipmentSourceKind sourceKind, string badge, string? extraVia)
        {
            var compVms = eq.Recipe is null ? [] : BuildRoute(eq, eq.Recipe.Components);
            var alternatives = eq.Recipe?.AlternativeRoutes?.Select(route => BuildRoute(eq, route)).ToArray();

            List<TargetLinkViewModel> buildsIntoVms = [];
            foreach (string targetKey in eq.BuildsInto)
            {
                if (roleMap.ContainsKey(targetKey) && _equipByKey.TryGetValue(targetKey, out EquipmentEntry? targetEq))
                {
                    buildsIntoVms.Add(new TargetLinkViewModel(
                        targetEq.Key,
                        targetEq.Name,
                        targetEq.Cost,
                        _icons.GetIcon(targetEq.IconKey)));
                }
            }

            var leaf = PinnedShopMatcher.DecomposeLeafComponents(eq, _equipByKey);
            return new EquipmentCardViewModel(
                eq,
                sourceKind,
                badge,
                extraVia,
                _icons.GetIcon(eq.IconKey),
                compVms,
                buildsIntoVms, alternatives,
                leaf.Count,
                leaf.Summary)
            {
                IsPinned = PinnedEquipmentKeys.Contains(eq.Key),
                IsCraftedAntique = _craftedAntiques.Contains(eq.Key),
                BuildHint = Builds.HintFor(eq.Key),
            };
        }
        foreach (var (key, source) in roleMap)
        {
            if (!_equipByKey.TryGetValue(key, out var eq)) continue;
            var card = MakeCard(eq, source.Kind, source.Badge, source.ExtraVia);
            cards.Add(card);
            foreach (var part in card.AllComponents.Where(c => !c.IsScroll).DistinctBy(c => c.Key))
                componentUsage[part.Key] = componentUsage.GetValueOrDefault(part.Key) + 1;
        }
        // 切换英雄不应把已经钉住的配方变成没有配件的空卡。
        _otherPinnedCards.Clear();
        foreach (var key in PinnedEquipmentKeys.Where(k => !roleMap.ContainsKey(k)))
        {
            var eq = _equipByKey[key];
            _otherPinnedCards[key] = MakeCard(eq, EquipmentSourceKind.Component, "其他英雄配方", null);
        }

        _heroEquipmentCatalog = cards
            .OrderBy(c => (int)c.SourceKind)
            .ThenByDescending(c => c.HasRecipe)
            .ThenByDescending(c => c.Cost)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();

        // 生成「商店散件反查」快捷矩阵（优先展示限时特惠散件与高频共用散件）
        QuickComponents.Clear();
        IEnumerable<KeyValuePair<string, int>> rankedComponents = componentUsage
            .Where(kv => _equipByKey.ContainsKey(kv.Key))
            .OrderByDescending(kv => _equipByKey[kv.Key].IsLto ? 1 : 0)
            .ThenByDescending(kv => kv.Value)
            .ThenByDescending(kv => _equipByKey[kv.Key].Cost)
            .Take(10);

        foreach ((string compKey, int targetCount) in rankedComponents)
        {
            EquipmentEntry compEq = _equipByKey[compKey];
            QuickComponents.Add(new ComponentQuickChipViewModel(
                compEq.Key,
                compEq.Name,
                compEq.IsLto,
                targetCount,
                _icons.GetIcon(compEq.IconKey)));
        }

        RecalculateAllOwnership();
        ApplyEquipmentFilters();
    }

    private IReadOnlyList<RecipeComponentViewModel> BuildRoute(EquipmentEntry eq, IReadOnlyList<string> keys)
    {
        List<RecipeComponentViewModel> parts = [];
        foreach (var key in keys)
        {
            var part = _equipByKey[key];
            parts.Add(new(part.Key, part.Name, part.Cost, _icons.GetIcon(part.IconKey), false, false));
        }
        if (eq.Recipe is { ScrollCost: > 0 } recipe)
            parts.Add(new($"scroll:{eq.Key}", "卷轴", recipe.ScrollCost, null, true, false));
        return parts;
    }

    private void ApplyEquipmentFilters()
    {
        string[] tokens = Tokenize(EquipmentQuery);
        List<EquipmentCardViewModel> matched = [];

        foreach (EquipmentCardViewModel card in _heroEquipmentCatalog)
        {
            if (HasReverseLookup)
            {
                bool usesComponent = card.AllComponents.Any(c => c.Key == ReverseLookupComponentKey);
                if (!usesComponent)
                {
                    continue;
                }
            }
            else
            {
                bool matchesPool = HasHero
                    ? ActivePoolFilter switch
                    {
                        EquipmentPoolFilter.ShopPool => card.SourceKind == EquipmentSourceKind.ShopPool,
                        EquipmentPoolFilter.DirectAntique => card.SourceKind == EquipmentSourceKind.DirectAntique,
                        EquipmentPoolFilter.CrossPoolAntique => card.IsAntique && card.SourceKind == EquipmentSourceKind.CrossPoolAntique,
                        EquipmentPoolFilter.LtoOnly => card.IsLto,
                        EquipmentPoolFilter.UncraftedAntique => card.IsAntique && !card.IsCraftedAntique,
                        EquipmentPoolFilter.OwnedProgress => card.HasRecipe && card.OwnedComponentCount > 0 && _ownedComponents.GetValueOrDefault(card.Key) == 0,
                        _ => true,
                    }
                    : ActivePoolFilter switch
                    {
                        EquipmentPoolFilter.ShopPool => card.Entry.Kind == "shop",
                        EquipmentPoolFilter.DirectAntique => card.IsAntique,
                        EquipmentPoolFilter.ComponentsOnly => card.Entry.Kind == "component",
                        EquipmentPoolFilter.LtoOnly => card.IsLto,
                        EquipmentPoolFilter.UncraftedAntique => card.IsAntique && !card.IsCraftedAntique,
                        EquipmentPoolFilter.OwnedProgress => card.HasRecipe && card.OwnedComponentCount > 0 && _ownedComponents.GetValueOrDefault(card.Key) == 0,
                        _ => true,
                    };
                if (!matchesPool)
                {
                    continue;
                }
            }

            if (tokens.Length > 0 && !MatchesEquipmentTokens(card, tokens))
            {
                continue;
            }

            matched.Add(card);
        }

        if (HasHero && SortEquipmentByWeight)
        {
            matched = matched
                .OrderByDescending(c => c.HasCandidateWeight)
                .ThenByDescending(c => c.CandidateWeight)
                .ToList();
        }

        if (!FilteredEquipment.SequenceEqual(matched))
        {
            FilteredEquipment.Clear();
            foreach (EquipmentCardViewModel card in matched)
            {
                FilteredEquipment.Add(card);
            }
        }

        OnPropertyChanged(nameof(ResultSummaryText));
        OnPropertyChanged(nameof(ReverseLookupBannerText));
        OnPropertyChanged(nameof(IsFilteredEquipmentEmpty));

        if (SelectedEquipment is not null && !FilteredEquipment.Contains(SelectedEquipment)) SelectedEquipment = null;
    }

    private static bool MatchesEquipmentTokens(EquipmentCardViewModel card, string[] tokens)
    {
        foreach (string token in tokens)
        {
            bool hitSelf = card.Entry.SearchKey.Contains(token, StringComparison.OrdinalIgnoreCase) ||
                           card.SourceBadge.Contains(token, StringComparison.OrdinalIgnoreCase);
            bool hitComp = card.AllComponents.Any(c => c.Name.Contains(token, StringComparison.OrdinalIgnoreCase));
            if (!hitSelf && !hitComp)
            {
                return false;
            }
        }

        return true;
    }

    private void RecalculateAllOwnership()
    {
        foreach (EquipmentCardViewModel card in _heroEquipmentCatalog)
        {
            card.RecalculateOwnership(_ownedComponents, CurrentGold, ReverseLookupComponentKey);
        }
        foreach (var card in _otherPinnedCards.Values)
            card.RecalculateOwnership(_ownedComponents, CurrentGold);

        RefreshPinnedAndShelfFeedback();
        if (ActivePoolFilter == EquipmentPoolFilter.OwnedProgress)
            ApplyEquipmentFilters();
    }

    private void RefreshPinnedAndShelfFeedback()
    {
        var quotes = GetShopShelfQuotes();
        var shelfKeys = quotes.Keys.ToHashSet(StringComparer.Ordinal);
        var pinnedList = PinnedEquipmentKeys.ToArray();
        EquipmentCardViewModel? FindCard(string key) =>
            _heroEquipmentCatalog.FirstOrDefault(c => c.Key == key) ?? _otherPinnedCards.GetValueOrDefault(key);

        var eval = PinnedShopMatcher.EvaluatePinnedEquipment(
            pinnedList,
            _equipByKey,
            _ownedComponents,
            CurrentGold,
            shelfKeys,
            FindCard,
            iconKey => _icons.GetIcon(iconKey),
            quotes);
        _pinnedStatuses = eval.ByPinnedKey;

        foreach (var card in _heroEquipmentCatalog)
        {
            card.IsOnShopShelf = shelfKeys.Contains(card.Key);
            card.PinnedTargetHint = eval.CardPinnedHints.GetValueOrDefault(card.Key, "");
            ApplyShelfFlagsToCardComponents(card, shelfKeys);
        }
        foreach (var card in _otherPinnedCards.Values)
        {
            card.IsOnShopShelf = shelfKeys.Contains(card.Key);
            card.PinnedTargetHint = eval.CardPinnedHints.GetValueOrDefault(card.Key, "");
            ApplyShelfFlagsToCardComponents(card, shelfKeys);
        }

        PinnedShopAlerts.Clear();
        foreach (var banner in eval.Banners) PinnedShopAlerts.Add(banner);
        OnPropertyChanged(nameof(HasPinnedShopAlerts));

        var upgrades = PinnedShopMatcher.EvaluateOwnedUpgrades(_heroEquipmentCatalog, _ownedComponents);
        OwnedUpgradeChips.Clear();
        foreach (var up in upgrades) OwnedUpgradeChips.Add(up);
        OnPropertyChanged(nameof(HasOwnedUpgrades));
        OnPropertyChanged(nameof(OwnedUpgradeSummary));
        OnPropertyChanged(nameof(ShowOwnedProgressPill));
        OnPropertyChanged(nameof(ActiveShopShelfCount));
        OnPropertyChanged(nameof(HasActiveShopShelf));
        OnPropertyChanged(nameof(ShopShelfPillLabel));

        var shopCandidates = new List<ShopWeightCandidate>();
        if (HasHero)
        {
            foreach (var card in _heroEquipmentCatalog)
            {
                if (card.SourceKind is not (EquipmentSourceKind.ShopPool or EquipmentSourceKind.DirectAntique))
                    continue;
                shopCandidates.Add(new ShopWeightCandidate(
                    card.Key,
                    card.Name,
                    card.Cost,
                    card.SourceKind == EquipmentSourceKind.DirectAntique ? ShopCandidateKind.DirectAntique : ShopCandidateKind.ShopItem,
                    card.OwnedComponentCount > 0,
                    _ownedComponents.GetValueOrDefault(card.Key) > 0,
                    quotes.GetValueOrDefault(card.Key)));
            }
        }

        var weightEval = MidwayMechanicsCalculator.EvaluateShopWeights(
            shopCandidates,
            CurrentGold,
            shelfKeys,
            _seenUnboughtShopKeys,
            _skippedAffordableShopKeys,
            ShopActIndex,
            ShopPaidRerollCount,
            isRerollPreview: true);
        ShopMechanicsSummaryText = weightEval.SummaryText;

        bool showNextRefreshHints = HasHero && (
            IsShopShelfOpen ||
            SortEquipmentByWeight ||
            shelfKeys.Count > 0 ||
            ShopPaidRerollCount > 0 ||
            _seenUnboughtShopKeys.Count > 0 ||
            CurrentGold.HasValue ||
            _ownedComponents.Count > 0);
        foreach (var card in _heroEquipmentCatalog)
        {
            if (HasHero && weightEval.ByKey.TryGetValue(card.Key, out var wres))
            {
                card.HasCandidateWeight = true;
                card.CandidateWeight = wres.Weight;
                card.NextRefreshHint = showNextRefreshHints ? wres.HintText : "";
            }
            else
            {
                card.HasCandidateWeight = false;
                card.CandidateWeight = 0d;
                card.NextRefreshHint = "";
            }
        }
        foreach (var card in _otherPinnedCards.Values)
        {
            card.HasCandidateWeight = false;
            card.CandidateWeight = 0d;
            card.NextRefreshHint = "";
        }

        if (HasHero && SortEquipmentByWeight)
            ApplyEquipmentFilters();

        SyncPinnedHud();
    }

    private void ApplyShelfFlagsToCardComponents(EquipmentCardViewModel card, IReadOnlySet<string> shelfKeys)
    {
        _pinnedStatuses.TryGetValue(card.Key, out var status);
        foreach (var comp in card.AllComponents)
        {
            comp.IsInShopShelf = !comp.IsScroll &&
                (shelfKeys.Contains(comp.Key) || (status is not null && status.ShelfMatchedDirectParts.Contains(comp.Key)));
        }
    }

    private void SelectDefaultBonusAndStageItems()
    {
        if (BonusRounds.Count > 0)
        {
            foreach (BonusRoundItemViewModel item in BonusRounds)
            {
                item.IsPinned = string.Equals(item.Key, PinnedBonusKey, StringComparison.Ordinal);
            }

            SelectBonusRound(BonusRounds[0]);
        }

        if (Bosses.Count > 0)
        {
            SelectBoss(Bosses[0]);
        }

        if (RoundTimeline.Count > 0)
        {
            // 默认定位在第 2 回合（首个含 VIP 营救窗口的关卡）
            SelectRound(RoundTimeline.FirstOrDefault(r => r.HasVipWindow) ?? RoundTimeline[0]);
        }
    }

    private UserOverlayPrefs CurrentPrefs() => new(
            SelectedHeroName: _lastHeroName,
            AnchorSide: AnchorSide,
            IsClickThroughLocked: IsClickThroughLocked,
            CraftedAntiqueKeys: _craftedAntiques.ToList(),
            PinnedEquipmentKeys: PinnedEquipmentKeys.ToList(),
            PinnedBonusRoundKey: PinnedBonusKey,
            PinnedHudX: SavedHudPosition?.X,
            PinnedHudY: SavedHudPosition?.Y,
            Shortcuts: Shortcuts, Style: Appearance, WindowSizes: WindowSizes, AutoLookupReports: AutoLookupReports, IsWideMode: IsWideMode,
            IsTopmost: IsTopmost, NormalWindow: NormalWindow, AutoCaptureGameCache: _captureEnabled,
            HudGroups: HudGroups.Select(g => new PinnedHudGroupPrefs(g.EquipmentKeys.ToArray(), g.BonusKey, g.Position?.X, g.Position?.Y)).ToArray(),
            PrefsVersion: UserOverlayPrefs.CurrentVersion, VerifyReplaySettlement: ReplayVerificationEnabled, AutoCollectPostGame: AutoCollectPostGame,
            CompletedAchievementKeys: Codex.ExportCompletedAchievementKeys(),
            BlessingTrackDepths: Codex.ExportTrackDepths(),
            GuideAutoSync: GuideAutoSync,
            AutoScanShopShelf: AutoScanShopShelf);

    private string? ApplyOptions(OverlayShortcuts shortcuts, OverlayAnchorSide side, OverlayStyleSettings style, OverlayWindowSizes sizes)
    {
        if (!_canSavePrefs) return "本次无法读取偏好，未覆盖原设置。";
        if (Options.AutoCaptureGameCache && !_captureEnabled && !CanStartCapture) return Options.AutoCaptureTooltip;
        try
        {
            if (sizes.Error is { } sizeError) return sizeError;
            var next = CurrentPrefs() with { Shortcuts = shortcuts, AnchorSide = side, Style = style, WindowSizes = sizes,
                AutoCaptureGameCache = Options.AutoCaptureGameCache, VerifyReplaySettlement = Options.VerifyReplaySettlement };
            if (shortcuts == Shortcuts)
            {
                _prefsStore.Save(next);
            }
            else if (_windowService.TrySetShortcuts(shortcuts, () => _prefsStore.Save(next)) is { } error)
            {
                return error;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"保存选项失败：{e.Message}");
            return "未能保存选项。请检查目录写入权限或剩余空间；原设置仍然有效。";
        }
        Shortcuts = shortcuts;
        if (_captureEnabled != Options.AutoCaptureGameCache)
            ApplySavedCapture(Options.AutoCaptureGameCache);
        if (ReplayVerificationEnabled != Options.VerifyReplaySettlement)
            ApplyReplayMode(Options.VerifyReplaySettlement);
        if (OperationNotice == InvalidShortcutNotice) OperationNotice = "";
        foreach (var group in HudGroups) group.ToggleShortcut = shortcuts.Hud.ToString();
        ShopShelfScanHotkeyHint = shortcuts.EffectiveShopShelfScan.ToString();
        _windowService.SetSlashSearchEnabled(ShowSearchShortcut);
        OnPropertyChanged(nameof(SearchShortcutHint));
        OnPropertyChanged(nameof(Shortcuts));
        OnPropertyChanged(nameof(ShowSearchShortcut));
        OnPropertyChanged(nameof(DrawerShortcutHint));
        OnPropertyChanged(nameof(HudShortcutHint));
        OnPropertyChanged(nameof(WideShortcutHint));
        OnPropertyChanged(nameof(DrawerTooltip));
        OnPropertyChanged(nameof(HudTooltip));
        OnPropertyChanged(nameof(WideModeTooltip));
        OnPropertyChanged(nameof(TopmostTooltip));
        OnPropertyChanged(nameof(HudVisibilityTooltip));
        _applyingOptions = true;
        try { AnchorSide = side; }
        finally { _applyingOptions = false; }
        bool applyWindowDefaults = WindowSizes != sizes || Appearance != style || Options.IsWindows;
        bool wideBefore = IsWideLayout;
        Appearance = style;
        OnPropertyChanged(nameof(ShowTitleName));
        if (wideBefore != IsWideLayout) NotifyLayoutChanged();
        WindowSizes = sizes;
        foreach (var group in HudGroups) group.Compact = style.CompactHud;
        if (applyWindowDefaults) WindowDefaultsApplied?.Invoke();
        return null;
    }

    private static IEnumerable<NpcDealEntry> DealCards(IReadOnlyList<NpcDealEntry> all)
    {
        // 保留数据包的每个变体；选项相同的深潜/浅溅只占一张卡。
        foreach (var group in all.GroupBy(n => n.Category == "event" && n.Name is "深潜" or "浅溅" ? n.Name : n.Key))
        {
            var first = group.First();
            if (group.Count() == 1) { yield return first; continue; }
            // 深潜与浅溅获得和失去的数值并不相同（客户端配置：深潜 30/20，浅溅 10/5）。
            var (gain, loss) = first.Name == "浅溅" ? ("10", "5") : ("30", "20");
            yield return first with { WindowText = "斯小拉 · 六种组合", Benefit = $"力量、敏捷或智力中的一项增加 {gain}。",
                Penalty = $"另一项属性减少 {loss}。" };
        }
    }

    private void PersistPrefs()
    {
        if (!_canSavePrefs) return;
        try { _prefsStore.Save(CurrentPrefs()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"保存偏好失败：{e.Message}");
            OperationNotice = "未能保存偏好。当前选择仍然有效，请检查本机目录的写入权限或剩余空间。";
        }
    }

    public void RememberHudPosition(PixelPoint position) => PinnedHud.RememberPosition(position);

    private static string[] Tokenize(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        return query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private void OnRetryCaptureRequested()
    {
        if (_capture is not null) _capture.Retry();
        else OperationNotice = "当前没有可用的采集接收器，请先检查本机联动配置或端口占用。";
    }

    private void OnCaptureStatus(string status) => Dispatcher.UIThread.Post(() =>
    {
        if (!_disposed && _capture is not null)
        {
            RefreshCaptureStatus();
            Reports.CaptureChanged();
        }
    });

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _guideRequests.Dispose();
        Codex.PropertyChanged -= OnCodexPropertyChanged;
        Encounters.PropertyChanged -= OnEncountersPropertyChanged;
        Builds.ReferenceChanged -= OnReferenceChanged;
        Builds.ShelfOffersChanged -= OnBuildShelfOffersChanged;
        Builds.OpenWorkspaceRequested -= OpenBuildWorkspace;
        _journal.Changed -= OnJournalChanged;
        Options.RetryCaptureRequested -= OnRetryCaptureRequested;
        if (_capture is not null)
        {
            _capture.StatusChanged -= OnCaptureStatus;
            _capture.Dispose();
        }
        Reports.Dispose();
        Builds.Dispose();
        _journal.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _gsiFeed.SnapshotReceived -= OnGsiSnapshotReceived;
        _windowService.TogglePassThroughRequested -= OnTogglePassThroughRequested;
        _windowService.ToggleWideModeRequested -= OnToggleWideModeRequested;
        _windowService.ToggleFullScreenRequested -= OnToggleFullScreenRequested;
        _windowService.ToggleTopmostRequested -= OnToggleTopmostRequested;
        _windowService.ToggleHudVisibilityRequested -= OnToggleHudVisibilityRequested;
        _windowService.ScanShopShelfRequested -= OnScanShopShelfRequested;
        _shopShelfController.Dispose();
        _icons.Dispose();
    }
}
