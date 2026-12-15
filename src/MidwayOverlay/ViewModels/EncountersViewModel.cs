using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public enum EncounterViewMode
{
    Stages = 0,
    Bosses = 1,
    Bonus = 2,
    Intermission = 3,
    Route = 4,
}

public sealed partial class StageRoundFilterChip : ObservableObject
{
    public int Round { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool _isSelected;

    public StageRoundFilterChip(int round, string label, bool isSelected)
    {
        Round = round;
        Label = label;
        _isSelected = isSelected;
    }
}

public sealed partial class AscensionFilterChip : ObservableObject
{
    public int Level { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool _isSelected;

    public AscensionFilterChip(int level, string label, bool isSelected)
    {
        Level = level;
        Label = label;
        _isSelected = isSelected;
    }
}

public sealed record RouteEncounterChip(
    string Name,
    string TargetView,
    string BadgeText,
    bool IsLockedByDifficulty)
{
    public bool HasBadge => BadgeText.Length > 0;
}

public sealed record RouteRoundCardDisplay(
    int Round,
    string RoundTitle,
    string Name,
    string Kind,
    string RewardText,
    string ShrineTag,
    bool IsNoShrine,
    string ShopSummaryText,
    string ScheduledNpcsText,
    bool HasScheduledNpcs,
    IReadOnlyList<RouteEncounterChip> Encounters)
{
    public bool HasShopSummary => ShopSummaryText.Length > 0;
}

public sealed record RouteActColumnDisplay(
    int Act,
    string Title,
    string Subtitle,
    IReadOnlyList<RouteRoundCardDisplay> Rounds);

public sealed record MapChipViewModel(string MapKey, string Name, string Theme, string ModeLabel, IImage? Thumbnail)
{
    public bool HasThumbnail => Thumbnail is not null;
    public string FullTitle => string.IsNullOrWhiteSpace(Theme) ? Name : $"{Name} · {Theme}";
}

public sealed record EnemyAbilityDisplay(
    string Name,
    IImage? Icon,
    string DamageLabel,
    string CooldownText,
    bool CooldownScales,
    string Description,
    IReadOnlyList<EnemyAbilityParamEntry> Params)
{
    public bool HasIcon => Icon is not null;
    public bool HasCooldown => CooldownText.Length > 0;
    public bool HasDescription => Description.Length > 0;
    public bool HasParams => Params.Count > 0;
}

public sealed record EnemyUnitDisplay(
    string Key,
    string Name,
    string Role,
    string HpText,
    string AttackText,
    string DefenseText,
    string MoveText,
    bool CcImmune,
    IReadOnlyList<EnemyAbilityDisplay> Abilities)
{
    public bool HasRole => Role.Length > 0;
    public bool HasAbilities => Abilities.Count > 0;
}

public sealed record StageUnitChip(string Key, string Name, string Role);

public sealed record StageCardDisplay(
    StageGuideEntry Entry,
    string WaveSummary,
    string HoldoutSummary,
    IReadOnlyList<MapChipViewModel> Maps,
    IReadOnlyList<StageUnitChip> Units)
{
    public string Name => Entry.Name;
    public string RoundName => Entry.RoundName;
    public string Faction => Entry.Faction;
    public string DurationText => $"持续 {Entry.Duration} 秒";
    public bool HasWaveSummary => WaveSummary.Length > 0;
    public bool HasRequiredAscension => Entry.RequiredAscensionLabel.Length > 0;
    public string RequiredAscensionLabel => Entry.RequiredAscensionLabel;
    public bool Archived => Entry.Archived;
    public bool HasMechanics => Entry.Mechanics.Length > 0;
    public string Mechanics => Entry.Mechanics;
    public bool HasHoldout => HoldoutSummary.Length > 0;
    public bool HasMaps => Maps.Count > 0;
    public bool HasUnits => Units.Count > 0;
    public string UnitsHeading => $"出怪阵容（{Units.Count} 种，点击查属性与技能）";
}

public sealed record StageRoundGroupDisplay(
    string RoundName,
    string ActLabel,
    bool Archived,
    string MetricsLine,
    IReadOnlyList<StageCardDisplay> Stages);

public sealed record StageMechanicsCardDisplay(
    string Title,
    string Badge,
    IImage? Icon,
    IReadOnlyList<string> Pills,
    IReadOnlyList<string> Bullets)
{
    public bool HasIcon => Icon is not null;
}

public sealed partial class RichBossCardViewModel : ObservableObject
{
    public required RichBossEntry Entry { get; init; }
    public IImage? Portrait { get; init; }
    public MapChipViewModel? Map { get; init; }
    public EnemyUnitDisplay? Unit { get; init; }
    public required IReadOnlyList<EnemyAbilityDisplay> PhaseChangedSkills { get; init; }
    public required IReadOnlyList<EnemyAbilityDisplay> PhaseSharedSkills { get; init; }

    public string Key => Entry.Key;
    public string Name => Entry.Name;
    public string BossName => Entry.BossName;
    public string RoundName => Entry.RoundName;
    public string Faction => Entry.Faction;
    public string UnlockNote => Entry.UnlockNote;
    public string CogsText => Entry.CogsReward > 0 ? $"基础奖励 {Entry.CogsReward} 齿轮" : "";
    public bool HasCogs => Entry.CogsReward > 0;
    public bool HasTwinBoss => Entry.BossCount > 1;
    public string TwinBossText => $"双首领 ×{Entry.BossCount}";
    public bool HasEliteBoss => Entry.EliteBoss && Entry.EliteHealthPct > 0;
    public string EliteBossText => $"{Entry.EliteHealthPct}% 血量精英化";
    public bool ContinuesPrev => Entry.ContinuesPrev;
    public bool Archived => Entry.Archived;
    public bool HasMap => Map is not null;
    public bool HasEntryRoute => Entry.EntryRoute is not null;
    public BossEntryRoute? EntryRoute => Entry.EntryRoute;
    public bool HasMechanics => Entry.Mechanics.Count > 0;
    public IReadOnlyList<string> Mechanics => Entry.Mechanics;
    public bool HasPhaseSplit => Entry.SkillPhaseNumber is not null && PhaseChangedSkills.Count > 0;
    public string PhaseHeader => Entry.SkillPhaseNumber == 2 ? "安可 · 第二形态变化技能" : "盛大终场 · 第一形态配置";
    public string SharedSkillsHeader => HasPhaseSplit
        ? $"两形态共用技能（{PhaseSharedSkills.Count} 项）"
        : $"首领技能详情（{PhaseSharedSkills.Count} 项 · 紫标随难度变化）";
    public bool HasMorphGroups => Entry.MorphGroups.Count > 0;
    public IReadOnlyList<BossMorphGroup> MorphGroups => Entry.MorphGroups;
    public bool HasMinions => Entry.Minions.Count > 0;
    public IReadOnlyList<BossMinionRef> Minions => Entry.Minions;

    public string HpText => Unit is not null ? (Entry.BossCount > 1 ? $"{Unit.HpText} ×{Entry.BossCount}" : Unit.HpText) : "—";
    public string AttackText => Unit?.AttackText ?? "—";
    public string DefenseText => Unit?.DefenseText ?? "—";
    public string MoveText => Unit?.MoveText ?? "—";
    public string DurationText => Entry.Duration > 0 ? $"{Entry.Duration} 秒" : "不限时";
    public string RewardPoolText => Entry.GoldPool > 0 ? $"{Entry.GoldPool:N0} 金 / {Entry.XpPool:N0} 经验" : "终场结算";
    public bool CcImmune => Unit?.CcImmune ?? false;

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _skillsExpanded = true;
    public string ToggleSkillsLabel => SkillsExpanded ? "收起技能" : "展开技能";
    partial void OnSkillsExpandedChanged(bool value) => OnPropertyChanged(nameof(ToggleSkillsLabel));
}

public sealed partial class RichBonusCardViewModel : ObservableObject
{
    public required RichBonusRoundEntry Entry { get; init; }
    public IImage? Icon { get; init; }
    public MapChipViewModel? Map { get; init; }
    public required IReadOnlyList<BonusSkillDisplayViewModel> Skills { get; init; }
    public string Key => Entry.Key;
    public string Name => Entry.Name;
    public string RoundName => Entry.RoundName;
    public string ActBadge => $"第 {Entry.Act} 幕";
    public string DurationText => Entry.DurationSeconds > 0
        ? (Entry.SetupDurationSeconds > 0 ? $"限时 {Entry.DurationSeconds} 秒 · 准备 {Entry.SetupDurationSeconds} 秒" : $"限时 {Entry.DurationSeconds} 秒")
        : "不限时";
    public string FirstPlaceGoldText => Entry.FirstPlaceGold > 0 ? $"头名 +{Entry.FirstPlaceGold:N0} 金" : "按表现结算";
    public string Objective => Entry.Objective;
    public bool HasIcon => Icon is not null;
    public bool HasMap => Map is not null;
    public bool Archived => Entry.Archived;
    public IReadOnlyList<MetricPair> Metrics => Entry.Metrics;
    public IReadOnlyList<string> Rules => Entry.Rules;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PinLabel))] private bool _isPinned;
    public string PinLabel => IsPinned ? "取消钉住" : "钉住口诀";
}

public sealed record OptionalObjectiveTypeDisplay(string Name, IImage? Icon, string LinearTag, string Description)
{
    public bool HasIcon => Icon is not null;
}

public sealed record IntermissionNpcDisplay(
    string Key,
    string Name,
    IImage? Icon,
    string CategoryLabel,
    string MetaLine,
    string Note,
    IReadOnlyList<NpcOptionEntry> Options)
{
    public bool HasIcon => Icon is not null;
    public bool HasMeta => MetaLine.Length > 0;
    public bool HasNote => Note.Length > 0;
}

public sealed record ScheduleRowDisplay(
    int Round,
    string RoundTitle,
    string Name,
    string RewardText,
    string ShopCapText,
    string FacilityText,
    string ScheduledNpcsText,
    IReadOnlyList<ScheduleEncounterLink> Encounters);

public sealed record ScheduleActGroupDisplay(string Title, string Subtitle, IReadOnlyList<ScheduleRowDisplay> Rows);

public sealed partial class EncountersViewModel : ObservableObject
{
    private readonly IIconCatalog _icons;
    private readonly Action<string> _togglePinBonusByKey;
    private readonly Action? _openCodexHeroes;
    private readonly Dictionary<string, MapGuideEntry> _maps;
    private readonly Dictionary<string, EnemyUnitDisplay> _units;
    private readonly StageGuideEntry[] _allStages;
    private readonly RichBossCardViewModel[] _allBosses;
    private readonly RichBonusCardViewModel[] _allBonuses;
    private readonly IntermissionGuideData? _intermission;
    private readonly NpcDealViewModel[] _eventDeals;
    private readonly IReadOnlyList<AscensionTierEntry> _ascensions;
    private readonly int _cogsBonusPctPerDifficulty;
    private readonly Dictionary<string, StageGuideEntry> _stageByName;
    private readonly Dictionary<string, RichBossCardViewModel> _bossByName;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsRouteMode), nameof(IsStagesMode), nameof(IsBossesMode), nameof(IsBonusMode), nameof(IsIntermissionMode))]
    private EncounterViewMode _mode = EncounterViewMode.Stages;

    [ObservableProperty] private bool _isWideLayout;

    // 0. 16 关流程速览与挑战难度客观配置联动
    [ObservableProperty] private int _selectedAscension;
    [ObservableProperty] private string _ascensionRuleText = "";
    [ObservableProperty] private string _ascensionMetricsSummary = "";
    public ObservableCollection<AscensionFilterChip> AscensionChips { get; } = [];
    public ObservableCollection<string> AscensionMilestones { get; } = [];
    public ObservableCollection<RouteActColumnDisplay> RouteActColumns { get; } = [];
    public bool HasAscensionMilestones => AscensionMilestones.Count > 0;

    // 0.1 上一关未拿金币 → 下一关实际可拿结转试算器
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RolloverToggleLabel))]
    private bool _isRolloverCalcOpen;
    public string RolloverToggleLabel => IsRolloverCalcOpen ? "收起未拿金币结转试算 ▴" : "上一关未拿金币结转试算 ▾";

    [ObservableProperty] private int _rolloverRoundNumber = 3;
    [ObservableProperty] private string _unearnedGoldInput = "500";
    [ObservableProperty] private string _rolloverRoundPoolText = "";
    [ObservableProperty] private string _rolloverResultText = "";

    partial void OnRolloverRoundNumberChanged(int value) => RecalculateRollover();
    partial void OnUnearnedGoldInputChanged(string value) => RecalculateRollover();

    [RelayCommand] private void ToggleRolloverCalc() => IsRolloverCalcOpen = !IsRolloverCalcOpen;

    [RelayCommand]
    public void PrevRolloverRound()
    {
        var goldRounds = GetGoldPoolRounds();
        if (goldRounds.Count == 0) return;
        int idx = goldRounds.FindIndex(r => r.Round == RolloverRoundNumber);
        RolloverRoundNumber = idx > 0 ? goldRounds[idx - 1].Round : goldRounds[^1].Round;
    }

    [RelayCommand]
    public void NextRolloverRound()
    {
        var goldRounds = GetGoldPoolRounds();
        if (goldRounds.Count == 0) return;
        int idx = goldRounds.FindIndex(r => r.Round == RolloverRoundNumber);
        RolloverRoundNumber = idx >= 0 && idx < goldRounds.Count - 1 ? goldRounds[idx + 1].Round : goldRounds[0].Round;
    }

    [RelayCommand]
    public void AdjustUnearnedGold(string? deltaText)
    {
        if (!int.TryParse(deltaText, out int delta)) return;
        int current = int.TryParse(UnearnedGoldInput?.Trim(), out int parsed) ? parsed : 0;
        int pool = GetGoldPoolForRound(RolloverRoundNumber);
        int next = Math.Clamp(current + delta, 0, pool > 0 ? pool : 10000);
        UnearnedGoldInput = next.ToString();
    }

    private List<RoundScheduleRow> GetGoldPoolRounds() =>
        (_intermission?.RoundSchedule ?? []).Where(r => r.GoldPool > 0).ToList();

    private int GetGoldPoolForRound(int round) =>
        (_intermission?.RoundSchedule ?? []).FirstOrDefault(r => r.Round == round)?.GoldPool ?? 1500;

    private void RecalculateRollover()
    {
        int pool = GetGoldPoolForRound(RolloverRoundNumber);
        int unearned = int.TryParse(UnearnedGoldInput?.Trim(), out int parsed) ? Math.Clamp(parsed, 0, pool) : 0;
        int earned = Math.Max(0, pool - unearned);
        var eval = MidwayMechanicsCalculator.CalculateRollover(SelectedAscension, RolloverRoundNumber, pool, earned);
        RolloverRoundPoolText = $"第 {eval.RoundNumber} 关（官方金币池 {eval.RoundGoldPool:N0} 金）";
        RolloverResultText = eval.SummaryText;
    }

    // 1. 普通关卡筛选
    [ObservableProperty] private string _stageQuery = "";
    [ObservableProperty] private string _stageAct = "all";
    [ObservableProperty] private string _stageFaction = "all";
    [ObservableProperty] private int _selectedStageRound;
    [ObservableProperty] private bool _showArchivedStages;
    [ObservableProperty] private string _stageSummaryText = "";
    public ObservableCollection<StageRoundFilterChip> StageRoundChips { get; } = [];
    public ObservableCollection<StageRoundGroupDisplay> StageGroups { get; } = [];
    public IReadOnlyList<StageMechanicsCardDisplay> StageMechanicsCards { get; }

    // 2. 首领筛选
    [ObservableProperty] private string _bossQuery = "";
    [ObservableProperty] private string _bossAct = "all";
    [ObservableProperty] private bool _showArchivedBosses;
    [ObservableProperty] private string _bossSummaryText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedBoss))] private RichBossCardViewModel? _selectedBoss;
    public ObservableCollection<RichBossCardViewModel> FilteredBosses { get; } = [];

    // 3. 奖励关筛选
    [ObservableProperty] private string _bonusAct = "all";
    [ObservableProperty] private bool _showArchivedBonus;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedBonus))] private RichBonusCardViewModel? _selectedBonus;
    public ObservableCollection<RichBonusCardViewModel> FilteredBonuses { get; } = [];

    // 4. 关底事件四场景
    [ObservableProperty] private string _intermissionQuery = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowInterVips), nameof(ShowInterFlow), nameof(ShowInterNpcs), nameof(ShowInterSchedule), nameof(IsInterTabVips), nameof(IsInterTabFlow), nameof(IsInterTabNpcs), nameof(IsInterTabSchedule))]
    private string _intermissionTab = "flow";
    public string AirlockTimerSummary { get; }
    public string OptionalObjectiveBanner { get; }
    public IReadOnlyList<OptionalObjectiveTypeDisplay> OptionalObjectiveTypes { get; }
    public IReadOnlyList<RewardRuleCardEntry> RewardRuleCards { get; }
    public ObservableCollection<IntermissionNpcDisplay> FixedAirlockNpcs { get; } = [];
    public ObservableCollection<IntermissionNpcDisplay> PoolAirlockNpcs { get; } = [];
    public ObservableCollection<IntermissionNpcDisplay> GuaranteedAirlockNpcs { get; } = [];
    public ObservableCollection<IntermissionNpcDisplay> VipNpcs { get; } = [];
    public ObservableCollection<NpcDealViewModel> FilteredEventDeals { get; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasEggKeeper))] private IntermissionNpcDisplay? _eggKeeperNpc;
    public bool HasEggKeeper => EggKeeperNpc is not null;
    public IReadOnlyList<ScheduleActGroupDisplay> ScheduleActGroups { get; }

    // 5. 地图放大与敌人单位检视浮层
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasInspectedUnit), nameof(HasModalOpen))] private EnemyUnitDisplay? _inspectedUnit;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasInspectedMap), nameof(HasModalOpen))] private MapChipViewModel? _inspectedMap;
    public bool HasInspectedUnit => InspectedUnit is not null;
    public bool HasInspectedMap => InspectedMap is not null;
    public bool HasModalOpen => HasInspectedUnit || HasInspectedMap;

    public bool IsRouteMode => Mode == EncounterViewMode.Route;
    public bool IsStagesMode => Mode == EncounterViewMode.Stages;
    public bool IsBossesMode => Mode == EncounterViewMode.Bosses;
    public bool IsBonusMode => Mode == EncounterViewMode.Bonus;
    public bool IsIntermissionMode => Mode == EncounterViewMode.Intermission;
    public string StagesTabLabel => $"普通关 ({_allStages.Count(s => !s.Archived)})";
    public string BossesTabLabel => $"首领 ({_allBosses.Count(b => !b.Archived)})";
    public string BonusTabLabel => $"奖励关 ({_allBonuses.Count(b => !b.Archived)})";
    public bool HasSelectedBoss => SelectedBoss is not null;
    public bool HasSelectedBonus => SelectedBonus is not null;
    public bool HasStageQuery => !string.IsNullOrWhiteSpace(StageQuery);
    public bool HasBossQuery => !string.IsNullOrWhiteSpace(BossQuery);
    public bool HasIntermissionQuery => !string.IsNullOrWhiteSpace(IntermissionQuery);

    public bool IsStageActAll => StageAct == "all";
    public bool IsStageAct1 => StageAct == "1";
    public bool IsStageAct2 => StageAct == "2";
    public bool IsStageAct3 => StageAct == "3";
    public bool IsFactionAll => StageFaction == "all";
    public bool IsFactionClown => StageFaction == "小丑";
    public bool IsFactionFrog => StageFaction == "青蛙";
    public bool IsFactionCosmic => StageFaction == "宇宙";
    public bool IsFactionHoldout => StageFaction == "坚守";
    public string ArchivedStagesLabel => ShowArchivedStages ? "隐藏存档关" : $"显示存档关 (+{_allStages.Count(s => s.Archived)})";

    public bool IsBossActAll => BossAct == "all";
    public bool IsBossAct1 => BossAct == "1";
    public bool IsBossAct2 => BossAct == "2";
    public bool IsBossAct3 => BossAct == "3";
    public string ArchivedBossesLabel => ShowArchivedBosses ? "隐藏存档首领" : $"显示存档首领 (+{_allBosses.Count(b => b.Archived)})";

    public bool IsBonusActAll => BonusAct == "all";
    public bool IsBonusAct1 => BonusAct == "1";
    public bool IsBonusAct2 => BonusAct == "2";
    public string ArchivedBonusLabel => ShowArchivedBonus ? "隐藏存档奖励关" : $"显示存档奖励关 (+{_allBonuses.Count(b => b.Archived)})";

    public bool IsInterTabVips => IntermissionTab == "vips";
    public bool IsInterTabFlow => IntermissionTab == "flow";
    public bool IsInterTabNpcs => IntermissionTab == "npcs";
    public bool IsInterTabSchedule => IntermissionTab == "schedule";
    public bool ShowInterVips => HasIntermissionQuery || IntermissionTab == "vips";
    public bool ShowInterFlow => HasIntermissionQuery || IntermissionTab == "flow";
    public bool ShowInterNpcs => HasIntermissionQuery || IntermissionTab == "npcs";
    public bool ShowInterSchedule => HasIntermissionQuery || IntermissionTab == "schedule";

    public EncountersViewModel(OverlayDataPack pack, IIconCatalog icons, Action<string> togglePinBonusByKey, Action? openCodexHeroes = null)
    {
        _icons = icons;
        _togglePinBonusByKey = togglePinBonusByKey;
        _openCodexHeroes = openCodexHeroes;
        _maps = (pack.Maps ?? new Dictionary<string, MapGuideEntry>()).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        _allStages = [.. (pack.Stages ?? [])];
        _intermission = pack.Intermission;
        _ascensions = pack.Mechanics?.Ascensions ?? [];
        _cogsBonusPctPerDifficulty = pack.Mechanics?.CogsBonusPctPerDifficulty is > 0 and var pct ? pct : 25;

        _units = (pack.EnemyUnits ?? new Dictionary<string, EnemyUnitEntry>())
            .ToDictionary(p => p.Key, p => BuildUnitDisplay(p.Value), StringComparer.Ordinal);

        StageMechanicsCards = (pack.StageMechanicsCards ?? [])
            .Select(c => new StageMechanicsCardDisplay(c.Title, c.Badge, icons.GetIcon(c.IconKey), c.Pills, c.Bullets))
            .ToArray();

        _allBosses = (pack.AllBosses ?? []).Select(b => new RichBossCardViewModel
        {
            Entry = b,
            Portrait = icons.GetIcon(b.IconKey),
            Map = BuildMapChip(b.MapKey, "专属首领场"),
            Unit = _units.GetValueOrDefault(b.UnitKey),
            PhaseChangedSkills = b.PhaseChangedSkills.Select(BuildAbilityDisplay).ToArray(),
            PhaseSharedSkills = b.PhaseSharedSkills.Select(BuildAbilityDisplay).ToArray(),
        }).ToArray();

        _allBonuses = (pack.AllBonusRounds ?? []).Select(br => new RichBonusCardViewModel
        {
            Entry = br,
            Icon = icons.GetIcon(br.IconKey),
            Map = BuildMapChip(br.MapKey, "专属赛道"),
            Skills = br.Skills.Select(s => new BonusSkillDisplayViewModel(s, icons.GetIcon(s.IconKey))).ToArray(),
        }).ToArray();

        _eventDeals = pack.NpcDeals
            .Where(d => d.Category == "event")
            .Select(d => new NpcDealViewModel(d, icons.GetIcon(d.IconKey)))
            .ToArray();

        AirlockTimerSummary = _intermission?.AirlockTimerSummary ?? "";
        var opt = _intermission?.OptionalObjectives;
        OptionalObjectiveBanner = opt is not null
            ? $"战斗开局 {opt.SpawnDelay} 秒刷出可选目标；在 3 个关卡窗口（{opt.RoundWindowsText}）各选一次。拿走金钱：{opt.GoldFormula}。"
            : "";
        OptionalObjectiveTypes = (opt?.Types ?? [])
            .Select(t => new OptionalObjectiveTypeDisplay(t.Name, icons.GetIcon(t.IconKey), t.AllowLinear ? "竞技场 / 线性图" : "仅竞技场", t.Description))
            .ToArray();
        RewardRuleCards = _intermission?.RewardRuleCards ?? [];
        ScheduleActGroups = BuildScheduleGroups(_intermission?.RoundSchedule ?? []);

        _stageByName = _allStages.GroupBy(s => s.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        _bossByName = _allBosses.GroupBy(b => b.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        // 初始化普通关「按关次速筛」胶囊条
        StageRoundChips.Add(new StageRoundFilterChip(0, "全部关次", true));
        foreach (var rg in _allStages.Where(s => !s.Archived).GroupBy(s => s.Round).OrderBy(g => g.Key))
        {
            string label = rg.Key == 14 ? "第14关坚守" : $"第{rg.Key}关";
            StageRoundChips.Add(new StageRoundFilterChip(rg.Key, label, false));
        }

        // 初始化难度 1..6+ 客观配置切换胶囊
        for (int lv = 0; lv <= 5; lv++)
        {
            var tier = _ascensions.FirstOrDefault(a => a.Level == lv);
            string label = tier is not null ? $"难度{lv + 1} {tier.Name}" : $"难度{lv + 1}";
            AscensionChips.Add(new AscensionFilterChip(lv, label, lv == 0));
        }

        RefreshRouteOverview();
        ApplyStagesFilter();
        ApplyBossesFilter();
        ApplyBonusFilter();
        ApplyIntermissionFilter();
    }

    public void SyncPinnedBonusKey(string? pinnedKey)
    {
        foreach (var b in _allBonuses)
            b.IsPinned = string.Equals(b.Key, pinnedKey, StringComparison.Ordinal);
    }

    public void JumpToEncounter(string targetView, string name)
    {
        CloseModals();
        if (targetView == "bosses")
        {
            Mode = EncounterViewMode.Bosses;
            BossAct = "all";
            BossQuery = "";
            var hit = _allBosses.FirstOrDefault(b => b.Name == name || b.BossName == name);
            if (hit is not null)
            {
                if (hit.Archived) ShowArchivedBosses = true;
                ApplyBossesFilter();
                SelectedBoss = hit;
            }
        }
        else if (targetView == "bonus")
        {
            Mode = EncounterViewMode.Bonus;
            BonusAct = "all";
            var hit = _allBonuses.FirstOrDefault(b => b.Name == name);
            if (hit is not null)
            {
                if (hit.Archived) ShowArchivedBonus = true;
                ApplyBonusFilter();
                SelectedBonus = hit;
            }
        }
        else
        {
            Mode = EncounterViewMode.Stages;
            StageAct = "all";
            StageFaction = "all";
            SelectedStageRound = 0;
            StageQuery = name;
        }
    }

    public bool TryCloseModal()
    {
        if (!HasModalOpen) return false;
        CloseModals();
        return true;
    }

    private void CloseModals()
    {
        InspectedUnit = null;
        InspectedMap = null;
    }

    partial void OnSelectedAscensionChanged(int value)
    {
        int clamped = Math.Clamp(value, 0, 5);
        if (clamped != value) { SelectedAscension = clamped; return; }
        foreach (var chip in AscensionChips) chip.IsSelected = chip.Level == clamped;
        RefreshRouteOverview();
    }
    partial void OnSelectedStageRoundChanged(int value)
    {
        foreach (var chip in StageRoundChips) chip.IsSelected = chip.Round == value;
        ApplyStagesFilter();
    }
    partial void OnStageQueryChanged(string value) { OnPropertyChanged(nameof(HasStageQuery)); ApplyStagesFilter(); }
    partial void OnStageActChanged(string value)
    {
        OnPropertyChanged(nameof(IsStageActAll)); OnPropertyChanged(nameof(IsStageAct1));
        OnPropertyChanged(nameof(IsStageAct2)); OnPropertyChanged(nameof(IsStageAct3));
        ApplyStagesFilter();
    }
    partial void OnStageFactionChanged(string value)
    {
        OnPropertyChanged(nameof(IsFactionAll)); OnPropertyChanged(nameof(IsFactionClown));
        OnPropertyChanged(nameof(IsFactionFrog)); OnPropertyChanged(nameof(IsFactionCosmic));
        OnPropertyChanged(nameof(IsFactionHoldout));
        ApplyStagesFilter();
    }
    partial void OnShowArchivedStagesChanged(bool value) { OnPropertyChanged(nameof(ArchivedStagesLabel)); ApplyStagesFilter(); }

    partial void OnBossQueryChanged(string value) { OnPropertyChanged(nameof(HasBossQuery)); ApplyBossesFilter(); }
    partial void OnBossActChanged(string value)
    {
        OnPropertyChanged(nameof(IsBossActAll)); OnPropertyChanged(nameof(IsBossAct1));
        OnPropertyChanged(nameof(IsBossAct2)); OnPropertyChanged(nameof(IsBossAct3));
        ApplyBossesFilter();
    }
    partial void OnShowArchivedBossesChanged(bool value) { OnPropertyChanged(nameof(ArchivedBossesLabel)); ApplyBossesFilter(); }
    partial void OnSelectedBossChanged(RichBossCardViewModel? oldValue, RichBossCardViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    partial void OnBonusActChanged(string value)
    {
        OnPropertyChanged(nameof(IsBonusActAll)); OnPropertyChanged(nameof(IsBonusAct1)); OnPropertyChanged(nameof(IsBonusAct2));
        ApplyBonusFilter();
    }
    partial void OnShowArchivedBonusChanged(bool value) { OnPropertyChanged(nameof(ArchivedBonusLabel)); ApplyBonusFilter(); }
    partial void OnSelectedBonusChanged(RichBonusCardViewModel? oldValue, RichBonusCardViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    partial void OnIntermissionQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasIntermissionQuery));
        OnPropertyChanged(nameof(ShowInterVips));
        OnPropertyChanged(nameof(ShowInterFlow));
        OnPropertyChanged(nameof(ShowInterNpcs));
        OnPropertyChanged(nameof(ShowInterSchedule));
        ApplyIntermissionFilter();
    }

    [RelayCommand] private void SetMode(string? mode) => Mode = mode switch
    {
        "Route" => EncounterViewMode.Route,
        "Bosses" => EncounterViewMode.Bosses,
        "Bonus" => EncounterViewMode.Bonus,
        "Intermission" => EncounterViewMode.Intermission,
        _ => EncounterViewMode.Stages,
    };
    [RelayCommand] private void OpenCodexHeroes() => _openCodexHeroes?.Invoke();
    [RelayCommand] private void SelectAscension(int level) => SelectedAscension = level;
    [RelayCommand] private void SelectStageRound(int round) => SelectedStageRound = round;
    [RelayCommand] private void SetStageAct(string? act) { SelectedStageRound = 0; StageAct = act ?? "all"; }
    [RelayCommand] private void SetStageFaction(string? faction) => StageFaction = faction ?? "all";
    [RelayCommand] private void ToggleArchivedStages() => ShowArchivedStages = !ShowArchivedStages;
    [RelayCommand] private void ClearStageQuery() => StageQuery = "";

    [RelayCommand] private void SetBossAct(string? act) => BossAct = act ?? "all";
    [RelayCommand] private void ToggleArchivedBosses() => ShowArchivedBosses = !ShowArchivedBosses;
    [RelayCommand] private void ClearBossQuery() => BossQuery = "";
    [RelayCommand] private void SelectBoss(RichBossCardViewModel? boss) { if (boss is not null) SelectedBoss = boss; }
    [RelayCommand] private void ToggleBossSkills(RichBossCardViewModel? boss) { if (boss is not null) boss.SkillsExpanded = !boss.SkillsExpanded; }

    [RelayCommand] private void SetBonusAct(string? act) => BonusAct = act ?? "all";
    [RelayCommand] private void ToggleArchivedBonus() => ShowArchivedBonus = !ShowArchivedBonus;
    [RelayCommand] private void SelectBonus(RichBonusCardViewModel? bonus) { if (bonus is not null) SelectedBonus = bonus; }
    [RelayCommand] private void TogglePinBonus(RichBonusCardViewModel? bonus) { if (bonus is not null) _togglePinBonusByKey(bonus.Key); }

    [RelayCommand] private void SetIntermissionTab(string? tab) => IntermissionTab = tab is "vips" or "flow" or "npcs" or "schedule" ? tab : "flow";
    [RelayCommand] private void ClearIntermissionQuery() => IntermissionQuery = "";
    [RelayCommand] private void JumpFromSchedule(ScheduleEncounterLink? link) { if (link is not null) JumpToEncounter(link.TargetView, link.Name); }
    [RelayCommand] private void JumpFromRouteChip(RouteEncounterChip? chip) { if (chip is not null) JumpToEncounter(chip.TargetView, chip.Name); }

    [RelayCommand] private void InspectUnit(string? unitKey)
    {
        if (!string.IsNullOrWhiteSpace(unitKey) && _units.TryGetValue(unitKey, out var unit))
        {
            InspectedMap = null;
            InspectedUnit = unit;
        }
    }

    [RelayCommand] private void InspectMap(MapChipViewModel? map)
    {
        if (map is not null)
        {
            InspectedUnit = null;
            InspectedMap = map;
        }
    }

    [RelayCommand] private void CloseModal() => CloseModals();

    private void RefreshRouteOverview()
    {
        int asc = Math.Clamp(SelectedAscension, 0, 5);
        var tier = _ascensions.FirstOrDefault(a => a.Level == asc);
        AscensionRuleText = tier is { Description.Length: > 0 } ? $"规则：{tier.Description}" : "规则：标准规则。";

        int cogsBonus = asc * _cogsBonusPctPerDifficulty;
        int rollKeep = Math.Max(75, 100 - asc * 5);
        int lifeCost = MidwayMechanicsCalculator.GetExtraLifePrice(asc);
        int activeTotal = _allStages.Count(s => !s.Archived);
        int unlockedCount = _allStages.Count(s => !s.Archived && s.RequiredAscension <= asc);
        double el1 = 0 + asc * 0.4;
        double el2 = 1 + asc * 0.5;
        double el3 = 2 + asc * 0.6;
        AscensionMetricsSummary =
            $"齿轮 +{cogsBonus}% · 每幕精英期望 {el1:0.#}/{el2:0.#}/{el3:0.#} · 金币滚存 {rollKeep}% · 经验滚存 100% · 额外生命 {lifeCost:N0} 金 · 轮换遭遇已解锁 {unlockedCount}/{activeTotal}";
        RecalculateRollover();

        AscensionMilestones.Clear();
        if (asc >= 1) AscensionMilestones.Add("难度2+ 蛋叔任务开放");
        if (asc >= 2) AscensionMilestones.Add("难度3+ 邪异强化与代价生效");
        if (asc >= 3) AscensionMilestones.Add("难度4+ 首领50%血量获邪异词缀");
        if (asc >= 4) AscensionMilestones.Add("难度5+ 终场安可与双倍精英");
        if (asc >= 5) AscensionMilestones.Add("难度6+ 疯魔无尽与拉比克隐藏关");
        OnPropertyChanged(nameof(HasAscensionMilestones));

        RouteActColumns.Clear();
        var rows = _intermission?.RoundSchedule ?? [];
        (int Act, string Title, string Sub)[] actDefs =
        [
            (1, "第 1 幕（1～5 关）", "起步发育 · 第1幕首领 · 杂耍1"),
            (2, "第 2 幕（6～10 关）", "中期成型 · 第2幕首领 · 杂耍2"),
            (3, "第 3 幕与终场（11～16 关）", "终局冲刺 · 坚守 · 终场/安可/隐藏"),
        ];

        static int? RerollBaseCost(int round) => round switch
        {
            >= 1 and <= 4 => 50,
            >= 5 and <= 9 => 125,
            >= 10 and <= 14 => 200,
            _ => null,
        };

        foreach (var def in actDefs)
        {
            var actCards = rows.Where(r => r.Act == def.Act).Select(r =>
            {
                string reward = r.Kind == "bonus" ? $"头名 +{r.FirstPlaceGold:N0} 金"
                    : r.Kind == "finale" ? "基础 16 齿轮"
                    : $"{r.GoldPool:N0} 金 / {r.XpPool:N0} 经验";

                List<string> shopBits = [];
                if (r.ShopMaxCost > 0) shopBits.Add($"价限 {r.ShopMaxCost:N0}");
                if (RerollBaseCost(r.Round) is int rr) shopBits.Add($"刷新 {rr} 金");
                if (r.ScrollVendor) shopBits.Add("附魔卷轴");
                if (r.OptionalObjective) shopBits.Add("战斗VIP");
                if (r.MaxAffixLevel < 4) shopBits.Add("强化上限普通");

                var encChips = r.Encounters.Select(e =>
                {
                    int reqAsc = 0;
                    string badge = "";
                    if (_stageByName.TryGetValue(e.Name, out var st))
                    {
                        reqAsc = st.RequiredAscension;
                        badge = st.RequiredAscension > 0 ? $"难度{st.RequiredAscension + 1}+" : st.Faction;
                    }
                    else if (_bossByName.TryGetValue(e.Name, out var bs))
                    {
                        reqAsc = bs.Entry.MinAscension;
                        badge = reqAsc > 0 ? $"难度{reqAsc + 1}+" : "";
                    }
                    return new RouteEncounterChip(e.Name, e.TargetView, badge, reqAsc > asc);
                }).ToArray();

                string npcs = r.ScheduledNpcs.Count > 0 ? $"偶遇：{string.Join("、", r.ScheduledNpcs)}" : "";
                return new RouteRoundCardDisplay(
                    r.Round,
                    $"第 {r.Round} 关",
                    r.Name,
                    r.Kind,
                    reward,
                    r.Shrine ? "有圣坛" : "无圣坛",
                    !r.Shrine,
                    string.Join(" · ", shopBits),
                    npcs,
                    npcs.Length > 0,
                    encChips);
            }).ToArray();

            RouteActColumns.Add(new RouteActColumnDisplay(def.Act, def.Title, def.Sub, actCards));
        }
    }

    private void ApplyStagesFilter()
    {
        var tokens = Tokenize(StageQuery);
        var matched = _allStages.Where(s =>
            (ShowArchivedStages || !s.Archived) &&
            (SelectedStageRound == 0 || s.Round == SelectedStageRound) &&
            (StageAct == "all" || s.Act.ToString() == StageAct) &&
            (StageFaction == "all" || s.Faction == StageFaction) &&
            (tokens.Length == 0 || tokens.All(t => s.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase))))
            .ToArray();

        StageGroups.Clear();
        foreach (var group in matched.GroupBy(s => (s.Archived, s.Round, s.RoundName)))
        {
            var first = group.First();
            List<string> metrics = [];
            if (first.GoldPool > 0) metrics.Add($"每人 {first.GoldPool:N0} 金");
            if (first.XpPool > 0) metrics.Add($"每人 {first.XpPool:N0} 经验");
            if (first.EliteHealthFloor > 0) metrics.Add($"精英保底生命 {first.EliteHealthFloor:N0}");
            if (first.CrateChickenGold > 0) metrics.Add($"咯咯鸡 {first.CrateChickenGold:N0} 金");

            var cards = group.Select(s =>
            {
                List<string> waves = [];
                if (s.ArenaWaves > 0) waves.Add($"竞技场 {s.ArenaWaves} 波");
                if (s.LinearWaves > 0) waves.Add($"线性图 {s.LinearWaves} 波");
                string holdout = s.Holdout is { } h
                    ? $"同屏杂兵 {h.AliveTarget} 只 · 重型波次 {string.Join(" / ", h.HeavySpawnTimes.Select(t => $"{t} 秒"))} · 后台涌入 {h.AirlockFloodTrash} 杂兵 + {h.AirlockFloodGroups} 队长"
                    : "";
                var maps = s.Maps
                    .Select(m => BuildMapChip(m.MapKey, m.Mode == "linear" ? "线性图" : "竞技场"))
                    .Where(m => m is not null)
                    .Cast<MapChipViewModel>()
                    .ToArray();
                var units = s.FeaturedUnits
                    .Where(_units.ContainsKey)
                    .Select(uk => new StageUnitChip(uk, _units[uk].Name, _units[uk].Role))
                    .ToArray();
                return new StageCardDisplay(s, string.Join(" / ", waves), holdout, maps, units);
            }).ToArray();

            StageGroups.Add(new StageRoundGroupDisplay(first.RoundName, $"第 {first.Act} 幕", first.Archived, string.Join(" · ", metrics), cards));
        }
        StageSummaryText = $"当前 {matched.Length} 关（轮换 {_allStages.Count(s => !s.Archived)} 种）";
    }

    private void ApplyBossesFilter()
    {
        var tokens = Tokenize(BossQuery);
        FilteredBosses.Clear();
        foreach (var b in _allBosses)
        {
            if (!ShowArchivedBosses && b.Archived) continue;
            if (BossAct != "all" && b.Entry.Act.ToString() != BossAct) continue;
            if (tokens.Length > 0 && !tokens.All(t => b.Entry.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
            FilteredBosses.Add(b);
        }
        BossSummaryText = $"当前 {FilteredBosses.Count} 场首领";
        if (SelectedBoss is null || !FilteredBosses.Contains(SelectedBoss))
            SelectedBoss = FilteredBosses.FirstOrDefault();
    }

    private void ApplyBonusFilter()
    {
        FilteredBonuses.Clear();
        foreach (var b in _allBonuses)
        {
            if (!ShowArchivedBonus && b.Archived) continue;
            if (BonusAct != "all" && b.Entry.Act.ToString() != BonusAct) continue;
            FilteredBonuses.Add(b);
        }
        if (SelectedBonus is null || !FilteredBonuses.Contains(SelectedBonus))
            SelectedBonus = FilteredBonuses.FirstOrDefault();
    }

    private void ApplyIntermissionFilter()
    {
        var tokens = Tokenize(IntermissionQuery);
        bool Match(string hay) => tokens.Length == 0 || tokens.All(t => hay.Contains(t, StringComparison.OrdinalIgnoreCase));

        FixedAirlockNpcs.Clear();
        PoolAirlockNpcs.Clear();
        GuaranteedAirlockNpcs.Clear();
        EggKeeperNpc = null;

        foreach (var n in _intermission?.AirlockNpcs ?? [])
        {
            if (!Match(n.SearchKey)) continue;
            List<string> meta = [];
            if (n.Role.Length > 0) meta.Add(n.Role);
            if (n.RoundsText.Length > 0) meta.Add($"窗口：{n.RoundsText}");
            if (n.SpawnChance < 100) meta.Add($"几率 {n.SpawnChance}%");
            if (n.ReturnVisit) meta.Add(n.ReturnDelay > 0 ? $"{n.ReturnDelay} 关后回归" : "支持回归交任务");
            if (n.MinAscensionLabel.Length > 0) meta.Add(n.MinAscensionLabel);
            var display = new IntermissionNpcDisplay(n.Key, n.Name, _icons.GetIcon(n.IconKey), n.CategoryLabel, string.Join(" · ", meta), n.Note, n.Options);
            if (n.Key.Contains("egg_keeper", StringComparison.OrdinalIgnoreCase)) EggKeeperNpc = display;
            else if (n.Category == "fixed") FixedAirlockNpcs.Add(display);
            else if (n.Category == "group_pool") PoolAirlockNpcs.Add(display);
            else GuaranteedAirlockNpcs.Add(display);
        }

        VipNpcs.Clear();
        foreach (var v in _intermission?.VipNpcs ?? [])
        {
            if (!Match(v.SearchKey)) continue;
            VipNpcs.Add(new IntermissionNpcDisplay(v.Key, v.Name, _icons.GetIcon(v.IconKey), "战斗中营救 VIP", v.Tagline, "", v.Options));
        }

        FilteredEventDeals.Clear();
        foreach (var ev in _eventDeals)
        {
            if (Match($"{ev.Name} {ev.Benefit} {ev.Penalty}"))
                FilteredEventDeals.Add(ev);
        }
    }

    private MapChipViewModel? BuildMapChip(string mapKey, string modeLabel)
    {
        if (string.IsNullOrWhiteSpace(mapKey) || !_maps.TryGetValue(mapKey, out var m)) return null;
        return new MapChipViewModel(m.Key, m.Name, m.Theme, modeLabel, _icons.GetIcon(m.IconKey));
    }

    private EnemyUnitDisplay BuildUnitDisplay(EnemyUnitEntry u)
    {
        string atk = u.DmgMin == u.DmgMax ? $"{u.DmgMin:N0}" : $"{u.DmgMin:N0}–{u.DmgMax:N0}";
        string def = $"{u.Armor:0.#} 护甲 / {u.MagicResist}% 魔抗";
        string move = u.Ms > 0 ? $"{u.Ms}" : "位移机动";
        return new EnemyUnitDisplay(u.Key, u.Name, u.Role, $"{u.Hp:N0}", atk, def, move, u.CcImmune,
            u.Abilities.Select(BuildAbilityDisplay).ToArray());
    }

    private EnemyAbilityDisplay BuildAbilityDisplay(EnemyAbilityEntry a)
    {
        string dmg = string.IsNullOrWhiteSpace(a.DamageType) ? "伤害类型未注明"
            : a.DamageScope == "技能配置" ? $"配置：{a.DamageType}"
            : string.IsNullOrWhiteSpace(a.DamageScope) ? a.DamageType : $"{a.DamageType}（{a.DamageScope}）";
        string cd = string.IsNullOrWhiteSpace(a.Cooldown) ? "" : $"冷却 {a.Cooldown}";
        return new EnemyAbilityDisplay(a.Name, _icons.GetIcon(a.IconKey), dmg, cd, a.CooldownScales, a.Description, a.Params);
    }

    private static IReadOnlyList<ScheduleActGroupDisplay> BuildScheduleGroups(IReadOnlyList<RoundScheduleRow> rows)
    {
        (int Act, string Title, string Sub)[] defs =
        [
            (1, "第 1 幕（第 1～5 关）", "起步发育、第 1 幕终章首领与杂耍表演 1（第 5 关无圣坛）"),
            (2, "第 2 幕（第 6～10 关）", "中期成型、第 2 幕终章首领与杂耍表演 2（第 10 关无圣坛）"),
            (3, "第 3 幕与盛大终场（第 11～16 关）", "终局冲刺、坚守战、科里奥克奇、安可与法师之巅（第 14～16 关无圣坛）"),
        ];
        return defs.Select(d => new ScheduleActGroupDisplay(
            d.Title,
            d.Sub,
            rows.Where(r => r.Act == d.Act).Select(r =>
            {
                string reward = r.Kind == "bonus" ? $"头名 +{r.FirstPlaceGold:N0} 金"
                    : r.Kind == "finale" ? "基础 16 齿轮"
                    : $"{r.GoldPool:N0} 金 / {r.XpPool:N0} 经验";
                string shopCap = r.ShopMaxCost > 0
                    ? (r.MaxAffixLevel < 4 ? $"{r.ShopMaxCost:N0} 金（强化上限 普通）" : $"{r.ShopMaxCost:N0} 金")
                    : "—";
                List<string> fac = [.. r.FixedNpcs, r.Shrine ? "圣坛" : "无圣坛"];
                if (r.ScrollVendor) fac.Add("附魔卷轴");
                if (r.OptionalObjective) fac.Add("战斗可选目标窗口");
                string sched = r.ScheduledNpcs.Count > 0 ? string.Join("、", r.ScheduledNpcs) : "—";
                return new ScheduleRowDisplay(r.Round, $"第 {r.Round} 关", r.Name, reward, shopCap, string.Join(" / ", fac), sched, r.Encounters);
            }).ToArray())).ToArray();
    }

    private static string[] Tokenize(string? q) =>
        string.IsNullOrWhiteSpace(q) ? [] : q.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
