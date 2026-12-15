using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public enum CodexTabKind
{
    Heroes = 0,
    Blessings = 1,
    Achievements = 2,
    Mechanics = 3,
    Updates = 4,
}

public sealed record CodexPropertyRow(string Label, string T1, string T2, string T3, string T4, bool HasFourTiers)
{
    public string T5 => MidwayMechanicsCalculator.ComputeAncientTierValueText(Label, T3, T4, HasFourTiers);
    public bool HasT5 => HasFourTiers && T5.Length > 0;
    public string CompactValues => HasT5 ? $"{T1} / {T2} / {T3} / {T4} / {T5}" : HasFourTiers ? $"{T1} / {T2} / {T3} / {T4}" : T1;
    public string AncientTooltip => MidwayMechanicsCalculator.FormatAncientTierPreview(Label, T1, T2, T3, T4, HasFourTiers);
}

public sealed record CodexAugmentItem(
    string Key,
    string Name,
    string Category,
    string TargetName,
    string PoolBadge,
    string Description,
    IImage? Icon,
    CodexPropertyRow[] Properties,
    string SearchKey)
{
    public bool HasIcon => Icon is not null;
    public bool HasTarget => TargetName.Length > 0;
    public bool HasPool => PoolBadge.Length > 0;
    public bool HasDescription => Description.Length > 0;
    public bool HasProperties => Properties.Length > 0;
    public bool IsEldritch => Category == "邪异";
}

public sealed record CodexEquipmentChip(string Key, string Name, int Cost, string SourceTag, IImage? Icon)
{
    public bool HasIcon => Icon is not null;
    public string CostText => Cost > 0 ? $"{Cost:N0}" : "";
}

public sealed record CodexSouvenirChip(string Id, string Name, string RoleTag, IImage? Icon)
{
    public bool HasIcon => Icon is not null;
}

public sealed record HeroAbilityParamViewModel(
    string Label,
    string ValuesText,
    string ChangeBadge,
    string BaseValuesText,
    bool IsAugmentable = false)
{
    public bool HasChange => ChangeBadge.Length > 0;
    public bool HasBaseDiff => BaseValuesText.Length > 0;
}

public sealed record HeroBaseAbilityViewModel(
    string Key,
    string Name,
    IImage? Icon,
    string Role,
    string Behavior,
    string DamageType,
    string Charges,
    string CdText,
    string BaseCdText,
    string ManaText,
    string BaseManaText,
    bool IsNew,
    bool Changed,
    string? Lv1Souvenir,
    string Description,
    IReadOnlyList<string> Notes,
    IReadOnlyList<HeroAbilityParamViewModel> Params,
    IReadOnlyList<CodexAugmentItem>? InlineAugments = null)
{
    public bool HasIcon => Icon is not null;
    public bool HasRole => Role.Length > 0;
    public bool HasDamageType => DamageType.Length > 0;
    public bool HasCharges => Charges.Length > 0;
    public bool HasCd => CdText.Length > 0;
    public bool HasBaseCd => BaseCdText.Length > 0;
    public bool HasMana => ManaText.Length > 0;
    public bool HasBaseMana => BaseManaText.Length > 0;
    public bool HasLv1Souvenir => !string.IsNullOrWhiteSpace(Lv1Souvenir);
    public bool HasDescription => Description.Length > 0;
    public bool HasNotes => Notes.Count > 0;
    public bool HasParams => Params.Count > 0;
    public bool HasInlineAugments => InlineAugments is { Count: > 0 };
    public string InlineAugmentsHeading => $"技能强化词条（{InlineAugments?.Count ?? 0} 条）";
    public string StatusBadge => IsNew ? "迷乱奇境新增" : Changed ? "迷乱奇境改动" : "";
    public bool HasStatusBadge => StatusBadge.Length > 0;
}

public sealed record HeroLevelStatsViewModel(
    int Level,
    string StrText,
    string AgiText,
    string IntText,
    string HpText,
    string MpText,
    string AttackText,
    string AttackSpeedText,
    string ArmorText,
    string MagicResistText,
    string MoveRangeText)
{
    public string LevelBadge => $"Lv.{Level}";
}

public sealed partial class CodexHeroEntry : ObservableObject
{
    public required HeroPoolProfile Profile { get; init; }
    public IImage? Portrait { get; init; }
    public string Name => Profile.Name;
    public string PrimaryAttr => Profile.PrimaryAttr;
    public string AttackType => Profile.AttackType;
    public string UnlockLabel => Profile.UnlockLabel;
    public bool RequiresChapter2 => Profile.RequiresChapter2;
    public required CodexEquipmentChip[] ShopPool { get; init; }
    public required CodexEquipmentChip[] AntiquePool { get; init; }
    public required CodexSouvenirChip[] MainSouvenirPool { get; init; }
    public required CodexSouvenirChip[] FlexSouvenirPool { get; init; }
    public required HeroBaseAbilityViewModel[] BaseAbilities { get; init; }
    public required CodexAugmentItem[] SkillAugments { get; init; }
    public bool HasBaseStats => Profile.BaseStats is not null;
    public bool HasMainSouvenirs => MainSouvenirPool.Length > 0;
    public bool HasFlexSouvenirs => FlexSouvenirPool.Length > 0;
    public bool HasBaseAbilities => BaseAbilities.Length > 0;
    public bool HasSkillAugments => SkillAugments.Length > 0;
    public string SummaryLine => $"商店 {ShopPool.Length} · 古董 {AntiquePool.Length} · 纪念品 {MainSouvenirPool.Length + FlexSouvenirPool.Length} · 强化 {SkillAugments.Length}";
    public string ShopPoolHeader => $"商店直购池（{ShopPool.Length} 件）";
    public string AntiquePoolHeader => $"可合成古董（{AntiquePool.Length} 件）";
    public string MainSouvenirHeader => $"核心纪念品池（{MainSouvenirPool.Length} 件）";
    public string FlexSouvenirHeader => $"弹性纪念品池（{FlexSouvenirPool.Length} 件）";
    public string BaseAbilitiesHeader => $"基础技能（{BaseAbilities.Length} 个）";
    public string SkillAugmentHeader => $"技能强化（{SkillAugments.Length} 条）";
    [ObservableProperty] private bool _isSelected;
}

public sealed record BlessingAttrRow(string Label, string Value);

public sealed partial class BlessingNodeViewModel : ObservableObject
{
    public required BlessingNodeEntry Entry { get; init; }
    public required string TrackId { get; init; }
    public required string TrackName { get; init; }
    public required int TrackStep { get; init; }
    public IImage? Icon { get; init; }
    public required BlessingAttrRow[] Attrs { get; init; }

    public string Key => Entry.Key;
    public int Seq => Entry.Seq;
    public string Name => Entry.Name;
    public string ShortName => Entry.ShortName;
    public string Description => Entry.Description;
    public int Cost => Entry.Cost;
    public string CostText => $"{Cost} 点";
    public string SeqBadge => $"第 {TrackStep} 阶";
    public bool HasIcon => Icon is not null;
    public bool HasAttrs => Attrs.Length > 0;
    public string SearchKey => Entry.SearchKey;

    [ObservableProperty] private bool _isUnlocked;
    [ObservableProperty] private bool _isNextAvailable;
    [ObservableProperty] private bool _isLocked;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isSearchDimmed;
}

public sealed partial class BlessingTrackViewModel : ObservableObject
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int TotalCost { get; init; }
    public required BlessingNodeViewModel[] Nodes { get; init; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProgressText))] private int _depth;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProgressText))] private int _spentCost;
    public string ProgressText => $"{Depth}/{Nodes.Length} 阶 · {SpentCost}/{TotalCost} 点";
}

public sealed partial class AchievementItemViewModel : ObservableObject
{
    public required AchievementEntry Entry { get; init; }
    public string Key => Entry.Key;
    public int Id => Entry.Id;
    public string Desc => Entry.Desc;
    public string Group => Entry.Group;
    public int Target => Entry.Target;
    public bool Chapter2 => Entry.Chapter2;
    public string DifficultyLabel => Entry.DifficultyLabel;
    public bool HasDifficulty => DifficultyLabel.Length > 0;
    public string CalibrationNote => Entry.CalibrationNote;
    public bool HasCalibrationNote => CalibrationNote.Length > 0;
    public bool IsAntiqueCollection => Entry.Key == "ach_collect_antiques" || Entry.ReqItems.Count > 0;
    public string SearchKey => Entry.SearchKey;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ToggleLabel))] private bool _isCompleted;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasProgressBadge))] private string _progressBadge = "";
    public string ToggleLabel => IsCompleted ? "已完成" : "标为完成";
    public bool HasProgressBadge => ProgressBadge.Length > 0;
}

public sealed record SocketToolDisplay(
    string Key,
    string Name,
    IImage? Icon,
    IReadOnlyList<SocketToolSectionEntry> Sections)
{
    public bool HasIcon => Icon is not null;
}

public sealed record GameUpdateHeroCardDisplay(string Name, string Info, IImage? Portrait)
{
    public bool HasPortrait => Portrait is not null;
}

public sealed record GameUpdateChangeDisplay(string KindBadge, string Label, string Detail, bool IsAdded, bool IsRemoved);

public sealed partial class GameUpdateObjectDisplay : ObservableObject
{
    private const int DefaultVisibleLimit = 5;
    private readonly GameUpdateChangeDisplay[] _allChanges;

    public required string Name { get; init; }
    public required string Owner { get; init; }
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public bool HasOwner => Owner.Length > 0 && Owner != Name;
    public int TotalChangeCount => _allChanges.Length;
    public bool CanExpand => _allChanges.Length > DefaultVisibleLimit;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(VisibleChanges), nameof(ExpandLabel))]
    private bool _isExpanded;

    public IReadOnlyList<GameUpdateChangeDisplay> VisibleChanges =>
        IsExpanded || !CanExpand ? _allChanges : _allChanges.Take(DefaultVisibleLimit).ToArray();

    public string ExpandLabel => IsExpanded ? "收起多余改动" : $"展开其余 {_allChanges.Length - DefaultVisibleLimit} 条改动";

    public GameUpdateObjectDisplay(GameUpdateChangeDisplay[] changes)
    {
        _allChanges = changes;
    }

    [RelayCommand] private void ToggleExpand() => IsExpanded = !IsExpanded;
}

public sealed record GameUpdateSectionDisplay(
    string Id,
    string Title,
    string Intro,
    int ObjectCount,
    IReadOnlyList<GameUpdateObjectDisplay> Objects)
{
    public string Header => $"{Title}（{ObjectCount} 项）";
    public bool HasIntro => Intro.Length > 0;
}

public sealed partial class GameUpdateEntryViewModel : ObservableObject
{
    public required GameUpdateEntry Entry { get; init; }
    public required GameUpdateHeroCardDisplay[] HeroCards { get; init; }
    public string Date => Entry.Date;
    public string Build => Entry.Build;
    public string Title => Entry.Title;
    public string Intro => Entry.Intro;
    public string Source => Entry.Source;
    public bool HasSource => Source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    public string Comparison => Entry.Comparison;
    public bool HasComparison => Comparison.Length > 0;
    public string AffixSummary => Entry.AffixSummary;
    public bool HasAffixSummary => AffixSummary.Length > 0;
    public bool HasHeroCards => HeroCards.Length > 0;
    public IReadOnlyList<GameUpdateTotalDelta> Totals => Entry.Totals;
    public bool HasTotals => Totals.Count > 0;
    public string TabLabel => $"Build {Build} · {Date}";
    [ObservableProperty] private bool _isSelected;
}

public sealed partial class CodexBrowserViewModel : ObservableObject
{
    private readonly IIconCatalog _icons;
    private readonly Action<string> _jumpToEquipment;
    private readonly Action<string> _selectHeroInShop;
    private readonly Action<string>? _jumpToSouvenir;
    private readonly Action<string>? _jumpToAugments;
    private readonly Action? _openEncounters;
    private readonly Action? _openUncraftedAntiques;
    private readonly Action? _progressChanged;

    private readonly CodexHeroEntry[] _allHeroes;
    private readonly BlessingNodeViewModel[] _allBlessings;
    private readonly AchievementItemViewModel[] _allAchievements;
    private readonly EliteModifierEntry[] _allElites;
    private readonly HashSet<string> _antiqueAchievementKeys;
    private string[]? _clearedAchievementBackup;
    private int _craftedAntiqueCount;

    [ObservableProperty] private CodexTabKind _activeTab = CodexTabKind.Heroes;
    [ObservableProperty] private bool _isWideLayout;
    [ObservableProperty] private bool _isHeroFocus;
    private string _browserSection = "All";
    private string _browserQuery = "";
    private CodexHeroEntry? _browserHero;
    private string _focusSection = "Overview";
    public bool ShowBrowserTabs => IsWideLayout && !IsHeroFocus;

    // 1. 英雄总览
    [ObservableProperty] private string _heroQuery = "";
    [ObservableProperty] private CodexHeroEntry? _selectedHero;
    [ObservableProperty] private int _heroPreviewLevel = 1;
    [ObservableProperty] private HeroLevelStatsViewModel? _selectedHeroStats;
    [ObservableProperty] private string _heroSectionFilter = "All";

    // 2. 永久升级
    [ObservableProperty] private string _blessingQuery = "";
    [ObservableProperty] private bool _isBlessingTreeMode = true;
    [ObservableProperty] private BlessingNodeViewModel? _selectedBlessingNode;
    [ObservableProperty] private int _spentBlessingCogs;
    [ObservableProperty] private int _totalBlessingCogs;
    [ObservableProperty] private int _unlockedBlessingCount;
    [ObservableProperty] private int _totalBlessingCount;
    [ObservableProperty] private string _blessingProgressText = "";

    // 3. 成就
    [ObservableProperty] private string _achievementQuery = "";
    [ObservableProperty] private string _achievementStatusFilter = "All"; // All | Todo | Done
    [ObservableProperty] private string _achievementGroupFilter = "All"; // All | 单局挑战 | 累计进度 | 图鉴收集
    [ObservableProperty] private int _completedAchievementCount;
    [ObservableProperty] private int _totalAchievementCount;
    [ObservableProperty] private double _achievementProgressPercent;
    [ObservableProperty] private string _achievementProgressText = "";
    [ObservableProperty] private string _achievementGroupSummary = "";
    [ObservableProperty] private string _craftedAntiqueSummary = "";
    [ObservableProperty] private bool _canUndoClearAchievements;

    // 4. 机制与词缀
    [ObservableProperty] private string _mechanicsQuery = "";
    [ObservableProperty] private string _mechanicsSectionFilter = "All"; // All | Tools | Ascensions | Elites
    [ObservableProperty] private string _elitesSummaryText = "";

    // 5. 内容更新
    [ObservableProperty] private GameUpdateEntryViewModel? _selectedUpdate;
    [ObservableProperty] private string _updateKindFilter = "All"; // All | added | changed | removed
    [ObservableProperty] private string _updateOwnerFilter = "全部";

    public ObservableCollection<CodexHeroEntry> FilteredHeroes { get; } = [];
    public ObservableCollection<BlessingTrackViewModel> BlessingTracks { get; } = [];
    public ObservableCollection<BlessingNodeViewModel> FilteredBlessingList { get; } = [];
    public ObservableCollection<string> ActiveBlessingBonuses { get; } = [];
    public ObservableCollection<AchievementItemViewModel> FilteredAchievements { get; } = [];
    public ObservableCollection<EliteModifierEntry> FilteredElites { get; } = [];
    public ObservableCollection<GameUpdateEntryViewModel> UpdateEntries { get; } = [];
    public ObservableCollection<string> UpdateOwnerOptions { get; } = ["全部"];
    public ObservableCollection<GameUpdateSectionDisplay> VisibleUpdateSections { get; } = [];

    public IReadOnlyList<RarityTierEntry> Rarities { get; }
    public IReadOnlyList<SocketToolDisplay> SocketTools { get; }
    public IReadOnlyList<EventNpcInfoEntry> CraftsmanNpcs { get; }
    public IReadOnlyList<AscensionTierEntry> Ascensions { get; }
    public string CogsBonusNote { get; }

    public bool IsHeroesTab => IsHeroFocus || ActiveTab == CodexTabKind.Heroes;
    public bool IsBlessingsTab => !IsHeroFocus && ActiveTab == CodexTabKind.Blessings;
    public bool IsAchievementsTab => !IsHeroFocus && ActiveTab == CodexTabKind.Achievements;
    public bool IsMechanicsTab => !IsHeroFocus && ActiveTab == CodexTabKind.Mechanics;
    public bool IsUpdatesTab => !IsHeroFocus && ActiveTab == CodexTabKind.Updates;

    public string HeroesTabLabel => $"英雄 ({_allHeroes.Length})";
    public string BlessingsTabLabel => $"永久升级 ({_allBlessings.Length})";
    public string AchievementsTabLabel => $"成就 ({CompletedAchievementCount}/{TotalAchievementCount})";
    public string MechanicsTabLabel => $"机制 ({_allElites.Length})";
    public string UpdatesTabLabel => $"更新 ({UpdateEntries.Count})";

    public bool HasSelectedHero => SelectedHero is not null;
    public bool HasSelectedHeroStats => SelectedHeroStats is not null;
    public bool IsHeroSectionAll => HeroSectionFilter == "All";
    public bool IsHeroSectionStats => HeroSectionFilter == "Stats";
    public bool IsHeroSectionPools => HeroSectionFilter == "Pools";
    public bool IsHeroSectionAbilities => HeroSectionFilter == "Abilities";
    public bool IsHeroSectionAugments => HeroSectionFilter == "Augments";
    public bool IsOverviewActive => IsHeroFocus && HeroSectionFilter == "Overview";
    public bool IsAbilitiesActive => IsHeroFocus && IsHeroSectionAbilities;
    public bool IsAugmentsActive => IsHeroFocus && IsHeroSectionAugments;
    public bool IsPoolsActive => IsHeroFocus && IsHeroSectionPools;
    public bool ShowHeroStats => HeroSectionFilter is "All" or "Stats" or "Overview";
    public bool ShowHeroPools => HeroSectionFilter is "All" or "Pools";
    public bool ShowHeroAbilities => HeroSectionFilter is "All" or "Abilities";
    public bool ShowHeroAugments => HeroSectionFilter is "All" or "Augments";

    public bool IsBlessingListMode => !IsBlessingTreeMode;
    public bool HasSelectedBlessingNode => SelectedBlessingNode is not null;
    public bool HasActiveBlessingBonuses => ActiveBlessingBonuses.Count > 0;
    public double BlessingProgressPercent => TotalBlessingCogs > 0 ? Math.Round(100.0 * SpentBlessingCogs / TotalBlessingCogs, 1) : 0;

    public bool IsAchStatusAll => AchievementStatusFilter == "All";
    public bool IsAchStatusTodo => AchievementStatusFilter == "Todo";
    public bool IsAchStatusDone => AchievementStatusFilter == "Done";
    public bool IsAchGroupAll => AchievementGroupFilter == "All";
    public bool IsAchGroupRun => AchievementGroupFilter == "单局挑战";
    public bool IsAchGroupCumulative => AchievementGroupFilter == "累计进度";
    public bool IsAchGroupCollection => AchievementGroupFilter == "图鉴收集";
    public bool HasFilteredAchievements => FilteredAchievements.Count > 0;

    public bool IsMechSectionAll => MechanicsSectionFilter == "All";
    public bool IsMechSectionTools => MechanicsSectionFilter == "Tools";
    public bool IsMechSectionAscensions => MechanicsSectionFilter == "Ascensions";
    public bool IsMechSectionElites => MechanicsSectionFilter == "Elites";
    public bool ShowMechTools => MechanicsSectionFilter is "All" or "Tools";
    public bool ShowMechAscensions => MechanicsSectionFilter is "All" or "Ascensions";
    public bool ShowMechElites => MechanicsSectionFilter is "All" or "Elites";

    public bool HasSelectedUpdate => SelectedUpdate is not null;
    public bool IsUpdateKindAll => UpdateKindFilter == "All";
    public bool IsUpdateKindAdded => UpdateKindFilter == "added";
    public bool IsUpdateKindChanged => UpdateKindFilter == "changed";
    public bool IsUpdateKindRemoved => UpdateKindFilter == "removed";
    public bool HasVisibleUpdateSections => VisibleUpdateSections.Count > 0;

    public CodexBrowserViewModel(
        OverlayDataPack pack,
        ActivityCatalog catalog,
        IIconCatalog icons,
        Action<string> jumpToEquipment,
        Action<string> selectHeroInShop,
        Action<string>? jumpToSouvenir = null,
        Action? openUncraftedAntiques = null,
        Action? progressChanged = null,
        IReadOnlyList<string>? savedAchievements = null,
        IReadOnlyDictionary<string, int>? savedBlessingDepths = null,
        Action<string>? jumpToAugments = null,
        Action? openEncounters = null)
    {
        _icons = icons;
        _jumpToEquipment = jumpToEquipment;
        _selectHeroInShop = selectHeroInShop;
        _jumpToSouvenir = jumpToSouvenir;
        _jumpToAugments = jumpToAugments;
        _openEncounters = openEncounters;
        _openUncraftedAntiques = openUncraftedAntiques;
        _progressChanged = progressChanged;

        var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        var souvenirByName = (pack.Souvenirs ?? []).ToDictionary(s => s.Name, StringComparer.Ordinal);
        var souvenirById = (pack.Souvenirs ?? []).ToDictionary(s => s.Id, StringComparer.Ordinal);

        // 1. 构建英雄技能强化索引（仅用于英雄详情页展示，不单独开放强化分类总表）
        List<CodexAugmentItem> heroSkillAugments = [];
        foreach (var entry in catalog.Entries.Where(e => e.Kind == "affix").OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            if (ClassifyAugment(entry, catalog) != "英雄技能") continue;
            string poolBadge = entry.Pool?.ToLowerInvariant() switch
            {
                "scepter" => "神杖池",
                "shard" => "魔晶池",
                "eldritch" => "邪异",
                _ => "",
            };
            string targetName = string.Join("、", entry.Targets.Select(t => catalog.Find(t)?.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct());
            var props = (entry.Properties ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p.Label) && p.Values.Length > 0)
                .Select(p =>
                {
                    bool has4 = p.Values.Length >= 4;
                    return new CodexPropertyRow(
                        p.Label,
                        p.Values[0],
                        p.Values.Length > 1 ? p.Values[1] : "—",
                        p.Values.Length > 2 ? p.Values[2] : "—",
                        p.Values.Length > 3 ? p.Values[3] : "—",
                        has4);
                })
                .ToArray();

            heroSkillAugments.Add(new CodexAugmentItem(
                entry.Key,
                entry.Name,
                "英雄技能",
                targetName,
                poolBadge,
                entry.Description ?? "",
                icons.GetIcon(entry.IconKey),
                props,
                $"{entry.Name} {targetName} {poolBadge} {entry.Key}".ToLowerInvariant()));
        }

        // 2. 构建全部英雄详情
        _allHeroes = pack.Heroes.Select(h =>
        {
            CodexEquipmentChip MakeChip(string key, string tag)
            {
                var eq = equipByKey[key];
                return new CodexEquipmentChip(eq.Key, eq.Name, eq.Cost, tag, icons.GetIcon(eq.IconKey));
            }
            var shop = h.ShopItems.Where(equipByKey.ContainsKey).Select(k => MakeChip(k, "商店池")).ToArray();
            var antiques = h.Antiques.Where(equipByKey.ContainsKey).Select(k => MakeChip(k, "直出古董"))
                .Concat(h.ExtraAntiques.Select(x => x.Key).Where(equipByKey.ContainsKey).Select(k => MakeChip(k, "跨池可合")))
                .Concat((h.LtoAntiques ?? []).Where(equipByKey.ContainsKey).Select(k => MakeChip(k, "特惠可合")))
                .DistinctBy(c => c.Key)
                .ToArray();

            CodexSouvenirChip[] MakeSouvenirChips(IReadOnlyList<string>? names, string role) =>
                (names ?? [])
                .Select(n => souvenirByName.TryGetValue(n, out var s) || souvenirById.TryGetValue(n, out s)
                    ? new CodexSouvenirChip(s.Id, s.Name, role, icons.GetIcon(s.IconKey))
                    : new CodexSouvenirChip(n, n, role, null))
                .ToArray();

            var mainSouvenirs = MakeSouvenirChips(h.SouvenirPool, "核心池");
            var flexSouvenirs = MakeSouvenirChips(h.FlexSouvenirPool, "弹性池");

            string slugPrefix = h.Slug + "_";
            var skillAugs = heroSkillAugments
                .Where(a => a.Key.Contains("_" + slugPrefix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.TargetName, StringComparer.Ordinal)
                .ThenBy(a => a.Name, StringComparer.Ordinal)
                .ToArray();

            var baseAbilities = (h.BaseAbilities ?? []).Select(ab =>
            {
                var inlineAugs = skillAugs
                    .Where(a => string.Equals(a.TargetName, ab.Name, StringComparison.Ordinal) ||
                                a.TargetName.Split('、', StringSplitOptions.RemoveEmptyEntries).Contains(ab.Name, StringComparer.Ordinal))
                    .ToArray();

                string[] augStems = inlineAugs
                    .SelectMany(a => a.Properties.Select(p => NormalizeParamStem(p.Label)))
                    .Where(st => st.Length >= 2)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                bool IsParamAugmentable(string label)
                {
                    if (augStems.Length == 0) return false;
                    string stem = NormalizeParamStem(label);
                    return stem.Length >= 2 && augStems.Any(st => st.Contains(stem, StringComparison.Ordinal) || stem.Contains(st, StringComparison.Ordinal));
                }

                string cd = FormatValueSeries(ab.Cd, "秒");
                string baseCd = ab.CdChanged && ab.BaseCd.Count > 0 ? $"原版 {FormatValueSeries(ab.BaseCd, "秒")}" : "";
                string mana = FormatValueSeries(ab.Mana, "");
                string baseMana = ab.ManaChanged && ab.BaseMana.Count > 0 ? $"原版 {FormatValueSeries(ab.BaseMana, "")}" : "";
                var paramRows = ab.Params.Select(p =>
                {
                    string suffix = p.Pct ? "%" : "";
                    string vals = FormatValueSeries(p.Values, suffix);
                    string badge = p.Change switch
                    {
                        "new" => "新增",
                        "modified" => "改动",
                        _ => "",
                    };
                    string baseVals = p.BaseValues.Count > 0 ? $"原版 {FormatValueSeries(p.BaseValues, suffix)}" : "";
                    return new HeroAbilityParamViewModel(p.Label, vals, badge, baseVals, IsParamAugmentable(p.Label));
                }).ToArray();
                return new HeroBaseAbilityViewModel(
                    ab.Key,
                    ab.Name,
                    icons.GetIcon(ab.IconKey),
                    ab.Role switch { "basic" => "基础技能", "innate" => "先天技能", "ultimate" => "终极技能", _ => "" },
                    ab.Behavior,
                    ab.DamageType,
                    ab.Charges,
                    cd,
                    baseCd,
                    mana,
                    baseMana,
                    ab.IsNew,
                    ab.Changed,
                    ab.Lv1Souvenir,
                    ab.Description,
                    ab.Notes,
                    paramRows,
                    inlineAugs);
            }).ToArray();

            return new CodexHeroEntry
            {
                Profile = h,
                Portrait = icons.GetIcon(h.IconKey),
                ShopPool = shop,
                AntiquePool = antiques,
                MainSouvenirPool = mainSouvenirs,
                FlexSouvenirPool = flexSouvenirs,
                BaseAbilities = baseAbilities,
                SkillAugments = skillAugs,
            };
        }).ToArray();

        // 3. 构建永久升级（8×8 技能树）
        List<BlessingNodeViewModel> allNodes = [];
        var tree = pack.BlessingsTree;
        TotalBlessingCogs = tree?.TotalCost ?? 0;
        if (tree is not null)
        {
            foreach (var track in tree.Tracks)
            {
                var nodeVms = track.Nodes
                    .OrderBy(n => n.Col)
                    .ThenBy(n => n.Seq)
                    .Select((n, idx) => new BlessingNodeViewModel
                    {
                        Entry = n,
                        TrackId = track.Id,
                        TrackName = track.Name,
                        TrackStep = idx + 1,
                        Icon = icons.GetIcon(n.IconKey),
                        Attrs = n.Attrs.Where(a => a.Count >= 2).Select(a => new BlessingAttrRow(a[0], a[1])).ToArray(),
                    }).ToArray();
                allNodes.AddRange(nodeVms);
                int savedDepth = savedBlessingDepths is not null && savedBlessingDepths.TryGetValue(track.Id, out int d)
                    ? Math.Clamp(d, 0, nodeVms.Length)
                    : 0;
                BlessingTracks.Add(new BlessingTrackViewModel
                {
                    Id = track.Id,
                    Name = track.Name,
                    TotalCost = track.TotalCost,
                    Nodes = nodeVms,
                    Depth = savedDepth,
                });
            }
        }
        _allBlessings = [.. allNodes];
        TotalBlessingCount = _allBlessings.Length;
        if (_allBlessings.Length > 0) SelectedBlessingNode = _allBlessings[0];
        RecomputeBlessings(notifyPersistence: false);

        // 4. 构建成就列表
        var completedSet = new HashSet<string>(savedAchievements ?? [], StringComparer.Ordinal);
        _allAchievements = (pack.Achievements ?? []).Select(a => new AchievementItemViewModel
        {
            Entry = a,
            IsCompleted = completedSet.Contains(a.Key),
        }).ToArray();
        var antiqueAch = (pack.Achievements ?? []).FirstOrDefault(a => a.Key == "ach_collect_antiques" || a.ReqItems.Count > 0);
        _antiqueAchievementKeys = antiqueAch is { ReqItems.Count: > 0 }
            ? new HashSet<string>(antiqueAch.ReqItems, StringComparer.Ordinal)
            : new HashSet<string>(pack.Equipment.Where(e => e.IsAntique).Select(e => e.Key), StringComparer.Ordinal);
        TotalAchievementCount = _allAchievements.Length;
        RecomputeAchievements();

        // 5. 构建机制与词缀
        var mech = pack.Mechanics;
        Rarities = mech?.Rarities ?? [];
        SocketTools = (mech?.SocketTools ?? [])
            .Select(t => new SocketToolDisplay(t.Key, t.Name, icons.GetIcon(t.IconKey), t.Sections))
            .ToArray();
        CraftsmanNpcs = mech?.EventNpcs ?? [];
        Ascensions = mech?.Ascensions ?? [];
        CogsBonusNote = mech is { CogsBonusPctPerDifficulty: > 0 }
            ? $"每提升 1 级飞升难度，最终结算齿轮奖励增加 +{mech.CogsBonusPctPerDifficulty}%。"
            : "";
        _allElites = [.. (mech?.Elites ?? [])];

        // 6. 构建内容更新记录
        foreach (var upd in pack.GameUpdates ?? [])
        {
            var heroCards = upd.Heroes
                .Select(h => new GameUpdateHeroCardDisplay(h.Name, h.Info, icons.GetIcon(h.IconKey)))
                .ToArray();
            UpdateEntries.Add(new GameUpdateEntryViewModel
            {
                Entry = upd,
                HeroCards = heroCards,
            });
        }
        if (UpdateEntries.Count > 0) SelectedUpdate = UpdateEntries[0];

        // 初始化各页过滤
        ApplyHeroFilter();
        if (FilteredHeroes.Count > 0) SelectHero(FilteredHeroes[0]);
        ApplyBlessingFilter();
        ApplyAchievementFilter();
        ApplyMechanicsFilter();
        RebuildUpdateSections();
    }

    private static string ClassifyAugment(ActivityDefinition entry, ActivityCatalog catalog)
    {
        if (entry.Pool?.Equals("Eldritch", StringComparison.OrdinalIgnoreCase) == true ||
            entry.Key.StartsWith("item_dark_carnival_affix_eldritch_", StringComparison.OrdinalIgnoreCase))
            return "邪异";
        if (entry.Key.StartsWith("item_dark_carnival_affix_event_npc_", StringComparison.OrdinalIgnoreCase))
            return "奇遇";
        if (entry.Key.StartsWith("item_dark_carnival_affix_relic_", StringComparison.OrdinalIgnoreCase) ||
            entry.Targets.Any(t => t.StartsWith("item_dark_carnival_relic_", StringComparison.OrdinalIgnoreCase) || catalog.Find(t)?.Kind == "souvenir"))
            return "纪念品";
        if (entry.Key.StartsWith("item_dark_carnival_affix_item_", StringComparison.OrdinalIgnoreCase) ||
            entry.Key.StartsWith("item_dark_carnival_affix_support_", StringComparison.OrdinalIgnoreCase) ||
            entry.Targets.Length == 0)
            return "物品与镶孔";
        return "英雄技能";
    }

    private static string NormalizeParamStem(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        System.Text.StringBuilder sb = new(text.Length);
        bool inParen = false;
        foreach (char ch in text)
        {
            if (ch is '（' or '(') { inParen = true; continue; }
            if (ch is '）' or ')') { inParen = false; continue; }
            if (inParen || char.IsWhiteSpace(ch) || ch is '：' or ':' or '%' or '/' or '·' or '-' or '+') continue;
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    private static string FormatValueSeries(IReadOnlyList<string> values, string suffix)
    {
        if (values.Count == 0) return "";
        if (values.Count == 1) return values[0] + suffix;
        if (values.All(v => v == values[0])) return values[0] + suffix;
        return string.Join(" / ", values.Select(v => v + suffix));
    }

    private static HeroLevelStatsViewModel? ComputeHeroLevelStats(HeroBaseStats? s, int level)
    {
        if (s is null) return null;
        int lv = Math.Clamp(level, 1, 30);
        double str = s.Str + (lv - 1) * s.StrGain;
        double agi = s.Agi + (lv - 1) * s.AgiGain;
        double intel = s.Int + (lv - 1) * s.IntGain;
        int wStr = (int)Math.Floor(str);
        int wAgi = (int)Math.Floor(agi);
        int wInt = (int)Math.Floor(intel);

        double hp = Math.Round(s.Hp + wStr * 20.0);
        double mp = Math.Round(s.Mp + wInt * 12.0);
        double hpRegen = s.HpRegen + wStr * 0.1;
        double mpRegen = s.MpRegen + wInt * 0.05;
        double attackAttr = s.Primary switch
        {
            "all" => (str + agi + intel) * 0.45,
            "str" => wStr,
            "agi" => wAgi,
            "int" => wInt,
            _ => 0,
        };
        double atkMin = Math.Round(s.AttackMin + attackAttr);
        double atkMax = Math.Round(s.AttackMax + attackAttr);
        double armor = s.Armor + wAgi / 6.0;
        double physResist = 100.0 * 0.06 * armor / (1.0 + 0.06 * Math.Abs(armor));
        double? magicResist = s.MagicResistance is { } mr ? Math.Min(100.0, mr + wInt * 0.125) : null;
        double attackPoints = Math.Min(700.0, s.AttackSpeed + wAgi);
        double attackRate = attackPoints / 100.0 / s.AttackTime;
        double interval = s.AttackTime * 100.0 / attackPoints;

        return new HeroLevelStatsViewModel(
            lv,
            $"{str:0.#}（+{s.StrGain:0.#}/级）",
            $"{agi:0.#}（+{s.AgiGain:0.#}/级）",
            $"{intel:0.#}（+{s.IntGain:0.#}/级）",
            $"{hp:N0}（+{hpRegen:0.0}/秒）",
            $"{mp:N0}（+{mpRegen:0.0}/秒）",
            $"{atkMin:N0}–{atkMax:N0}",
            $"{attackPoints:0} 点 · {attackRate:0.00} 次/秒（{interval:0.00} 秒/次）",
            $"{armor:0.0}（物抗 {physResist:0.0}%）",
            magicResist is { } m ? $"{m:0.0}%" : "—",
            $"移速 {s.Move:0} · 射程 {s.Range:0}（{s.AttackType}）");
    }

    internal void FocusHero(string? heroName, string? section = null)
    {
        if (!IsHeroFocus)
        {
            _browserSection = HeroSectionFilter;
            _browserQuery = HeroQuery;
            _browserHero = SelectedHero;
        }
        IsHeroFocus = true;
        SyncSelectedHero(heroName);
        HeroSectionFilter = section ?? _focusSection;
    }

    internal void LeaveHeroFocus()
    {
        if (!IsHeroFocus) return;
        _focusSection = HeroSectionFilter;
        IsHeroFocus = false;
        HeroQuery = _browserQuery;
        SelectedHero = _browserHero;
        HeroSectionFilter = _browserSection;
    }

    partial void OnIsWideLayoutChanged(bool value) => OnPropertyChanged(nameof(ShowBrowserTabs));
    partial void OnIsHeroFocusChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowBrowserTabs));
        OnActiveTabChanged(ActiveTab);
        OnHeroSectionFilterChanged(HeroSectionFilter);
    }

    partial void OnActiveTabChanged(CodexTabKind value)
    {
        OnPropertyChanged(nameof(IsHeroesTab));
        OnPropertyChanged(nameof(IsBlessingsTab));
        OnPropertyChanged(nameof(IsAchievementsTab));
        OnPropertyChanged(nameof(IsMechanicsTab));
        OnPropertyChanged(nameof(IsUpdatesTab));
    }

    partial void OnHeroQueryChanged(string value) => ApplyHeroFilter();
    partial void OnHeroPreviewLevelChanged(int value)
    {
        int clamped = Math.Clamp(value, 1, 30);
        if (clamped != value) { HeroPreviewLevel = clamped; return; }
        SelectedHeroStats = ComputeHeroLevelStats(SelectedHero?.Profile.BaseStats, clamped);
        OnPropertyChanged(nameof(HasSelectedHeroStats));
    }

    partial void OnHeroSectionFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsOverviewActive));
        OnPropertyChanged(nameof(IsAbilitiesActive));
        OnPropertyChanged(nameof(IsAugmentsActive));
        OnPropertyChanged(nameof(IsPoolsActive));
        OnPropertyChanged(nameof(IsHeroSectionAll));
        OnPropertyChanged(nameof(IsHeroSectionStats));
        OnPropertyChanged(nameof(IsHeroSectionPools));
        OnPropertyChanged(nameof(IsHeroSectionAbilities));
        OnPropertyChanged(nameof(IsHeroSectionAugments));
        OnPropertyChanged(nameof(ShowHeroStats));
        OnPropertyChanged(nameof(ShowHeroPools));
        OnPropertyChanged(nameof(ShowHeroAbilities));
        OnPropertyChanged(nameof(ShowHeroAugments));
    }

    partial void OnSelectedHeroChanged(CodexHeroEntry? oldValue, CodexHeroEntry? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        SelectedHeroStats = ComputeHeroLevelStats(newValue?.Profile.BaseStats, HeroPreviewLevel);
        OnPropertyChanged(nameof(HasSelectedHero));
        OnPropertyChanged(nameof(HasSelectedHeroStats));
    }

    partial void OnBlessingQueryChanged(string value) => ApplyBlessingFilter();
    partial void OnIsBlessingTreeModeChanged(bool value) => OnPropertyChanged(nameof(IsBlessingListMode));
    partial void OnSelectedBlessingNodeChanged(BlessingNodeViewModel? oldValue, BlessingNodeViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelectedBlessingNode));
    }

    partial void OnAchievementQueryChanged(string value) => ApplyAchievementFilter();
    partial void OnAchievementStatusFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsAchStatusAll));
        OnPropertyChanged(nameof(IsAchStatusTodo));
        OnPropertyChanged(nameof(IsAchStatusDone));
        ApplyAchievementFilter();
    }
    partial void OnAchievementGroupFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsAchGroupAll));
        OnPropertyChanged(nameof(IsAchGroupRun));
        OnPropertyChanged(nameof(IsAchGroupCumulative));
        OnPropertyChanged(nameof(IsAchGroupCollection));
        ApplyAchievementFilter();
    }

    partial void OnMechanicsQueryChanged(string value) => ApplyMechanicsFilter();
    partial void OnMechanicsSectionFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsMechSectionAll));
        OnPropertyChanged(nameof(IsMechSectionTools));
        OnPropertyChanged(nameof(IsMechSectionAscensions));
        OnPropertyChanged(nameof(IsMechSectionElites));
        OnPropertyChanged(nameof(ShowMechTools));
        OnPropertyChanged(nameof(ShowMechAscensions));
        OnPropertyChanged(nameof(ShowMechElites));
    }

    partial void OnSelectedUpdateChanged(GameUpdateEntryViewModel? oldValue, GameUpdateEntryViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelectedUpdate));
        RebuildUpdateOwners();
        RebuildUpdateSections();
    }
    partial void OnUpdateKindFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsUpdateKindAll));
        OnPropertyChanged(nameof(IsUpdateKindAdded));
        OnPropertyChanged(nameof(IsUpdateKindChanged));
        OnPropertyChanged(nameof(IsUpdateKindRemoved));
        RebuildUpdateSections();
    }
    partial void OnUpdateOwnerFilterChanged(string value) => RebuildUpdateSections();

    [RelayCommand]
    private void SwitchTab(string? tab)
    {
        if (string.Equals(tab, "Souvenirs", StringComparison.OrdinalIgnoreCase))
        {
            _jumpToSouvenir?.Invoke("");
            return;
        }
        ActiveTab = tab switch
        {
            "Blessings" => CodexTabKind.Blessings,
            "Achievements" => CodexTabKind.Achievements,
            "Mechanics" => CodexTabKind.Mechanics,
            "Updates" => CodexTabKind.Updates,
            _ => CodexTabKind.Heroes,
        };
    }

    // 英雄命令
    [RelayCommand] private void SelectHero(CodexHeroEntry? hero) { if (hero is not null) SelectedHero = hero; }
    [RelayCommand] private void SetHeroSection(string? section) => HeroSectionFilter = string.IsNullOrWhiteSpace(section) ? "All" : section;
    [RelayCommand] private void SetHeroLevelPreset(string? levelText)
    {
        if (int.TryParse(levelText, NumberStyles.None, CultureInfo.InvariantCulture, out int lv))
            HeroPreviewLevel = Math.Clamp(lv, 1, 30);
    }
    [RelayCommand] private void JumpToEquipment(string? equipKey) { if (!string.IsNullOrWhiteSpace(equipKey)) _jumpToEquipment(equipKey); }
    [RelayCommand] private void JumpToSouvenir(string? idOrName)
    {
        if (!string.IsNullOrWhiteSpace(idOrName))
            _jumpToSouvenir?.Invoke(idOrName);
    }
    [RelayCommand] private void OpenHeroInShop() { if (SelectedHero is not null) _selectHeroInShop(SelectedHero.Name); }
    [RelayCommand] private void OpenHeroSouvenirs()
    {
        if (SelectedHero is not null) _jumpToSouvenir?.Invoke("HERO:" + SelectedHero.Name);
    }
    [RelayCommand] private void OpenHeroAugments()
    {
        if (SelectedHero is not null) _jumpToAugments?.Invoke(SelectedHero.Name);
    }
    [RelayCommand] private void OpenEncounters() => _openEncounters?.Invoke();

    public void SyncSelectedHero(string? heroName)
    {
        if (!string.IsNullOrWhiteSpace(heroName))
            SelectHeroByName(heroName);
    }

    public void SelectHeroByName(string? heroName)
    {
        if (string.IsNullOrWhiteSpace(heroName)) return;
        var match = _allHeroes.FirstOrDefault(h => h.Name.Equals(heroName, StringComparison.OrdinalIgnoreCase)
            || h.Profile.InternalName.Equals(heroName, StringComparison.OrdinalIgnoreCase));
        if (match is null) return;
        if (!FilteredHeroes.Contains(match)) HeroQuery = "";
        SelectedHero = match;
    }

    // 永久升级命令
    [RelayCommand] private void SetBlessingViewMode(string? mode) => IsBlessingTreeMode = !string.Equals(mode, "List", StringComparison.OrdinalIgnoreCase);
    [RelayCommand] private void SelectBlessingNode(BlessingNodeViewModel? node) { if (node is not null) SelectedBlessingNode = node; }
    [RelayCommand]
    private void ToggleBlessingNode(BlessingNodeViewModel? node)
    {
        if (node is null) return;
        SelectedBlessingNode = node;
        var track = BlessingTracks.FirstOrDefault(t => t.Id == node.TrackId);
        if (track is null) return;
        track.Depth = track.Depth == node.TrackStep ? node.TrackStep - 1 : node.TrackStep;
        RecomputeBlessings(notifyPersistence: true);
    }

    [RelayCommand]
    private void UnlockAllBlessings()
    {
        foreach (var track in BlessingTracks) track.Depth = track.Nodes.Length;
        RecomputeBlessings(notifyPersistence: true);
    }

    [RelayCommand]
    private void ResetBlessings()
    {
        foreach (var track in BlessingTracks) track.Depth = 0;
        RecomputeBlessings(notifyPersistence: true);
    }

    public IReadOnlyDictionary<string, int> ExportTrackDepths()
    {
        Dictionary<string, int> result = new(StringComparer.Ordinal);
        foreach (var track in BlessingTracks)
        {
            if (track.Depth > 0) result[track.Id] = track.Depth;
        }
        return result;
    }

    private void RecomputeBlessings(bool notifyPersistence)
    {
        int spent = 0;
        int unlocked = 0;
        List<string> bonuses = [];
        foreach (var track in BlessingTracks)
        {
            int trackSpent = 0;
            foreach (var node in track.Nodes)
            {
                bool isUnlocked = node.TrackStep <= track.Depth;
                bool isNext = node.TrackStep == track.Depth + 1;
                node.IsUnlocked = isUnlocked;
                node.IsNextAvailable = isNext;
                node.IsLocked = !isUnlocked && !isNext;
                if (isUnlocked)
                {
                    trackSpent += node.Cost;
                    unlocked++;
                    bonuses.Add($"{track.Name} · {node.ShortName}：{node.Description}");
                }
            }
            track.SpentCost = trackSpent;
            spent += trackSpent;
        }
        SpentBlessingCogs = spent;
        UnlockedBlessingCount = unlocked;
        BlessingProgressText = $"已投入 {spent} / {TotalBlessingCogs} 点 · 已激活 {unlocked} / {TotalBlessingCount} 项";
        OnPropertyChanged(nameof(BlessingProgressPercent));

        ActiveBlessingBonuses.Clear();
        foreach (string line in bonuses) ActiveBlessingBonuses.Add(line);
        OnPropertyChanged(nameof(HasActiveBlessingBonuses));

        if (notifyPersistence) _progressChanged?.Invoke();
    }

    // 成就命令
    [RelayCommand]
    private void ToggleAchievement(AchievementItemViewModel? item)
    {
        if (item is null) return;
        item.IsCompleted = !item.IsCompleted;
        CanUndoClearAchievements = false;
        _clearedAchievementBackup = null;
        RecomputeAchievements();
        ApplyAchievementFilter();
        _progressChanged?.Invoke();
    }

    [RelayCommand] private void SetAchievementStatusFilter(string? status) => AchievementStatusFilter = status is "Todo" or "Done" ? status : "All";
    [RelayCommand] private void SetAchievementGroupFilter(string? group) => AchievementGroupFilter = string.IsNullOrWhiteSpace(group) ? "All" : group;

    [RelayCommand]
    private void ClearAchievements()
    {
        var current = ExportCompletedAchievementKeys().ToArray();
        if (current.Length == 0) return;
        _clearedAchievementBackup = current;
        foreach (var item in _allAchievements) item.IsCompleted = false;
        CanUndoClearAchievements = true;
        RecomputeAchievements();
        ApplyAchievementFilter();
        _progressChanged?.Invoke();
    }

    [RelayCommand]
    private void UndoClearAchievements()
    {
        if (_clearedAchievementBackup is null) return;
        var restore = new HashSet<string>(_clearedAchievementBackup, StringComparer.Ordinal);
        foreach (var item in _allAchievements) item.IsCompleted = restore.Contains(item.Key);
        _clearedAchievementBackup = null;
        CanUndoClearAchievements = false;
        RecomputeAchievements();
        ApplyAchievementFilter();
        _progressChanged?.Invoke();
    }

    [RelayCommand] private void OpenUncraftedAntiques() => _openUncraftedAntiques?.Invoke();

    public void SyncCraftedAntiques(IReadOnlyCollection<string> craftedKeys)
    {
        int count = craftedKeys.Count(k => _antiqueAchievementKeys.Contains(k));
        _craftedAntiqueCount = count;
        int totalAntiques = Math.Max(_antiqueAchievementKeys.Count, 33);
        CraftedAntiqueSummary = $"已打造古董 {count} / {totalAntiques}（成就目标 22）";
        foreach (var ach in _allAchievements.Where(a => a.IsAntiqueCollection))
        {
            int target = ach.Target > 0 ? ach.Target : 22;
            ach.ProgressBadge = $"古董联动：已打造 {count} / {totalAntiques}（目标 {target}）";
        }
    }

    public IReadOnlyList<string> ExportCompletedAchievementKeys() =>
        _allAchievements.Where(a => a.IsCompleted).Select(a => a.Key).ToArray();

    private void RecomputeAchievements()
    {
        int done = _allAchievements.Count(a => a.IsCompleted);
        CompletedAchievementCount = done;
        AchievementProgressPercent = TotalAchievementCount > 0 ? Math.Round(100.0 * done / TotalAchievementCount, 1) : 0;
        AchievementProgressText = $"已完成 {done} / {TotalAchievementCount}（{AchievementProgressPercent:0.#}%）";

        string GroupStat(string g)
        {
            int total = _allAchievements.Count(a => a.Group == g);
            int comp = _allAchievements.Count(a => a.Group == g && a.IsCompleted);
            return $"{g} {comp}/{total}";
        }
        AchievementGroupSummary = $"{GroupStat("单局挑战")} · {GroupStat("累计进度")} · {GroupStat("图鉴收集")}";
        OnPropertyChanged(nameof(AchievementsTabLabel));
    }

    // 机制命令
    [RelayCommand] private void SetMechanicsSection(string? section) => MechanicsSectionFilter = string.IsNullOrWhiteSpace(section) ? "All" : section;

    // 更新命令
    [RelayCommand] private void SelectUpdate(GameUpdateEntryViewModel? update) { if (update is not null) SelectedUpdate = update; }
    [RelayCommand] private void SetUpdateKind(string? kind) => UpdateKindFilter = kind is "added" or "changed" or "removed" ? kind : "All";
    [RelayCommand] private void SetUpdateOwner(string? owner) => UpdateOwnerFilter = string.IsNullOrWhiteSpace(owner) ? "全部" : owner;
    [RelayCommand]
    private void JumpToHeroFromUpdate(string? heroName)
    {
        if (string.IsNullOrWhiteSpace(heroName)) return;
        ActiveTab = CodexTabKind.Heroes;
        SelectHeroByName(heroName);
    }

    private void ApplyHeroFilter()
    {
        var tokens = Tokenize(HeroQuery);
        FilteredHeroes.Clear();
        foreach (var h in _allHeroes)
        {
            if (tokens.Length == 0 || tokens.All(t => h.Profile.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)))
                FilteredHeroes.Add(h);
        }
        if (SelectedHero is null || !FilteredHeroes.Contains(SelectedHero))
            SelectedHero = FilteredHeroes.FirstOrDefault();
    }

    private void ApplyBlessingFilter()
    {
        var tokens = Tokenize(BlessingQuery);
        FilteredBlessingList.Clear();
        foreach (var node in _allBlessings)
        {
            bool match = tokens.Length == 0 || tokens.All(t =>
                node.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                node.TrackName.Contains(t, StringComparison.OrdinalIgnoreCase));
            node.IsSearchDimmed = tokens.Length > 0 && !match;
            if (match) FilteredBlessingList.Add(node);
        }
    }

    private void ApplyAchievementFilter()
    {
        var tokens = Tokenize(AchievementQuery);
        FilteredAchievements.Clear();
        foreach (var ach in _allAchievements)
        {
            if (AchievementStatusFilter == "Todo" && ach.IsCompleted) continue;
            if (AchievementStatusFilter == "Done" && !ach.IsCompleted) continue;
            if (AchievementGroupFilter != "All" && ach.Group != AchievementGroupFilter) continue;
            if (tokens.Length > 0 && !tokens.All(t => ach.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
            FilteredAchievements.Add(ach);
        }
        OnPropertyChanged(nameof(HasFilteredAchievements));
    }

    private void ApplyMechanicsFilter()
    {
        var tokens = Tokenize(MechanicsQuery);
        FilteredElites.Clear();
        foreach (var elite in _allElites)
        {
            if (tokens.Length == 0 || tokens.All(t => elite.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)))
                FilteredElites.Add(elite);
        }
        ElitesSummaryText = $"精英词缀 {FilteredElites.Count} / {_allElites.Length} 条";
    }

    private void RebuildUpdateOwners()
    {
        UpdateOwnerOptions.Clear();
        UpdateOwnerOptions.Add("全部");
        if (SelectedUpdate is null) return;
        foreach (string owner in SelectedUpdate.Entry.Sections
                     .SelectMany(s => s.Objects)
                     .Select(o => o.Owner)
                     .Where(o => !string.IsNullOrWhiteSpace(o))
                     .Distinct(StringComparer.Ordinal)
                     .OrderBy(o => o, StringComparer.Ordinal))
        {
            UpdateOwnerOptions.Add(owner);
        }
        if (!UpdateOwnerOptions.Contains(UpdateOwnerFilter))
            UpdateOwnerFilter = "全部";
    }

    private void RebuildUpdateSections()
    {
        VisibleUpdateSections.Clear();
        if (SelectedUpdate is null) { OnPropertyChanged(nameof(HasVisibleUpdateSections)); return; }

        foreach (var sec in SelectedUpdate.Entry.Sections)
        {
            List<GameUpdateObjectDisplay> objDisplays = [];
            foreach (var obj in sec.Objects)
            {
                if (UpdateOwnerFilter != "全部" && obj.Owner != UpdateOwnerFilter) continue;
                var changes = obj.Changes
                    .Where(c => UpdateKindFilter == "All" || c.Kind == UpdateKindFilter)
                    .Select(c =>
                    {
                        string badge = c.Kind switch
                        {
                            "added" => "新增",
                            "removed" => "移出",
                            _ => "调整",
                        };
                        string detail = !string.IsNullOrWhiteSpace(c.Text)
                            ? c.Text
                            : !string.IsNullOrWhiteSpace(c.Before) && !string.IsNullOrWhiteSpace(c.After)
                                ? $"{c.Before} → {c.After}"
                                : c.After ?? c.Before ?? "";
                        return new GameUpdateChangeDisplay(badge, c.Label, detail, c.Kind == "added", c.Kind == "removed");
                    })
                    .ToArray();
                if (changes.Length == 0) continue;

                IImage? icon = !string.IsNullOrWhiteSpace(obj.IconKey)
                    ? _icons.GetIcon(obj.IconKey)
                    : SelectedUpdate.HeroCards.FirstOrDefault(h => h.Name == obj.Name)?.Portrait;
                objDisplays.Add(new GameUpdateObjectDisplay(changes)
                {
                    Name = obj.Name,
                    Owner = obj.Owner,
                    Icon = icon,
                });
            }

            if (objDisplays.Count == 0) continue;
            string intro = UpdateKindFilter switch
            {
                "added" => sec.IntroAdded,
                "removed" => sec.IntroRemoved,
                "changed" => sec.IntroChanged,
                _ => string.Join(" ", new[] { sec.IntroAdded, sec.IntroChanged, sec.IntroRemoved }.Where(s => !string.IsNullOrWhiteSpace(s))),
            };
            VisibleUpdateSections.Add(new GameUpdateSectionDisplay(sec.Id, sec.Title, intro, objDisplays.Count, objDisplays));
        }
        OnPropertyChanged(nameof(HasVisibleUpdateSections));
    }

    private static string[] Tokenize(string? q) =>
        string.IsNullOrWhiteSpace(q) ? [] : q.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
