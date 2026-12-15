using System.Collections.Immutable;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed record WorkshopHeroOption(HeroPoolProfile Hero, IImage? Portrait)
{
    public string Name => Hero.Name;
    public string InternalName => Hero.InternalName;
    public bool HasPortrait => Portrait != null;
    public override string ToString() => $"{Hero.Name} ({Hero.PrimaryAttr} · {Hero.AttackType})";
}

public sealed record WorkshopPipDisplay(string RarityKey, IBrush Brush);

public sealed record WorkshopSlotTile(
    int Index,
    string NumberLabel,
    bool IsActive,
    bool IsEmpty,
    string ItemKey,
    string ItemName,
    IImage? Icon,
    IReadOnlyList<WorkshopPipDisplay> Pips)
{
    public bool HasIcon => Icon is not null;
}

public sealed record WorkshopSocketRow(
    int Index,
    string NumberLabel,
    bool IsEmpty,
    bool IsTargeted,
    string AffixId,
    string Title,
    string TargetLabel,
    IImage? Icon,
    string RarityKey,
    string RarityLabel,
    IBrush AccentBrush,
    string PreviewText,
    string BoostBadge,
    int Tier,
    bool CanMoveUp,
    bool CanMoveDown,
    bool CanCopy,
    bool IsEldritch,
    bool AllowT1,
    bool AllowT2,
    bool AllowT3,
    bool AllowT4,
    bool AllowT5)
{
    public bool HasIcon => Icon is not null;
    public bool HasTarget => TargetLabel.Length > 0;
    public bool HasBoostBadge => BoostBadge.Length > 0;
    public bool IsT1 => Tier == 1;
    public bool IsT2 => Tier == 2;
    public bool IsT3 => Tier == 3;
    public bool IsT4 => Tier == 4;
    public bool IsT5 => Tier == 5;
    public string CmdT1 => $"{Index}:1";
    public string CmdT2 => $"{Index}:2";
    public string CmdT3 => $"{Index}:3";
    public string CmdT4 => $"{Index}:4";
    public string CmdT5 => $"{Index}:5";
}

public sealed record WorkshopGearLedgerRow(string Label, string SumText, bool Applied, IReadOnlyList<HeroStatSourceDisplay> Sources);

public sealed record WorkshopOverviewCarrierVm(int SlotIndex, string Label, IImage? Icon)
{
    public bool HasIcon => Icon is not null;
}

public sealed record WorkshopOverviewGroupVm(
    string Name,
    string CountLabel,
    IImage? Icon,
    IReadOnlyList<BuildOverviewTotal> Totals,
    IReadOnlyList<WorkshopOverviewCarrierVm> Carriers,
    IReadOnlyList<BuildOverviewRow> Rows)
{
    public bool HasIcon => Icon is not null;
    public bool HasTotals => Totals.Count > 0;
    public bool HasCarriers => Carriers.Count > 0;
}

public sealed record WorkshopAffixChoice(
    string Id,
    string Name,
    string TargetLabel,
    string PreviewText,
    string TagText,
    IImage? Icon)
{
    public bool HasIcon => Icon is not null;
    public bool HasTarget => TargetLabel.Length > 0;
    public bool HasTag => TagText.Length > 0;
}

public sealed record WorkshopEquipChoice(
    string Key,
    string Name,
    string CostText,
    string KindTag,
    string StatPreview,
    IImage? Icon)
{
    public bool HasIcon => Icon is not null;
    public bool HasStatPreview => StatPreview.Length > 0;
}

public sealed partial class BuildWorkshopViewModel : ObservableObject, IDisposable
{
    private static readonly IBrush BrushCommon = new SolidColorBrush(Color.Parse("#9aa7b4"));
    private static readonly IBrush BrushUncommon = new SolidColorBrush(Color.Parse("#59c98a"));
    private static readonly IBrush BrushRare = new SolidColorBrush(Color.Parse("#5da8ff"));
    private static readonly IBrush BrushLegendary = new SolidColorBrush(Color.Parse("#f0c48b"));
    private static readonly IBrush BrushAncient = new SolidColorBrush(Color.Parse("#ff8f3d"));
    private static readonly IBrush BrushEldritch = new SolidColorBrush(Color.Parse("#d17bff"));
    private static readonly IBrush BrushEmptyPip = new SolidColorBrush(Color.Parse("#2c3c4c"));

    private readonly OverlayDataPack _pack;
    private readonly ActivityCatalog _catalog;
    private readonly IIconCatalog? _icons;
    private readonly Dictionary<string, EquipmentEntry> _equipByKey;
    private readonly Dictionary<string, WebAffixEntry> _affixById;
    private readonly Func<HeroPoolProfile, BuildLoadout, string?, string?, bool, BuildPlan?> _saveCallback;
    private readonly Action<string, bool> _feedbackCallback;

    private BuildSlotConfig?[] _slots = new BuildSlotConfig?[BuildWorkshopCalculator.MaxBuildSlots];
    private int _activeSlot;
    private int? _targetSocket;
    private string? _linkedPlanId;
    private int _paletteLimit = 36;
    private int _equipLimit = 36;
    private DecodedBuildShare? _decodedImport;
    private BuildImageDocument? _shareDocument;
    private bool _suppressRecalc;

    public IReadOnlyList<WorkshopHeroOption> WorkshopHeroes { get; }

    [ObservableProperty] private bool _isWideLayout;
    [ObservableProperty] private WorkshopHeroOption _selectedHero;
    [ObservableProperty] private int _heroLevel = 1;
    [ObservableProperty] private string _planName = "";
    [ObservableProperty] private string _compactPane = "sockets"; // sockets | tooltip | library
    [ObservableProperty] private bool _showTotalsPane;
    [ObservableProperty] private string _libraryMode = "equip";
    [ObservableProperty] private string _affixTab = "item_socket"; // item_socket | hero_skill | souvenir_affix | event | eldritch
    [ObservableProperty] private int _paletteTier = 4;
    [ObservableProperty] private string _paletteQuery = "";
    [ObservableProperty] private string _equipTab = "hero_shop";
    [ObservableProperty] private string _equipQuery = "";
    [ObservableProperty] private bool _isGearLedgerOpen;
    [ObservableProperty] private bool _isStatSheetOpen;

    // Hero HUD computed displays
    [ObservableProperty] private IImage? _heroPortrait;
    [ObservableProperty] private string _heroMetaText = "";
    [ObservableProperty] private string _totalGoldText = "0 金";
    [ObservableProperty] private string _budgetEstimate = "";
    [ObservableProperty] private string _equippedCountText = "0 / 6";
    [ObservableProperty] private string _hpText = "0";
    [ObservableProperty] private string _hpRegenText = "+0/秒";
    [ObservableProperty] private string _mpText = "0";
    [ObservableProperty] private string _mpRegenText = "+0/秒";
    [ObservableProperty] private string _strText = "0";
    [ObservableProperty] private string _strGainText = "+0/级";
    [ObservableProperty] private bool _isStrPrimary;
    [ObservableProperty] private string _agiText = "0";
    [ObservableProperty] private string _agiGainText = "+0/级";
    [ObservableProperty] private bool _isAgiPrimary;
    [ObservableProperty] private string _intText = "0";
    [ObservableProperty] private string _intGainText = "+0/级";
    [ObservableProperty] private bool _isIntPrimary;
    [ObservableProperty] private string _attackText = "0–0";
    [ObservableProperty] private string _armorText = "0";
    [ObservableProperty] private string _speedText = "100";
    [ObservableProperty] private string _moveText = "300";
    [ObservableProperty] private string _attackCadenceText = "";
    [ObservableProperty] private string _equipmentCdrSummary = "";
    [ObservableProperty] private IReadOnlyList<WorkshopGearLedgerRow> _gearLedgerRows = [];
    [ObservableProperty] private IReadOnlyList<HeroSheetGroupResult> _statSheetGroups = [];
    [ObservableProperty] private IReadOnlyList<GearOtherEffect> _otherEffects = [];

    // 6-slot & active slot
    [ObservableProperty] private IReadOnlyList<WorkshopSlotTile> _slotTiles = [];
    [ObservableProperty] private bool _hasActiveItem;
    [ObservableProperty] private string _activeSlotHeading = "";
    [ObservableProperty] private IImage? _activeItemIcon;
    [ObservableProperty] private string _activeItemCostText = "";
    [ObservableProperty] private string _activeBoostSummary = "";
    [ObservableProperty] private string _activeSocketSummary = "";
    [ObservableProperty] private IReadOnlyList<WorkshopSocketRow> _activeSockets = [];

    // Tooltip & 6-slot totals
    [ObservableProperty] private IReadOnlyList<LiveStatDisplay> _liveStats = [];
    [ObservableProperty] private IReadOnlyList<LiveAbilityDisplay> _liveAbilities = [];
    [ObservableProperty] private IReadOnlyList<WorkshopOverviewGroupVm> _skillGroups = [];
    [ObservableProperty] private IReadOnlyList<WorkshopOverviewGroupVm> _souvenirGroups = [];
    [ObservableProperty] private IReadOnlyList<WorkshopOverviewGroupVm> _otherGroups = [];
    [ObservableProperty] private IReadOnlyList<BuildEldritchSummary> _eldritchRows = [];

    // Picker lists
    [ObservableProperty] private IReadOnlyList<WorkshopAffixChoice> _paletteItems = [];
    [ObservableProperty] private bool _hasMorePaletteItems;
    [ObservableProperty] private IReadOnlyList<WorkshopEquipChoice> _equipItems = [];
    [ObservableProperty] private bool _hasMoreEquipItems;

    // Build Share overlay
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowEditor))] private bool _isShareOpen;
    [ObservableProperty] private string _shareTitle = "";
    [ObservableProperty] private string _shareSubtitle = "";
    [ObservableProperty] private IImage? _sharePortrait;
    [ObservableProperty] private string _shareLink = "";
    [ObservableProperty] private string _shareCode = "";
    [ObservableProperty] private bool _shareUseWebp = true;
    [ObservableProperty] private Bitmap? _sharePreviewBitmap;
    [ObservableProperty] private int _sharePageIndex;
    [ObservableProperty] private int _sharePageCount;
    [ObservableProperty] private string _shareStatus = "";

    // Build Import overlay
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowEditor))] private bool _isImportOpen;
    [ObservableProperty] private string _importInputText = "";
    [ObservableProperty] private string _importError = "";
    [ObservableProperty] private bool _hasImportPreview;
    [ObservableProperty] private string _importPreviewTitle = "";
    [ObservableProperty] private string _importPreviewSubtitle = "";
    [ObservableProperty] private IImage? _importPreviewPortrait;
    [ObservableProperty] private string _importRevisionNotice = "";
    [ObservableProperty] private IReadOnlyList<string> _importPreviewSlots = [];

    public bool IsCompactSockets => CompactPane == "sockets";
    public bool IsCompactTooltip => CompactPane == "tooltip";
    public bool IsCompactLibrary => CompactPane == "library";
    public bool ShowEditor => !IsShareOpen && !IsImportOpen;
    public bool ShowMainSection => IsWideLayout || !IsCompactLibrary;
    public bool ShowSocketsSection => IsWideLayout || IsCompactSockets;
    public int HeroColumns => IsWideLayout ? 7 : 3;
    public bool ShowCompactNav => !IsWideLayout && ShowWorkbench;
    public bool CompactEquip => IsCompactLibrary && IsEquipLibrary;
    public bool CompactSouvenir => IsCompactLibrary && IsSouvenirLibrary;
    public bool CompactAffix => IsCompactLibrary && IsAffixLibrary;
    public bool ShowTooltipSection => IsWideLayout || IsCompactTooltip;
    public bool ShowLibrarySection => IsWideLayout || IsCompactLibrary;
    public bool IsAffixLibrary => LibraryMode == "affix";
    public bool IsEquipLibrary => LibraryMode == "equip";
    public bool IsTabItemSocket => AffixTab == "item_socket";
    public bool IsTabHeroSkill => AffixTab == "hero_skill";
    public bool IsTabSouvenir => AffixTab == "souvenir_affix";
    public bool IsTabEvent => AffixTab == "event";
    public bool IsTabEldritch => AffixTab == "eldritch";
    public bool IsPaletteTier1 => PaletteTier == 1;
    public bool IsPaletteTier2 => PaletteTier == 2;
    public bool IsPaletteTier3 => PaletteTier == 3;
    public bool IsPaletteTier4 => PaletteTier == 4;
    public bool IsPaletteTier5 => PaletteTier == 5;
    public bool IsEquipHeroShop => EquipTab == "hero_shop";
    public bool IsEquipHeroAntique => EquipTab == "hero_antique";
    public bool IsEquipLto => EquipTab == "lto";
    public bool HasCdrSummary => EquipmentCdrSummary.Length > 0;
    public bool HasActiveBoostSummary => ActiveBoostSummary.Length > 0;
    public bool HasGearLedger => GearLedgerRows.Count > 0;
    public bool HasOtherEffects => OtherEffects.Count > 0;
    public bool HasSkillGroups => SkillGroups.Count > 0;
    public bool HasSouvenirGroups => SouvenirGroups.Count > 0;
    public bool HasOtherGroups => OtherGroups.Count > 0;
    public bool HasEldritchRows => EldritchRows.Count > 0;
    public bool HasAnyOverview => HasSkillGroups || HasSouvenirGroups || HasOtherGroups || HasEldritchRows;
    public bool NoPaletteItems => PaletteItems.Count == 0;
    public bool NoEquipItems => EquipItems.Count == 0;
    public bool HasShareStatus => ShareStatus.Length > 0;
    public bool HasMultipleSharePages => SharePageCount > 1;
    public string SharePageCaption => SharePageCount > 1 ? $"第 {SharePageIndex + 1} / {SharePageCount} 页" : "共 1 页";
    public bool HasImportError => ImportError.Length > 0;
    public bool HasImportRevisionNotice => ImportRevisionNotice.Length > 0;
    public string LevelBadgeText => $"{HeroLevel} 级";
    public string QuickSummaryText => $"{SelectedHero.Name} · {HeroLevel} 级 · {EquippedCountText} 格 · {TotalGoldText}";
    public string EquipDestination
    {
        get
        {
            int target = HasActiveItem ? Array.FindIndex(_slots, s => s is null) : _activeSlot;
            string add = target < 0 ? "已满" : $"装入第 {target + 1} 格";
            return $"{SelectedHero.Name} · {add}" + (HasActiveItem ? $" · 替换第 {_activeSlot + 1} 格" : "");
        }
    }
    public string AffixDestination
    {
        get
        {
            if (_slots[_activeSlot] is not { } slot) return "先在装备页选一件装备";
            int index = _targetSocket ?? slot.Sockets.IndexOf(null);
            return ActiveSlotHeading + (index >= 0 ? $" → 孔 {index + 1}" : $" · 默认 {slot.MaxSockets} 孔已满");
        }
    }

    internal byte[]? CurrentPreviewPng { get; private set; }

    public BuildWorkshopViewModel(
        OverlayDataPack pack,
        ActivityCatalog catalog,
        IIconCatalog? icons,
        Func<HeroPoolProfile, BuildLoadout, string?, string?, bool, BuildPlan?> saveCallback,
        Action<string, bool> feedbackCallback, HeroPoolProfile? mainHero = null,
        Func<IReadOnlyDictionary<string,int>>? readBlessings = null, Action<string>? selectInitialHero = null)
    {
        _pack = pack;
        _catalog = catalog;
        _icons = icons;
        _saveCallback = saveCallback;
        _feedbackCallback = feedbackCallback;
        _readBlessings = readBlessings;
        _selectInitialHero = selectInitialHero;
        _souvenirs = (pack.Souvenirs ?? []).ToDictionary(s => s.Id);
        _equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        _affixById = (pack.WebAffixes ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);

        WorkshopHeroes = pack.Heroes
            .Select(h => new WorkshopHeroOption(h, icons?.GetIcon(h.IconKey)))
            .ToArray();

        _selectedHero = WorkshopHeroes.FirstOrDefault(h => h.Hero == mainHero) ?? WorkshopHeroes[0];
        _pool = new(pack, _selectedHero.Hero);
        HasWorkshopHero = mainHero != null;
        RecalculateAll();
    }

    public BuildLoadout CurrentLoadout =>
        new(Math.Clamp(HeroLevel, 1, BuildWorkshopCalculator.MaxHeroLevel), [.. _slots],
            HasSouvenirs ? [.. _selectedIds] : null, _treeMode, _treeDepths);

    internal BuildReportOrigin? SourceOrigin { get; private set; }
    public bool HasSourceReport => SourceOrigin is not null;
    internal byte[] PackWithSource()=>WebsitePublicationCodec.ExportPlan(CurrentSharePlan());
    internal BuildPlan CurrentSharePlan()
    {
        var goals=BuildShareCodec.DeriveGoalsFromLoadout(_pack,_catalog,CurrentLoadout);
        if(goals.IsDefaultOrEmpty)throw new InvalidOperationException("请先添加装备或纪念品。");
        return new BuildPlan(Guid.NewGuid().ToString("N"),1,string.IsNullOrWhiteSpace(PlanName)?SelectedHero.Name:PlanName,
            SelectedHero.Hero.InternalName,goals,CurrentLoadout,SourceOrigin,BuildShareCodec.CurrentRevision(_pack));
    }
    public void LoadFromPlan(BuildPlan plan)
    {
        var specific = _pack.Heroes.FirstOrDefault(h => h.InternalName == plan.HeroKey);
        if (specific is null && !HasWorkshopHero)
        {
            _pendingGeneric = plan;
            _feedbackCallback("请先选择模拟配装的英雄。", false);
            return;
        }
        var hero = specific ?? SelectedHero.Hero;
        var loadout = BuildShareCodec.BuildLoadoutFromPlan(_pack, plan);
        var projected = BuildShareCodec.DeriveGoalsFromLoadout(_pack, _catalog, loadout);
        bool sameGoals = specific != null && plan.Loadout is not null && projected.Length == plan.Goals.Length &&
            projected.Zip(plan.Goals).All(pair => pair.First.Kind == pair.Second.Kind &&
                pair.First.Quantity == pair.Second.Quantity && pair.First.MinLevel == pair.Second.MinLevel &&
                pair.First.CarrierKey == pair.Second.CarrierKey && pair.First.Keys.SequenceEqual(pair.Second.Keys));
        ApplyLoadoutInternal(hero, loadout, sameGoals ? plan.Name : plan.Name + " · 配装", sameGoals ? plan.Id : null);
        SourceOrigin=plan.Origin;
        if (!sameGoals) _feedbackCallback("已提取可模拟的配装。保存会新建方案，原有目标、替代项和优先级不变。", false);
    }

    public void LoadFromLoadout(HeroPoolProfile hero, BuildLoadout loadout, string? name = null, string? linkedPlanId = null,BuildReportOrigin? origin=null)
    {
        ApplyLoadoutInternal(hero, loadout, name ?? "", linkedPlanId);
        SourceOrigin=origin;
    }

    private void ApplyLoadoutInternal(HeroPoolProfile hero, BuildLoadout loadout, string name, string? linkedPlanId)
    {
        _suppressRecalc = true;
        SourceOrigin=null;
        try
        {
            SelectedHero = WorkshopHeroes.FirstOrDefault(h => h.Hero.InternalName == hero.InternalName) ?? WorkshopHeroes[0];
            _pendingGeneric = null;
            _shareAfterChoice = false;
            _drafts.Remove(SelectedHero.InternalName);
            HasWorkshopHero = true;
            ChoosingHero = ShowDetails = false;
            _selectedIds.Clear();
            _selectedIds.AddRange(loadout.SouvenirIds ?? []);
            _treeMode = loadout.TreeMode;
            _treeDepths = loadout.TreeDepths;
            EquipQuery = PaletteQuery = SouvenirQuery = "";
            ShowFlex = SelectedOnly = false;
            EquipTab = "hero_shop";
            AffixTab = "item_socket";
            LibraryMode = "equip";
            CompactPane = "sockets";
            HeroLevel = Math.Clamp(loadout.Level, 1, BuildWorkshopCalculator.MaxHeroLevel);
            PlanName = name;
            _linkedPlanId = linkedPlanId;
            _slots = new BuildSlotConfig?[BuildWorkshopCalculator.MaxBuildSlots];
            for (int i = 0; i < Math.Min(BuildWorkshopCalculator.MaxBuildSlots, loadout.Slots.Length); i++)
            {
                var sl = loadout.Slots[i];
                if (sl is null)
                {
                    _slots[i] = null;
                    continue;
                }
                int realSockets = BuildWorkshopCalculator.GetDefaultSocketCount(sl.ItemKey, _equipByKey);
                int targetCount = Math.Clamp(Math.Max(realSockets, sl.Sockets.Length), 1, BuildWorkshopCalculator.MaxItemSockets);
                if (sl.Sockets.Length < targetCount || sl.MaxSockets != targetCount)
                {
                    var list = sl.Sockets.ToList();
                    while (list.Count < targetCount) list.Add(null);
                    _slots[i] = new BuildSlotConfig(sl.ItemKey, targetCount, [.. list]);
                }
                else
                {
                    _slots[i] = sl;
                }
            }
            int firstFilled = Array.FindIndex(_slots, s => s is not null);
            _activeSlot = firstFilled >= 0 ? firstFilled : 0;
            _targetSocket = null;
        }
        finally
        {
            _suppressRecalc = false;
        }
        RecalculateAll();
    }

    partial void OnSelectedHeroChanged(WorkshopHeroOption value)
    {
        _pool = new(_pack, value.Hero);
        if (_suppressRecalc) return;
        _paletteLimit = 36;
        _equipLimit = 36;
        RecalculateAll();
    }

    partial void OnHeroLevelChanged(int value)
    {
        int clamped = Math.Clamp(value, 1, BuildWorkshopCalculator.MaxHeroLevel);
        if (clamped != value) { HeroLevel = clamped; return; }
        OnPropertyChanged(nameof(LevelBadgeText));
        if (!_suppressRecalc) RecalculateAll();
    }

    partial void OnIsWideLayoutChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowSaveBar));
        OnPropertyChanged(nameof(ShowCompactNav));
        OnPropertyChanged(nameof(HeroColumns));
        OnPropertyChanged(nameof(ShowLevelSlider));
        OnPropertyChanged(nameof(ShowMainSection));
        OnPropertyChanged(nameof(ShowSocketsSection));
        OnPropertyChanged(nameof(ShowTooltipSection));
        OnPropertyChanged(nameof(ShowLibrarySection));
    }

    partial void OnCompactPaneChanged(string value)
    {
        OnPropertyChanged(nameof(ShowSaveBar));
        NotifyLibraryTabs();
        OnPropertyChanged(nameof(ShowMainSection));
        OnPropertyChanged(nameof(IsCompactSockets));
        OnPropertyChanged(nameof(IsCompactTooltip));
        OnPropertyChanged(nameof(IsCompactLibrary));
        OnPropertyChanged(nameof(ShowSocketsSection));
        OnPropertyChanged(nameof(ShowTooltipSection));
        OnPropertyChanged(nameof(ShowLibrarySection));
    }

    partial void OnLibraryModeChanged(string value)
    {
        NotifyLibraryTabs();
        OnPropertyChanged(nameof(IsAffixLibrary));
        OnPropertyChanged(nameof(IsEquipLibrary));
        OnPropertyChanged(nameof(IsSouvenirLibrary));
    }

    private void NotifyLibraryTabs()
    {
        OnPropertyChanged(nameof(CompactEquip));
        OnPropertyChanged(nameof(CompactSouvenir));
        OnPropertyChanged(nameof(CompactAffix));
    }

    partial void OnAffixTabChanged(string value)
    {
        _paletteLimit = 36;
        foreach (var p in new[] { nameof(IsTabItemSocket), nameof(IsTabHeroSkill), nameof(IsTabSouvenir), nameof(IsTabEvent), nameof(IsTabEldritch) })
            OnPropertyChanged(p);
        RebuildPalette();
    }

    partial void OnPaletteTierChanged(int value)
    {
        foreach (var p in new[] { nameof(IsPaletteTier1), nameof(IsPaletteTier2), nameof(IsPaletteTier3), nameof(IsPaletteTier4), nameof(IsPaletteTier5) })
            OnPropertyChanged(p);
        RebuildPalette();
    }

    partial void OnPaletteQueryChanged(string value) { _paletteLimit = 36; RebuildPalette(); }

    partial void OnEquipTabChanged(string value)
    {
        _equipLimit = 36;
        foreach (var p in new[] { nameof(IsEquipHeroShop), nameof(IsEquipHeroAntique), nameof(IsEquipLto) })
            OnPropertyChanged(p);
        RebuildEquipPicker();
    }

    partial void OnEquipQueryChanged(string value) { _equipLimit = 36; RebuildEquipPicker(); }

    partial void OnShareStatusChanged(string value) => OnPropertyChanged(nameof(HasShareStatus));
    partial void OnImportErrorChanged(string value) => OnPropertyChanged(nameof(HasImportError));
    partial void OnImportInputTextChanged(string value)
    {
        _decodedImport = null;
        HasImportPreview = false;
        ImportRevisionNotice = ImportError = "";
    }
    partial void OnImportRevisionNoticeChanged(string value) => OnPropertyChanged(nameof(HasImportRevisionNotice));

    [RelayCommand] private void SetCompactPane(string pane) => CompactPane = pane;
    [RelayCommand] private void SetLibraryMode(string mode)
    {
        _feedbackCallback("", false);
        LibraryMode = mode;
        CompactPane = "library";
    }
    [RelayCommand] private void SetAffixTab(string tab) => AffixTab = tab;
    [RelayCommand] private void SetPaletteTier(string tierStr) { if (int.TryParse(tierStr, out int t)) PaletteTier = Math.Clamp(t, 1, BuildWorkshopCalculator.MaxAffixTier); }
    [RelayCommand] private void SetEquipTab(string tab) => EquipTab = tab;
    [RelayCommand] private void ToggleTotalsPane(string mode) => ShowTotalsPane = mode == "totals";
    [RelayCommand] private void ToggleGearLedger() => IsGearLedgerOpen = !IsGearLedgerOpen;
    [RelayCommand] private void ToggleStatSheet() => IsStatSheetOpen = !IsStatSheetOpen;
    [RelayCommand] private void StepLevel(string deltaStr) { if (int.TryParse(deltaStr, out int d)) HeroLevel = Math.Clamp(HeroLevel + d, 1, BuildWorkshopCalculator.MaxHeroLevel); }
    [RelayCommand] private void ShowMorePalette() { _paletteLimit += 36; RebuildPalette(); }
    [RelayCommand] private void ShowMoreEquip() { _equipLimit += 36; RebuildEquipPicker(); }

    [RelayCommand]
    public void SelectSlot(int idx)
    {
        if (idx is < 0 or >= BuildWorkshopCalculator.MaxBuildSlots) return;
        _activeSlot = idx;
        _targetSocket = null;
        ShowTotalsPane = false;
        if (_slots[idx] is null)
        {
            LibraryMode = "equip";
            CompactPane = "library";
        }
        else
        {
            CompactPane = "sockets";
        }
        RecalculateAll();
    }

    [RelayCommand]
    public void RemoveSlot(int idx)
    {
        if (idx is < 0 or >= BuildWorkshopCalculator.MaxBuildSlots) return;
        _slots[idx] = null;
        if (_activeSlot == idx)
        {
            int nextFilled = Array.FindIndex(_slots, s => s is not null);
            _activeSlot = nextFilled >= 0 ? nextFilled : idx;
            _targetSocket = null;
        }
        RecalculateAll();
    }

    [RelayCommand]
    public void EquipItem(string? itemKey) => EquipItemCore(itemKey, replaceCurrent: false);

    [RelayCommand]
    public void ReplaceActiveItem(string? itemKey) => EquipItemCore(itemKey, replaceCurrent: true);

    private void EquipItemCore(string? itemKey, bool replaceCurrent)
    {
        if (!HasWorkshopHero || string.IsNullOrEmpty(itemKey) || !_equipByKey.TryGetValue(itemKey, out var eq) || !_pool.CanEquip(eq))
        { _feedbackCallback("该装备不在当前英雄的可选池内。", true); return; }

        int realSockets = BuildWorkshopCalculator.GetDefaultSocketCount(itemKey, _equipByKey);
        BuildSlotConfig NewSlot(string key) => new(key, realSockets, [.. new BuildSocketEntry?[realSockets]]);

        if (replaceCurrent)
        {
            var existing = _slots[_activeSlot];
            int dropped = 0;
            if (existing is not null)
            {
                if (existing.Sockets.Length > realSockets)
                    dropped = existing.Sockets.Skip(realSockets).Count(s => s is not null);
                var nextSockets = new BuildSocketEntry?[realSockets];
                for (int i = 0; i < Math.Min(realSockets, existing.Sockets.Length); i++)
                    nextSockets[i] = existing.Sockets[i];
                _slots[_activeSlot] = new BuildSlotConfig(itemKey, realSockets, [.. nextSockets]);
            }
            else
            {
                _slots[_activeSlot] = NewSlot(itemKey);
            }
            ShowTotalsPane = false;
            _targetSocket = null;
            if (!IsWideLayout) LibraryMode = "affix";
            CompactPane = "sockets";
            _feedbackCallback(dropped > 0 ? $"新装备默认 {realSockets} 孔，超出孔位的 {dropped} 枚强化已自动卸下。" : "", false);
            RecalculateAll();
            return;
        }

        int emptyIdx = _slots[_activeSlot] is null ? _activeSlot : Array.FindIndex(_slots, s => s is null);
        if (emptyIdx < 0)
        {
            _feedbackCallback("装备栏已满（6/6），可先移除装备或点击“替换”。", true);
            return;
        }

        _slots[emptyIdx] = NewSlot(itemKey);
        _activeSlot = emptyIdx;
        _targetSocket = 0;
        if (!IsWideLayout) LibraryMode = "affix";
        ShowTotalsPane = false;
        CompactPane = "sockets";
        _feedbackCallback("", false);
        RecalculateAll();
    }

    [RelayCommand]
    public void TargetSocket(int idx)
    {
        var sl = _slots[_activeSlot];
        if (sl is null || idx < 0 || idx >= sl.Sockets.Length) return;
        _targetSocket = idx;
        LibraryMode = "affix";
        if (_targetSocket.HasValue && !IsWideLayout) CompactPane = "library";
        RecalculateAll();
    }

    [RelayCommand]
    public void SocketAffix(string? affixId)
    {
        var sl = _slots[_activeSlot];
        if (sl is null)
        {
            _feedbackCallback("请先为当前槽位装备一件物品。", true);
            return;
        }
        if (string.IsNullOrEmpty(affixId) || !_affixById.TryGetValue(affixId, out var item)) return;
        if (!_pool.CanSocket(item)) { _feedbackCallback("该强化不在当前英雄的可选池内。", true); return; }
        int effTier = BuildWorkshopCalculator.NormalizeTier(item, PaletteTier);

        var list = sl.Sockets.ToList();
        int targetIdx;
        if (_targetSocket is { } ts && ts >= 0 && ts < list.Count)
        {
            targetIdx = ts;
        }
        else
        {
            targetIdx = list.FindIndex(s => s is null);
        }

        if (targetIdx < 0)
        {
            _feedbackCallback($"当前装备的 {sl.MaxSockets} 个默认镶孔已满，请先卸下或替换已有词条。", true);
            return;
        }

        list[targetIdx] = new BuildSocketEntry(affixId, effTier);
        _slots[_activeSlot] = new BuildSlotConfig(sl.ItemKey, sl.MaxSockets, [.. list]);
        int nextEmpty = list.FindIndex(s => s is null);
        _targetSocket = nextEmpty >= 0 ? nextEmpty : null;
        if (nextEmpty < 0 || IsWideLayout) CompactPane = "sockets";
        _feedbackCallback("", false);
        RecalculateAll();
    }

    [RelayCommand]
    public void SetSocketTier(string? param)
    {
        if (string.IsNullOrEmpty(param)) return;
        string[] parts = param.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int idx) || !int.TryParse(parts[1], out int tier)) return;
        var sl = _slots[_activeSlot];
        if (sl is null || idx < 0 || idx >= sl.Sockets.Length || sl.Sockets[idx] is not { } sock) return;
        if (!_affixById.TryGetValue(sock.AffixId, out var affix) || !_pool.CanSocket(affix)) return;
        if (!BuildWorkshopCalculator.IsTierAllowed(affix, tier)) return;
        var list = sl.Sockets.ToList();
        list[idx] = sock with { Tier = tier };
        _slots[_activeSlot] = sl with { Sockets = [.. list] };
        RecalculateAll();
    }

    [RelayCommand]
    public void MoveSocketUp(int idx) => SwapSocket(idx, idx - 1);

    [RelayCommand]
    public void MoveSocketDown(int idx) => SwapSocket(idx, idx + 1);

    private void SwapSocket(int from, int to)
    {
        var sl = _slots[_activeSlot];
        if (sl is null || from < 0 || to < 0 || from >= sl.Sockets.Length || to >= sl.Sockets.Length || from == to) return;
        var list = sl.Sockets.ToList();
        (list[from], list[to]) = (list[to], list[from]);
        _slots[_activeSlot] = sl with { Sockets = [.. list] };
        RecalculateAll();
    }

    [RelayCommand]
    public void CopySocket(int idx)
    {
        var sl = _slots[_activeSlot];
        if (sl is null || idx < 0 || idx >= sl.Sockets.Length || sl.Sockets[idx] is not { } sock) return;
        if (!_affixById.TryGetValue(sock.AffixId, out var affix) || !_pool.CanSocket(affix)) return;
        var list = sl.Sockets.ToList();
        int empty = list.FindIndex(s => s is null);
        if (empty < 0)
        {
            _feedbackCallback($"当前装备的 {sl.MaxSockets} 个默认镶孔已满。", true);
            return;
        }
        list[empty] = sock;
        _slots[_activeSlot] = new BuildSlotConfig(sl.ItemKey, sl.MaxSockets, [.. list]);
        RecalculateAll();
    }

    [RelayCommand]
    public void ClearSocket(int idx)
    {
        var sl = _slots[_activeSlot];
        if (sl is null || idx < 0 || idx >= sl.Sockets.Length) return;
        var list = sl.Sockets.ToList();
        list[idx] = null;
        _slots[_activeSlot] = sl with { Sockets = [.. list] };
        _targetSocket = idx;
        RecalculateAll();
    }

    [RelayCommand]
    public void LoadShowcase()
    {
        var (hero, loadout) = BuildWorkshopCalculator.CreateDefaultShowcase(_pack);
        ApplyLoadoutInternal(hero, loadout, "", null);
        _feedbackCallback("已载入示例：两枚物品基础属性强化，由第三孔的强化增幅同时加成。", false);
    }

    [RelayCommand]
    public void ClearWorkshop()
    {
        ApplyLoadoutInternal(SelectedHero.Hero, new(1, [null, null, null, null, null, null]), "", null);
        _feedbackCallback("已清空当前草稿。", false);
    }

    [RelayCommand]
    public void SaveWorkshopPlan() => SaveCurrent(false);

    [RelayCommand]
    public void SaveAndUseWorkshopPlan() => SaveCurrent(true);

    private void SaveCurrent(bool useImmediately)
    {
        if (_saveCallback(SelectedHero.Hero, CurrentLoadout, PlanName, _linkedPlanId, useImmediately) is { } saved)
        {
            _linkedPlanId = saved.Id;
            PlanName = saved.Name;
        }
    }

    // ==================== BUILD SHARE ====================

    [RelayCommand]
    public void OpenShare()
    {
        OnPropertyChanged(nameof(HasSourceReport));
        var loadout = CurrentLoadout;
        var totals = BuildWorkshopCalculator.ComputeBuildTotals(_pack, SelectedHero.Hero, loadout);
        ShareTitle = string.IsNullOrWhiteSpace(PlanName) ? SelectedHero.Name : $"{SelectedHero.Name} · {PlanName.Trim()}";
        ShareSubtitle = $"{loadout.Level} 级 · {SelectedHero.Hero.PrimaryAttr} · {SelectedHero.Hero.AttackType} · {totals.TotalGold:N0} 金";
        SharePortrait = SelectedHero.Portrait;
        ShareCode = BuildShareCodec.PackBuildCode(_pack, SelectedHero.Hero, loadout);
        ShareLink = BuildShareCodec.PackBuildLink(_pack, SelectedHero.Hero, loadout);
        ShareStatus = "";
        IsImportOpen = false;
        IsShareOpen = true;
        RefreshSharePreview();
    }

    public void OpenShareForPlan(BuildPlan plan)
    {
        LoadFromPlan(plan);
        if (_pendingGeneric != null) { _shareAfterChoice = true; return; }
        OpenShare();
    }

    internal void CancelPendingPlan()
    {
        _pendingGeneric = null;
        _shareAfterChoice = false;
    }

    [RelayCommand]
    public void CloseShare()
    {
        IsShareOpen = false;
        DisposeShareResources();
    }

    [RelayCommand]
    private void PrevSharePage()
    {
        if (SharePageIndex > 0) { SharePageIndex--; RenderCurrentSharePage(); }
    }

    [RelayCommand]
    private void NextSharePage()
    {
        if (SharePageIndex + 1 < SharePageCount) { SharePageIndex++; RenderCurrentSharePage(); }
    }

    private void RefreshSharePreview()
    {
        DisposeShareResources();
        _shareDocument = CreateShareDocument();
        SharePageCount = _shareDocument.PageCount;
        SharePageIndex = 0;
        OnPropertyChanged(nameof(HasMultipleSharePages));
        OnPropertyChanged(nameof(SharePageCaption));
        RenderCurrentSharePage();
    }

    private void RenderCurrentSharePage()
    {
        SharePreviewBitmap?.Dispose();
        SharePreviewBitmap = null;
        if (_shareDocument is null || _shareDocument.PageCount == 0) return;
        byte[] bytes = _shareDocument.Render(SharePageIndex, webp: false);
        CurrentPreviewPng = bytes;
        using var ms = new MemoryStream(bytes, writable: false);
        SharePreviewBitmap = new Bitmap(ms);
        OnPropertyChanged(nameof(SharePageCaption));
    }

    public byte[]? RenderCurrentShareImage(bool? overrideWebp = null)
    {
        if (_shareDocument is null) return null;
        return _shareDocument.Render(SharePageIndex, overrideWebp ?? ShareUseWebp);
    }
    internal BuildImageDocument CreateShareDocument() => new(_pack, _icons, SelectedHero.Hero, CurrentLoadout, PlanName);

    // ==================== BUILD IMPORT ====================

    [RelayCommand]
    public void OpenImport()
    {
        if (IsShareOpen) CloseShare();
        ImportError = "";
        HasImportPreview = false;
        _decodedImport = null;
        IsImportOpen = true;
    }

    [RelayCommand]
    public void CloseImport()
    {
        IsImportOpen = false;
        ImportError = "";
        HasImportPreview = false;
        _decodedImport = null;
    }

    [RelayCommand]
    public void ParseImport()
    {
        ImportError = "";
        HasImportPreview = false;
        _decodedImport = null;

        if (!BuildShareCodec.TryUnpackBuildLink(ImportInputText, _pack, out var decoded, out string err) || decoded is null)
        {
            ImportError = err;
            return;
        }

        _decodedImport = decoded;
        var totals = BuildWorkshopCalculator.ComputeBuildTotals(_pack, decoded.Hero, decoded.Loadout);
        int eqCount = decoded.Loadout.Slots.Count(s => s is not null);
        ImportPreviewTitle = $"{decoded.Hero.Name} · {decoded.Loadout.Level} 级";
        ImportPreviewSubtitle = $"{decoded.Hero.PrimaryAttr} · {decoded.Hero.AttackType} · {eqCount} / 6 格 · {totals.TotalGold:N0} 金";
        ImportPreviewPortrait = _icons?.GetIcon(decoded.Hero.IconKey);
        ImportRevisionNotice = decoded.RevisionMismatch
            ? $"此方案来自其他图鉴版本（{decoded.Revision}），面板将按当前版本计算。"
            : "";

        var lines = new List<string>();
        for (int i = 0; i < decoded.Loadout.Slots.Length; i++)
        {
            var sl = decoded.Loadout.Slots[i];
            if (sl is null || !_equipByKey.TryGetValue(sl.ItemKey, out var eq)) continue;
            var calc = BuildWorkshopCalculator.ComputeSlotCalc(sl, _affixById);
            var affNames = sl.Sockets.Select((s, index) =>
                {
                    if (s is null || !_affixById.TryGetValue(s.AffixId, out var wa)) return null;
                    string n = string.IsNullOrEmpty(wa.Target) ? wa.Name : $"{wa.Target}·{wa.Name}";
                    string effect = wa.Category == "item_socket"
                        ? " " + BuildWorkshopCalculator.FormatAffixPreview(wa, s.Tier, calc.SocketDetails[index].AmpMult) : "";
                    return $"{n}（{BuildWorkshopCalculator.GetRarity(wa, s.Tier).Label}）{effect}";
                }).Where(s => s != null);
            string tail = string.Join("、", affNames);
            lines.Add($"槽 {i + 1} · {eq.Name}{(tail.Length > 0 ? " — " + tail : "（空孔）")}");
        }
        if (lines.Count == 0) lines.Add("（空装备栏）");
        if (_decodedImport.Loadout.SouvenirIds is { } ids)
            lines.Add("纪念品：" + string.Join("、", ids.Select(id => Describe(id).Name)));
        if (_decodedImport.Loadout.TreeMode is { } tree)
            lines.Add($"永久升级：{(tree == "full" ? "满级" : "方案进度快照")} · {totals.BlessingCount} 项，共 {totals.BlessingPoints} 点");
        ImportPreviewSlots = lines;
        HasImportPreview = true;
    }

    [RelayCommand]
    public void ApplyImportedToWorkshop()
    {
        if (_decodedImport is null) return;
        ApplyLoadoutInternal(_decodedImport.Hero, _decodedImport.Loadout, $"{_decodedImport.Hero.Name} 分享方案", null);
        IsImportOpen = false;
        _decodedImport = null;
        _feedbackCallback("已载入配装，尚未保存。", false);
    }

    [RelayCommand]
    public void SaveImportedToLibrary()
    {
        if (_decodedImport is null) return;
        var decoded = _decodedImport;
        var previousOrigin=SourceOrigin;
        try
        {
            SourceOrigin=null;
            if (_saveCallback(decoded.Hero, decoded.Loadout, $"{decoded.Hero.Name} 分享方案", null, false) is not null)
                CloseImport();
        }
        finally { SourceOrigin=previousOrigin; }
    }

    // ==================== RECALCULATE ====================

    private string EstimateBudget(BuildLoadout loadout, int equipmentCost)
    {
        var slots = loadout.Slots.OfType<BuildSlotConfig>().ToArray();
        if (slots.Length == 0) return "先选一件装备，即可按图鉴价格和默认孔数估算。";
        if (slots.Any(s => !_equipByKey.TryGetValue(s.ItemKey, out var item) || item.Cost <= 0 || item.UsesReferencePrice()))
            return "配装含无确定购买价的物品，暂不能估算总额。";
        bool needsScepter = !slots.Any(s => s.ItemKey == BuildAdvisor.Scepter) &&
            slots.SelectMany(s => s.Sockets).OfType<BuildSocketEntry>().Any(s =>
                _affixById.GetValueOrDefault(s.AffixId)?.ActivityKeys?.Any(k => _catalog.Find(k)?.Pool == "Scepter") == true);
        int unlock = 0;
        if (needsScepter)
        {
            if (!_equipByKey.TryGetValue(BuildAdvisor.Scepter, out var scepter) || scepter.Cost <= 0)
                return "配装含神杖词条，但图鉴缺少神杖购买价。";
            unlock = scepter.Cost;
        }
        return MidwayMechanicsCalculator.EvaluateFullAugmentFeasibility(equipmentCost, slots.Sum(s => s.MaxSockets),
            includeShard: !slots.Any(s => s.ItemKey == BuildAdvisor.Shard), additionalUnlockCost: unlock).SummaryText;
    }

    private void RecalculateAll()
    {
        var hero = SelectedHero.Hero;
        var loadout = CurrentLoadout;
        var totals = BuildWorkshopCalculator.ComputeBuildTotals(_pack, hero, loadout);
        var v = BuildWorkshopCalculator.ComputeHeroPanelValues(hero, loadout.Level, totals);
        var bs = hero.BaseStats;

        TreeLabel = loadout.TreeMode == null ? "不计入" :
            $"{(TreeFull ? "满级" : "进度快照")} · {totals.BlessingCount} 项 / {totals.BlessingPoints} 点";
        HeroPortrait = SelectedHero.Portrait;
        TotalGoldText = $"{totals.TotalGold:N0} 金";
        BudgetEstimate = EstimateBudget(loadout, totals.TotalGold);
        int eqCount = _slots.Count(s => s is not null);
        EquippedCountText = $"{eqCount} / 6";
        HeroMetaText = $"{hero.PrimaryAttr} · {hero.AttackType} · {TotalGoldText}";

        HpText = v.Hp.ToString("N0", CultureInfo.InvariantCulture);
        HpRegenText = $"+{BuildWorkshopCalculator.GearNumber(v.HpRegen)}/秒";
        MpText = v.Mp.ToString("N0", CultureInfo.InvariantCulture);
        MpRegenText = $"+{BuildWorkshopCalculator.GearNumber(v.MpRegen)}/秒";

        StrText = v.Str.ToString("0.###", CultureInfo.InvariantCulture);
        StrGainText = bs is not null ? $"+{BuildWorkshopCalculator.GearNumber(bs.StrGain)}/级" : "";
        IsStrPrimary = bs?.Primary is "str" or "all";

        AgiText = v.Agi.ToString("0.###", CultureInfo.InvariantCulture);
        AgiGainText = bs is not null ? $"+{BuildWorkshopCalculator.GearNumber(bs.AgiGain)}/级" : "";
        IsAgiPrimary = bs?.Primary is "agi" or "all";

        IntText = v.Int.ToString("0.###", CultureInfo.InvariantCulture);
        IntGainText = bs is not null ? $"+{BuildWorkshopCalculator.GearNumber(bs.IntGain)}/级" : "";
        IsIntPrimary = bs?.Primary is "int" or "all";

        AttackText = v.AttackText;
        ArmorText = BuildWorkshopCalculator.GearNumber(v.Armor);
        SpeedText = v.Speed.ToString(CultureInfo.InvariantCulture);
        MoveText = v.Move.ToString(CultureInfo.InvariantCulture);
        AttackCadenceText = $"{v.AttackRate:0.00} 次/秒 · {v.Interval:0.00} 秒/次";
        EquipmentCdrSummary = totals.EquipmentCdrSummary;

        GearLedgerRows = totals.OrderedStatTotals.Select(e =>
        {
            string unit = e.IsPct ? "%" : "";
            string sumText = e.Applied ? BuildWorkshopCalculator.SignedGear(e.Sum, unit) : "未计入";
            var srcs = e.Sources.Select(s => new HeroStatSourceDisplay(BuildWorkshopCalculator.FormatSourceLine(s, e, false), !string.IsNullOrEmpty(s.Reason))).ToArray();
            return new WorkshopGearLedgerRow(e.Label, sumText, e.Applied, srcs);
        }).ToArray();

        StatSheetGroups = BuildWorkshopCalculator.BuildHeroDetailSheet(hero, loadout.Level, totals);
        OtherEffects = totals.OtherEffects;

        // 6-slot tiles
        var tiles = new WorkshopSlotTile[BuildWorkshopCalculator.MaxBuildSlots];
        for (int i = 0; i < BuildWorkshopCalculator.MaxBuildSlots; i++)
        {
            var sl = _slots[i];
            if (sl is null || !_equipByKey.TryGetValue(sl.ItemKey, out var eq))
            {
                tiles[i] = new WorkshopSlotTile(i, $"{i + 1}", i == _activeSlot, true, "", "空槽", null, []);
                continue;
            }
            var pips = new List<WorkshopPipDisplay>(sl.Sockets.Length);
            foreach (var sock in sl.Sockets)
            {
                if (sock is null)
                {
                    pips.Add(new("empty", BrushEmptyPip));
                }
                else
                {
                    var rar = BuildWorkshopCalculator.GetRarity(_affixById.GetValueOrDefault(sock.AffixId), sock.Tier);
                    pips.Add(new(rar.Key, RarityBrush(rar.Key)));
                }
            }
            tiles[i] = new WorkshopSlotTile(i, $"{i + 1}", i == _activeSlot, false, eq.Key, eq.Name, _icons?.GetIcon(eq.IconKey), pips);
        }
        SlotTiles = tiles;

        // Active slot editor + live tooltip
        var active = _slots[_activeSlot];
        if (active is not null && _equipByKey.TryGetValue(active.ItemKey, out var activeEq))
        {
            HasActiveItem = true;
            ActiveSlotHeading = $"槽位 {_activeSlot + 1} · {activeEq.Name}";
            ActiveItemIcon = _icons?.GetIcon(activeEq.IconKey);
            ActiveItemCostText = activeEq.FormatCost();

            var calc = BuildWorkshopCalculator.ComputeSlotCalc(active, _affixById);
            var boostParts = new List<string>();
            if (calc.TotalStatPct > 0) boostParts.Add($"属性/被动 +{BuildWorkshopCalculator.GearNumber(calc.TotalStatPct)}%");
            if (calc.TotalActivePct > 0) boostParts.Add($"主动 +{BuildWorkshopCalculator.GearNumber(calc.TotalActivePct)}%");
            if (calc.ExtraCharges > 0) boostParts.Add($"额外充能 +{calc.ExtraCharges}");
            ActiveBoostSummary = string.Join(" · ", boostParts);

            int filledCount = active.Sockets.Count(s => s is not null);
            ActiveSocketSummary = $"默认 {active.MaxSockets} 孔（已镶 {filledCount} / {active.MaxSockets}）";

            var sockRows = new List<WorkshopSocketRow>(active.Sockets.Length);
            for (int k = 0; k < active.Sockets.Length; k++)
            {
                var sock = active.Sockets[k];
                if (sock is null || !_affixById.TryGetValue(sock.AffixId, out var wa))
                {
                    sockRows.Add(new WorkshopSocketRow(k, $"孔 {k + 1}", true, _targetSocket == k, "", "空镶孔（点击锁定后选择词条装入）",
                        "", null, "empty", "空孔", BrushEmptyPip, "", "", 0, false, false, false, false, false, false, false, false, false));
                    continue;
                }
                var det = k < calc.SocketDetails.Count ? calc.SocketDetails[k] : new SocketCalcDetail(0, 1, false, 0, 0);
                var rar = BuildWorkshopCalculator.GetRarity(wa, sock.Tier);
                string preview = BuildWorkshopCalculator.FormatAffixPreview(wa, sock.Tier, det.AmpMult);
                string boostBadge = det.Boosted ? $"+{Math.Round(det.AmpPct):0}% 增幅" : "";
                bool isEld = string.Equals(wa.Category, "eldritch", StringComparison.Ordinal);
                sockRows.Add(new WorkshopSocketRow(
                    k, $"孔 {k + 1}", false, _targetSocket == k, wa.Id, wa.Name, wa.Target ?? "",
                    _icons?.GetIcon(wa.IconKey), rar.Key, rar.Label, RarityBrush(rar.Key), preview, boostBadge, sock.Tier,
                    k > 0, k + 1 < active.Sockets.Length,
                    active.Sockets.Any(x => x is null),
                    isEld,
                    BuildWorkshopCalculator.IsTierAllowed(wa, 1),
                    BuildWorkshopCalculator.IsTierAllowed(wa, 2),
                    BuildWorkshopCalculator.IsTierAllowed(wa, 3),
                    BuildWorkshopCalculator.IsTierAllowed(wa, 4),
                    BuildWorkshopCalculator.IsTierAllowed(wa, 5)));
            }
            ActiveSockets = sockRows;
            LiveStats = BuildWorkshopCalculator.BuildLiveStats(activeEq, calc);
            LiveAbilities = BuildWorkshopCalculator.BuildLiveAbilities(activeEq, calc);
        }
        else
        {
            HasActiveItem = false;
            ActiveSlotHeading = $"槽位 {_activeSlot + 1} · 空槽";
            ActiveItemIcon = null;
            ActiveItemCostText = "";
            ActiveBoostSummary = "";
            ActiveSocketSummary = "";
            ActiveSockets = [];
            LiveStats = [];
            LiveAbilities = [];
        }

        // 6-slot totals overview groups
        WorkshopOverviewGroupVm MapGroup(BuildOverviewGroup g) => new(
            g.Name,
            $"{g.Rows.Count} 条",
            _icons?.GetIcon(g.IconKey),
            g.Totals,
            g.CarrierLinks.Select(c => new WorkshopOverviewCarrierVm(c.SlotIndex, $"槽{c.SlotIndex + 1} {c.Name}{(c.Count > 1 ? $" ×{c.Count}" : "")}", _icons?.GetIcon(c.IconKey))).ToArray(),
            g.Rows);

        SkillGroups = totals.SkillGroups.Select(MapGroup).ToArray();
        SouvenirGroups = totals.SouvenirGroups.Select(MapGroup).ToArray();
        OtherGroups = totals.OtherGroups.Select(MapGroup).ToArray();
        EldritchRows = totals.EldritchList;

        foreach (var p in new[] { nameof(HasCdrSummary), nameof(HasActiveBoostSummary), nameof(HasGearLedger), nameof(HasOtherEffects),
            nameof(HasSkillGroups), nameof(HasSouvenirGroups), nameof(HasOtherGroups), nameof(HasEldritchRows), nameof(HasAnyOverview), nameof(QuickSummaryText) })
            OnPropertyChanged(p);

        RebuildPalette();
        RebuildEquipPicker();
        OnPropertyChanged(nameof(EquipDestination));
        OnPropertyChanged(nameof(AffixDestination));
        RefreshSelections();
    }

    private void RebuildPalette()
    {
        if (_suppressRecalc) return;
        var pool = (_pack.WebAffixes ?? []).Where(a => a.Category == AffixTab && _pool.CanSocket(a));
        if (IsTabSouvenir && SelectedOnly) pool = pool.Where(a => a.RefSouvenirId != null && _selectedIds.Contains(a.RefSouvenirId));

        var tokens = PaletteQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length > 0)
        {
            pool = pool.Where(a => tokens.All(t =>
                a.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                (a.Target?.Contains(t, StringComparison.OrdinalIgnoreCase) == true) ||
                a.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                a.Description.Contains(t, StringComparison.OrdinalIgnoreCase)));
        }

        var matched = pool.Take(_paletteLimit + 1).ToArray();
        HasMorePaletteItems = matched.Length > _paletteLimit;
        PaletteItems = (HasMorePaletteItems ? matched[.._paletteLimit] : matched)
            .Select(a =>
            {
                int t = BuildWorkshopCalculator.NormalizeTier(a, PaletteTier);
                string preview = BuildWorkshopCalculator.FormatAffixPreview(a, t);
                string tag = a.DropDisabled ? "常规掉落已禁用" : a.Id == "is-3" ? "传说/远古" : a.Id == "is-5" ? "罕见起" : a.Id == "is-4" ? "相邻孔" : a.Category == "eldritch" ? "邪异" : "";
                return new WorkshopAffixChoice(a.Id, a.Name, a.Target ?? "", preview, tag, _icons?.GetIcon(a.IconKey));
            }).ToArray();
        OnPropertyChanged(nameof(NoPaletteItems));
    }

    private void RebuildEquipPicker()
    {
        if (_suppressRecalc) return;
        var hero = SelectedHero.Hero;
        var heroShopSet = new HashSet<string>(hero.ShopItems, StringComparer.Ordinal);
        var heroAntiqueSet = new HashSet<string>(hero.Antiques, StringComparer.Ordinal);
        foreach (var ex in hero.ExtraAntiques) heroAntiqueSet.Add(ex.Key);
        var heroLtoSet = new HashSet<string>(hero.LtoAntiques ?? [], StringComparer.Ordinal);

        var pool = _pack.Equipment.Where(e => _pool.CanEquip(e) && (EquipTab switch
        {
            "hero_shop" => heroShopSet.Contains(e.Key),
            "hero_antique" => heroAntiqueSet.Contains(e.Key) || heroLtoSet.Contains(e.Key),
            "lto" => e.IsLto,
            _ => false
        })).OrderByDescending(e => e.Key.StartsWith("item_dc_", StringComparison.Ordinal)).DistinctBy(e => e.Name);

        var tokens = EquipQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length > 0)
        {
            pool = pool.Where(e => tokens.All(t =>
                e.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.EnglishName.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)));
        }

        var matched = pool.OrderByDescending(e => e.Cost).ThenBy(e => e.Name, StringComparer.Ordinal).Take(_equipLimit + 1).ToArray();
        HasMoreEquipItems = matched.Length > _equipLimit;
        EquipItems = (HasMoreEquipItems ? matched[.._equipLimit] : matched)
            .Select(e =>
            {
                int defaultSockets = BuildWorkshopCalculator.GetDefaultSocketCount(e.Key, _equipByKey);
                string kindTag = (heroLtoSet.Contains(e.Key) ? "特惠合成" : hero.ExtraAntiques.FirstOrDefault(a => a.Key == e.Key)?.ViaLabel
                    ?? (IsEquipLto ? "通用特惠" : e.IsAntique ? "古董" : "商店")) + (defaultSockets > 0 ? $" · {defaultSockets}孔" : "");
                string statPrev = string.Join(" · ", e.Stats.Take(3).Select(s => $"{s.Label} {s.DisplayValue}"));
                return new WorkshopEquipChoice(e.Key, e.Name, e.FormatCost(), kindTag, statPrev, _icons?.GetIcon(e.IconKey));
            }).ToArray();
        OnPropertyChanged(nameof(NoEquipItems));
    }

    private static IBrush RarityBrush(string key) => key switch
    {
        "uncommon" => BrushUncommon,
        "rare" => BrushRare,
        "legendary" => BrushLegendary,
        "ancient" => BrushAncient,
        "eldritch" => BrushEldritch,
        "common" => BrushCommon,
        _ => BrushEmptyPip,
    };

    private void DisposeShareResources()
    {
        CurrentPreviewPng = null;
        SharePreviewBitmap?.Dispose();
        SharePreviewBitmap = null;
        _shareDocument?.Dispose();
        _shareDocument = null;
    }

    public void Dispose() => DisposeShareResources();
}
