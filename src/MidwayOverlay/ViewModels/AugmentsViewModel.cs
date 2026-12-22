using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed partial class AugmentBucketRowViewModel : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public AugmentBucketKind Kind { get; }
    public string RoleTag { get; }

    [ObservableProperty] private bool _isUnlocked;
    [ObservableProperty] private int _socketedCount;
    [ObservableProperty] private string _weightText = "";
    [ObservableProperty] private string _chanceText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCapBadge))] private bool _isCapped;
    public bool HasCapBadge => IsCapped;
    public string CapBadgeText => "已达上限";
    public bool CanDecrement => SocketedCount > 0;
    public string SocketCountText => $"{SocketedCount} 条";

    partial void OnSocketedCountChanged(int value)
    {
        OnPropertyChanged(nameof(CanDecrement));
        OnPropertyChanged(nameof(SocketCountText));
    }

    public AugmentBucketRowViewModel(string id, string name, AugmentBucketKind kind, string roleTag, bool isUnlocked)
    {
        Id = id;
        Name = name;
        Kind = kind;
        RoleTag = roleTag;
        _isUnlocked = isUnlocked;
    }
}

public sealed partial class AugmentSkillFilterChip : ObservableObject
{
    public string SkillName { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool _isSelected;

    public AugmentSkillFilterChip(string skillName, string label, bool isSelected)
    {
        SkillName = skillName;
        Label = label;
        _isSelected = isSelected;
    }
}

public sealed partial class AugmentCardViewModel : ObservableObject
{
    public required WebAffixEntry Entry { get; init; }
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public string Id => Entry.Id;
    public string Name => Entry.Name;
    public string Category => Entry.Category;
    public string CategoryLabel { get; init; } = "";
    public string HeroName => Entry.Hero ?? "";
    public string TargetName => Entry.Target ?? "";
    public string TargetLabel { get; init; } = "";
    public bool HasTargetLabel => TargetLabel.Length > 0;
    public string BasePool { get; init; } = ""; // "scepter" | "shard" | "eldritch" | ""
    public bool IsRegularHeroSkillDrop { get; init; }
    public string Description => Entry.Description;
    public bool HasDescription => Description.Length > 0;
    public string? RefSouvenirId => Entry.RefSouvenirId;
    public bool HasRefSouvenir => !string.IsNullOrWhiteSpace(RefSouvenirId);
    public string? SouvenirExclusiveHero { get; init; }
    public required IReadOnlySet<string> SouvenirMainHeroes { get; init; }
    public required IReadOnlySet<string> SouvenirFlexHeroes { get; init; }
    public required CodexPropertyRow[] Properties { get; init; }
    public bool HasProperties => Properties.Length > 0;
    public string SearchKey { get; init; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCurrentHeroRole))]
    private string _currentHeroRole = "";
    public bool HasCurrentHeroRole => CurrentHeroRole.Length > 0;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPoolBadge), nameof(IsPoolUnlocked))]
    private string _poolBadge = "";
    public bool HasPoolBadge => PoolBadge.Length > 0;
    public bool IsPoolUnlocked => PoolBadge.Contains("已解锁", StringComparison.Ordinal);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasWeightHint))]
    private string _weightHintText = "";
    public bool HasWeightHint => WeightHintText.Length > 0;

    public bool HasRefreshWeight { get; internal set; }
    public double SortBucketSharePct { get; internal set; }
    public double SortBucketWeight { get; internal set; }
    public double SortEqualAffixSharePct { get; internal set; }
}

public sealed partial class AugmentsViewModel : ObservableObject
{
    private readonly AugmentCardViewModel[] _allAugments;
    private readonly Action<string>? _jumpToSouvenir;
    private readonly Action<string>? _jumpSearchToShop;
    private readonly Action<string>? _jumpSearchToSouvenirs;
    private Func<string, int>? _countShopMatches;
    private Func<string, int>? _countSouvenirMatches;

    private HeroPoolProfile? _activeHero;
    private bool? _hasScepter;
    private bool? _hasShard;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _scope = "All"; // HeroAvailable | HeroSkill | SouvenirAffix | ItemSocket | EventEldritch | All
    [ObservableProperty] private string _selectedSkillFilter = "";
    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasHero), nameof(HeroScopeLabel))] private string? _activeHeroName;
    [ObservableProperty] private int _crossShopMatches;
    [ObservableProperty] private int _crossSouvenirMatches;

    public ObservableCollection<AugmentCardViewModel> FilteredAugments { get; } = [];
    public ObservableCollection<AugmentSkillFilterChip> SkillFilterChips { get; } = [];
    public ObservableCollection<AugmentBucketRowViewModel> BucketWeights { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(WeightPanelToggleLabel))]
    private bool _isWeightPanelOpen;
    public string WeightPanelToggleLabel => IsWeightPanelOpen ? "收起权重推算 ▴" : "刷新权重推算 ▾";

    [ObservableProperty, NotifyPropertyChangedFor(
        nameof(IsRoundBand1To3), nameof(IsRoundBand4To5), nameof(IsRoundBand6To7),
        nameof(IsRoundBand8To9), nameof(IsRoundBand10To11), nameof(IsRoundBand12To13))]
    private int _weightRoundNumber = 1;
    public bool IsRoundBand1To3 => WeightRoundNumber <= 3;
    public bool IsRoundBand4To5 => WeightRoundNumber is >= 4 and <= 5;
    public bool IsRoundBand6To7 => WeightRoundNumber is >= 6 and <= 7;
    public bool IsRoundBand8To9 => WeightRoundNumber is >= 8 and <= 9;
    public bool IsRoundBand10To11 => WeightRoundNumber is >= 10 and <= 11;
    public bool IsRoundBand12To13 => WeightRoundNumber is 12 or 13;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CarrierToggleLabel))]
    private bool _isComponentCarrier;
    public string CarrierToggleLabel => IsComponentCarrier ? "载体：散件孔（100% 专属）" : "载体：独立卷轴（90% 专属 / 10% 通用）";

    private bool _manualShard, _manualScepter;
    public bool CanSetShard => !_hasShard.HasValue;
    public bool CanSetScepter => !_hasScepter.HasValue;
    private bool ShardUnlocked => _hasShard ?? _manualShard;
    private bool ScepterUnlocked => _hasScepter ?? _manualScepter;
    public string ShardToggleLabel => UpgradeLabel("魔晶", ShardUnlocked, CanSetShard);
    public string ScepterToggleLabel => UpgradeLabel("神杖", ScepterUnlocked, CanSetScepter);
    private static string UpgradeLabel(string name, bool unlocked, bool manual) =>
        $"{name}：{(unlocked ? "已解锁" : "未解锁")}（{(manual ? "手动" : "同步")}）";
    [ObservableProperty] private bool _simulateFirstUnlockBonus;
    partial void OnSimulateFirstUnlockBonusChanged(bool value) => RecalculateBucketWeights();

    [ObservableProperty]
    private int _simulatedSouvenirCount;

    [ObservableProperty]
    private string _weightSummaryText = "";

    [ObservableProperty]
    private bool _sortByWeight;

    partial void OnSortByWeightChanged(bool value) => ApplyFilter();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(LegendaryBlessingSourceHint))]
    private bool _hasLegendaryChanceBlessing;

    partial void OnHasLegendaryChanceBlessingChanged(bool value) => RecalculateRarity();

    public string LegendaryBlessingSourceHint =>
        _savedLegendaryChanceBlessing
            ? "护身符第4阶传奇强化翻倍（1% → 2%，已从百科升级进度读取）"
            : "护身符第4阶传奇强化翻倍（基础 1% → 2%）";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanDecrementPityStreak), nameof(ComponentPityStreakText))]
    private int _componentPityStreak;

    partial void OnComponentPityStreakChanged(int value) => RecalculateRarity();

    public bool CanDecrementPityStreak => ComponentPityStreak > 0;
    public string ComponentPityStreakText =>
        $"{ComponentPityStreak} 次（+{ComponentPityStreak * MidwayMechanicsCalculator.ComponentLegendaryPityStepPct:0.0}%）";

    [ObservableProperty] private string _rarityBannerText = "";
    [ObservableProperty] private string _componentCommonTierText = "";
    [ObservableProperty] private string _componentUncommonTierText = "";
    [ObservableProperty] private string _componentRareTierText = "";
    [ObservableProperty] private string _componentLegendaryTierText = "";
    [ObservableProperty] private string _componentRarityNoteText = "";
    [ObservableProperty] private string _scrollCommonTierText = "";
    [ObservableProperty] private string _scrollUncommonTierText = "";
    [ObservableProperty] private string _scrollRareTierText = "";
    [ObservableProperty] private string _scrollLegendaryTierText = "";
    [ObservableProperty] private string _scrollRarityNoteText = "";

    private readonly record struct HeroSkillTargetMeta(bool IsPureUpgrade, bool HasShard, bool HasScepter, bool IsInnate);

    private readonly (string TrackId, int RequiredDepth)? _legendaryBlessingNode;
    private readonly int _droppableItemSocketCount;
    private readonly Dictionary<string, int> _souvenirAffixCountByRef = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Hero, string Target), HeroSkillTargetMeta> _heroTargetMeta = [];
    private bool _blessingInitialized;
    private bool _savedLegendaryChanceBlessing;

    private readonly Dictionary<(string? Hero, string Id), int> _bucketSocketCounts = [];
    private string _bucketModelNote = "";

    public int TotalCount => _allAugments.Length;
    public bool HasHero => !string.IsNullOrWhiteSpace(ActiveHeroName);
    public bool HasQuery => !string.IsNullOrWhiteSpace(Query);
    public bool IsFilteredEmpty => FilteredAugments.Count == 0;
    public bool ShowSkillFilterBar => HasHero && SkillFilterChips.Count > 1 && Scope is "HeroAvailable" or "HeroSkill";
    public string HeroScopeLabel => HasHero ? $"{ActiveHeroName}可用" : "当前英雄";

    public bool IsScopeHeroAvailable => Scope == "HeroAvailable";
    public bool IsScopeHeroSkill => Scope == "HeroSkill";
    public bool IsScopeSouvenirAffix => Scope == "SouvenirAffix";
    public bool IsScopeItemSocket => Scope == "ItemSocket";
    public bool IsScopeEventEldritch => Scope == "EventEldritch";
    public bool IsScopeAll => Scope == "All";

    public bool HasCrossShopMatches => HasQuery && CrossShopMatches > 0;
    public bool HasCrossSouvenirMatches => HasQuery && CrossSouvenirMatches > 0;
    public bool HasAnyCrossMatches => HasCrossShopMatches || HasCrossSouvenirMatches;
    public string CrossShopLabel => $"装备命中 {CrossShopMatches} 项 ›";
    public string CrossSouvenirLabel => $"纪念品命中 {CrossSouvenirMatches} 项 ›";

    public AugmentsViewModel(
        OverlayDataPack pack,
        ActivityCatalog catalog,
        IIconCatalog icons,
        Action<string>? jumpToSouvenir = null,
        Action<string>? jumpSearchToShop = null,
        Action<string>? jumpSearchToSouvenirs = null)
    {
        _jumpToSouvenir = jumpToSouvenir;
        _jumpSearchToShop = jumpSearchToShop;
        _jumpSearchToSouvenirs = jumpSearchToSouvenirs;

        if (pack.BlessingsTree is { } tree)
        {
            foreach (var track in tree.Tracks)
            {
                var ordered = track.Nodes.OrderBy(n => n.Col).ThenBy(n => n.Seq).ToArray();
                for (int i = 0; i < ordered.Length; i++)
                {
                    if (ordered[i].Key.StartsWith("legendary_augment_chance", StringComparison.Ordinal) ||
                        string.Equals(ordered[i].ItemId, "bl-36", StringComparison.Ordinal))
                    {
                        _legendaryBlessingNode = (track.Id, i + 1);
                        break;
                    }
                }
                if (_legendaryBlessingNode.HasValue) break;
            }
        }

        var souvenirById = (pack.Souvenirs ?? []).ToDictionary(s => s.Id, StringComparer.Ordinal);
        HashSet<string> emptySet = new(StringComparer.Ordinal);

        _allAugments = (pack.WebAffixes ?? []).Select(af =>
        {
            string basePool = ResolvePool(af, catalog);
            bool isRegularHeroSkillDrop = IsRegularHeroSkillAffix(af, basePool, catalog);
            SouvenirGuideEntry? sv = !string.IsNullOrWhiteSpace(af.RefSouvenirId)
                ? souvenirById.GetValueOrDefault(af.RefSouvenirId)
                : null;

            IReadOnlySet<string> mainSet = sv is { MainHeroes.Count: > 0 }
                ? new HashSet<string>(sv.MainHeroes, StringComparer.Ordinal)
                : emptySet;
            IReadOnlySet<string> flexSet = sv is { FlexHeroes.Count: > 0 }
                ? new HashSet<string>(sv.FlexHeroes, StringComparer.Ordinal)
                : emptySet;

            string catLabel = af.Category switch
            {
                "hero_skill" => "技能强化",
                "souvenir_affix" => "纪念品词条",
                "item_socket" => "物品与镶孔",
                "event" => "奇遇强化",
                "eldritch" => "邪异强化",
                _ => "强化词条",
            };

            string targetLabel = af.Category switch
            {
                "hero_skill" when !string.IsNullOrWhiteSpace(af.Hero) && !string.IsNullOrWhiteSpace(af.Target) => $"{af.Hero} · {af.Target}",
                "hero_skill" => af.Target ?? af.Hero ?? "",
                "souvenir_affix" when !string.IsNullOrWhiteSpace(af.Target) => $"纪念品 · {af.Target}",
                "eldritch" when af.RequiredAscension is int asc and > 0 => $"难度 {asc + 1}（宫廷小丑）及以上生效",
                "event" => "战斗中奇遇 / 后台交易",
                "item_socket" => "通用物品镶孔",
                _ => af.Target ?? "",
            };

            var props = af.Attrs.Where(r => r.Count >= 2).Select(r =>
            {
                bool has4 = r.Count >= 5;
                return new CodexPropertyRow(
                    r[0],
                    r[1],
                    r.Count > 2 ? r[2] : "—",
                    r.Count > 3 ? r[3] : "—",
                    r.Count > 4 ? r[4] : "—",
                    has4);
            }).ToArray();

            string extraPoolSearch = basePool switch
            {
                "scepter" => "神杖池 a杖 scepter",
                "shard" => "魔晶池 魔晶 shard",
                "eldritch" => "邪异 eldritch",
                _ => "",
            };

            string searchKey = string.Join(' ', new[]
            {
                af.SearchKey,
                af.Name,
                af.Hero ?? "",
                af.Target ?? "",
                catLabel,
                targetLabel,
                extraPoolSearch,
                sv?.Name ?? "",
            }.Where(s => !string.IsNullOrWhiteSpace(s)));

            var card = new AugmentCardViewModel
            {
                Entry = af,
                Icon = icons.GetIcon(af.IconKey),
                CategoryLabel = catLabel,
                TargetLabel = targetLabel,
                BasePool = basePool,
                IsRegularHeroSkillDrop = isRegularHeroSkillDrop,
                SouvenirExclusiveHero = sv?.Hero,
                SouvenirMainHeroes = mainSet,
                SouvenirFlexHeroes = flexSet,
                Properties = props,
                SearchKey = searchKey,
            };
            card.PoolBadge = FormatPoolBadge(basePool, null, null);
            return card;
        }).ToArray();

        _droppableItemSocketCount = _allAugments.Count(a => a.Category == "item_socket" && !a.Entry.DropDisabled);
        foreach (var svGroup in _allAugments
                     .Where(a => a.Category == "souvenir_affix" && !a.Entry.DropDisabled && !string.IsNullOrWhiteSpace(a.RefSouvenirId))
                     .GroupBy(a => a.RefSouvenirId!, StringComparer.Ordinal))
        {
            _souvenirAffixCountByRef[svGroup.Key] = svGroup.Count();
        }
        foreach (var h in pack.Heroes)
        {
            var baseByName = new Dictionary<string, HeroBaseAbilityEntry>(StringComparer.Ordinal);
            foreach (var ab in h.BaseAbilities ?? [])
                baseByName.TryAdd(ab.Name, ab);
            foreach (var g in _allAugments
                         .Where(a => a.IsRegularHeroSkillDrop && string.Equals(a.HeroName, h.Name, StringComparison.Ordinal))
                         .GroupBy(a => a.TargetName.Trim(), StringComparer.Ordinal))
            {
                var parts = g.Key.Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var pools = g.Select(a => a.BasePool).ToHashSet(StringComparer.Ordinal);
                bool pureUpgrade = !pools.Contains("");
                bool innate = !pureUpgrade && parts.Length > 0 &&
                              parts.All(p => baseByName.TryGetValue(p, out var ab) && ab.Role == "innate");
                _heroTargetMeta[(h.Name, g.Key)] = new HeroSkillTargetMeta(
                    pureUpgrade, pools.Contains("shard"), pools.Contains("scepter"), innate);
            }
        }

        RebuildBucketWeights();
        ApplyFilter();
    }

    public void ConfigureCrossSearch(Func<string, int> countShopMatches, Func<string, int> countSouvenirMatches)
    {
        _countShopMatches = countShopMatches;
        _countSouvenirMatches = countSouvenirMatches;
    }

    public void SyncSelectedHero(HeroPoolProfile? hero, GameLiveSnapshot snapshot)
    {
        bool heroChanged = !string.Equals(_activeHero?.Name, hero?.Name, StringComparison.Ordinal);
        bool sameHero = snapshot.HeroInternalName is null || snapshot.HeroInternalName == hero?.InternalName;
        bool? scepter = sameHero ? BuildAdvisor.UpgradeState(BuildAdvisor.Scepter, snapshot) : null;
        bool? shard = sameHero ? BuildAdvisor.UpgradeState(BuildAdvisor.Shard, snapshot) : null;
        bool upgradeChanged = _hasScepter != scepter || _hasShard != shard;

        _activeHero = hero;
        _hasScepter = scepter;
        _hasShard = shard;

        if (upgradeChanged || heroChanged)
        {
            foreach (var item in _allAugments)
                item.PoolBadge = FormatPoolBadge(item.BasePool, _hasScepter, _hasShard);
            NotifyUpgradeToggles();
            if (!heroChanged) RebuildBucketWeights();
        }

        if (!heroChanged) return;

        ActiveHeroName = hero?.Name;
        SelectedSkillFilter = "";
        if (HasHero)
        {
            if (Scope == "All")
                Scope = "HeroAvailable";
        }
        else if (Scope == "HeroAvailable")
        {
            Scope = "All";
        }

        RebuildSkillFilterChips();
        RebuildBucketWeights();
        NotifyScopeProperties();
        ApplyFilter();
    }

    [RelayCommand]
    private void ToggleWeightPanel()
    {
        IsWeightPanelOpen = !IsWeightPanelOpen;
        if (IsWeightPanelOpen) RebuildBucketWeights();
    }

    [RelayCommand]
    public void SetWeightRoundBand(string? roundText)
    {
        if (int.TryParse(roundText, out int round))
        {
            WeightRoundNumber = Math.Clamp(round, 1, 13);
            RecalculateBucketWeights();
        }
    }

    [RelayCommand]
    public void ToggleCarrierMode()
    {
        IsComponentCarrier = !IsComponentCarrier;
        RecalculateBucketWeights();
    }

    [RelayCommand]
    private void ToggleShard()
    {
        if (!CanSetShard) return;
        _manualShard = !_manualShard;
        OnPropertyChanged(nameof(ShardToggleLabel));
        RebuildBucketWeights();
    }

    [RelayCommand]
    private void ToggleScepter()
    {
        if (!CanSetScepter) return;
        _manualScepter = !_manualScepter;
        OnPropertyChanged(nameof(ScepterToggleLabel));
        RebuildBucketWeights();
    }

    private void NotifyUpgradeToggles()
    {
        OnPropertyChanged(nameof(ShardToggleLabel)); OnPropertyChanged(nameof(CanSetShard));
        OnPropertyChanged(nameof(ScepterToggleLabel)); OnPropertyChanged(nameof(CanSetScepter));
    }

    [RelayCommand]
    public void ToggleSortByWeight() => SortByWeight = !SortByWeight;

    [RelayCommand] public void IncrementPityStreak() => ComponentPityStreak = Math.Min(500, ComponentPityStreak + 1);
    [RelayCommand] public void IncrementPityStreak5() => ComponentPityStreak = Math.Min(500, ComponentPityStreak + 5);
    [RelayCommand] public void DecrementPityStreak() => ComponentPityStreak = Math.Max(0, ComponentPityStreak - 1);
    [RelayCommand] public void DecrementPityStreak5() => ComponentPityStreak = Math.Max(0, ComponentPityStreak - 5);
    [RelayCommand] public void ResetPityStreak() => ComponentPityStreak = 0;

    public void SyncSavedBlessingDepths(IReadOnlyDictionary<string, int>? trackDepths)
    {
        bool unlocked = _legendaryBlessingNode is { } req &&
                        trackDepths is not null &&
                        trackDepths.TryGetValue(req.TrackId, out int depth) &&
                        depth >= req.RequiredDepth;
        if (!_blessingInitialized || _savedLegendaryChanceBlessing != unlocked)
        {
            _blessingInitialized = true;
            _savedLegendaryChanceBlessing = unlocked;
            HasLegendaryChanceBlessing = unlocked;
            OnPropertyChanged(nameof(LegendaryBlessingSourceHint));
        }
    }

    internal void ResetMatchSimulation()
    {
        _bucketSocketCounts.Clear();
        _manualShard = _manualScepter = false;
        SimulatedSouvenirCount = 0;
        SimulateFirstUnlockBonus = false;
        WeightRoundNumber = 1;
        ComponentPityStreak = 0;
        HasLegendaryChanceBlessing = _savedLegendaryChanceBlessing;
        NotifyUpgradeToggles();
        RebuildBucketWeights();
    }

    [RelayCommand]
    public void AddSouvenirBucket()
    {
        if (SimulatedSouvenirCount < 6)
        {
            SimulatedSouvenirCount++;
            RebuildBucketWeights();
        }
    }

    [RelayCommand]
    public void RemoveSouvenirBucket()
    {
        if (SimulatedSouvenirCount > 0)
        {
            SimulatedSouvenirCount--;
            RebuildBucketWeights();
        }
    }

    [RelayCommand]
    public void IncrementBucketSocket(AugmentBucketRowViewModel? row)
    {
        if (row is null || !BucketWeights.Contains(row) || !row.IsUnlocked || row.SocketedCount >= 12) return;
        row.SocketedCount++;
        _bucketSocketCounts[(_activeHero?.InternalName, row.Id)] = row.SocketedCount;
        RecalculateBucketWeights();
    }

    [RelayCommand]
    public void DecrementBucketSocket(AugmentBucketRowViewModel? row)
    {
        if (row is null || !BucketWeights.Contains(row) || !row.IsUnlocked || row.SocketedCount <= 0) return;
        row.SocketedCount--;
        _bucketSocketCounts[(_activeHero?.InternalName, row.Id)] = row.SocketedCount;
        RecalculateBucketWeights();
    }

    [RelayCommand]
    public void ResetBucketSockets()
    {
        foreach (var key in _bucketSocketCounts.Keys.Where(k => k.Hero == _activeHero?.InternalName).ToArray())
            _bucketSocketCounts.Remove(key);
        foreach (var row in BucketWeights) row.SocketedCount = 0;
        RecalculateBucketWeights();
    }

    private void RebuildBucketWeights()
    {
        BucketWeights.Clear();
        _bucketModelNote = "";
        void Add(string id, string name, AugmentBucketKind kind, string tag, bool unlocked = true) =>
            BucketWeights.Add(new(id, name, kind, tag, unlocked)
            {
                SocketedCount = _bucketSocketCounts.GetValueOrDefault((_activeHero?.InternalName, id))
            });

        if (_activeHero is { } hero)
        {
            IReadOnlyList<HeroBaseAbilityEntry> baseAbilities = hero.BaseAbilities ?? [];
            var baseByName = new Dictionary<string, (HeroBaseAbilityEntry Ability, int Index)>(StringComparer.Ordinal);
            for (int i = 0; i < baseAbilities.Count; i++)
                baseByName.TryAdd(baseAbilities[i].Name, (baseAbilities[i], i));

            var targetGroups = _allAugments
                .Where(a => a.IsRegularHeroSkillDrop && string.Equals(a.HeroName, hero.Name, StringComparison.Ordinal))
                .GroupBy(a => a.TargetName.Trim(), StringComparer.Ordinal);
            var targets = targetGroups.Select(g =>
            {
                var parts = g.Key.Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                int order = parts.Where(baseByName.ContainsKey).Select(p => baseByName[p].Index).DefaultIfEmpty(int.MaxValue).Min();
                return (Name: g.Key, Parts: parts, Order: order, Pools: g.Select(a => a.BasePool).ToHashSet(StringComparer.Ordinal));
            }).OrderBy(t => !t.Pools.Contains("")).ThenBy(t => t.Order).ThenBy(t => t.Parts.Length).ThenBy(t => t.Name, StringComparer.Ordinal);

            // 一个可镶目标只占一个桶。联合目标用完整目标名作键，同时存在的单技能目标仍独立。
            var covered = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (name, parts, _, pools) in targets)
            {
                covered.UnionWith(parts);
                bool shard = pools.Contains("shard"), scepter = pools.Contains("scepter");
                if (!pools.Contains(""))
                {
                    string upgrade = shard && scepter ? "魔晶或神杖" : shard ? "魔晶技能" : "神杖技能";
                    Add($"upgrade:{name}", name, AugmentBucketKind.ShardOrScepterSkill, upgrade, shard && ShardUnlocked || scepter && ScepterUnlocked);
                    continue;
                }
                bool innate = parts.Length > 0 && parts.All(p => baseByName.TryGetValue(p, out var part) && part.Ability.Role == "innate");
                string tag = innate ? "先天 0.5" : "技能 1.0";
                if (parts.Length > 1) tag += " · 联合目标（模型假设）";
                if (shard) tag += ShardUnlocked ? " · 魔晶词条已开" : " · 魔晶词条未开";
                if (scepter) tag += ScepterUnlocked ? " · 神杖词条已开" : " · 神杖词条未开";
                string id = baseByName.TryGetValue(name, out var single) ? $"skill:{single.Ability.Key}" : $"target:{name}";
                Add(id, name, innate ? AugmentBucketKind.InnateSkill : AugmentBucketKind.RegularSkill, tag);
            }
            var skippedDisplaySkills = baseByName.Keys.Where(name => !covered.Contains(name)).ToArray();
            List<string> notes = [];
            if (skippedDisplaySkills.Length > 0)
                notes.Add($"无可镶词条，未计入：{string.Join('、', skippedDisplaySkills)}");
            if (BucketWeights.Count(r => r.Kind == AugmentBucketKind.RegularSkill) > 4)
                notes.Add("模型假设：派生技能与联合目标按图鉴词条分组");
            _bucketModelNote = string.Join(" · ", notes);
        }
        else
        {
            var defaults = new (string Id, string Name, AugmentBucketKind Kind, string Tag, bool Unlocked)[]
            {
                ("skill:q", "常规技能 Q/W/E/R（示例 1）", AugmentBucketKind.RegularSkill, "技能 1.0", true),
                ("skill:w", "常规技能（示例 2）", AugmentBucketKind.RegularSkill, "技能 1.0", true),
                ("skill:e", "常规技能（示例 3）", AugmentBucketKind.RegularSkill, "技能 1.0", true),
                ("skill:r", "终极技能（示例 4）", AugmentBucketKind.RegularSkill, "技能 1.0", true),
                ("skill:innate", "英雄先天技能", AugmentBucketKind.InnateSkill, "先天 0.5", true),
                ("skill:shard", "魔晶技能示例", AugmentBucketKind.ShardOrScepterSkill, "魔晶技能", ShardUnlocked),
                ("skill:scepter", "神杖技能示例", AugmentBucketKind.ShardOrScepterSkill, "神杖技能", ScepterUnlocked),
            };
            foreach (var d in defaults)
            {
                Add(d.Id, d.Name, d.Kind, d.Tag, d.Unlocked);
            }
        }

        for (int i = 1; i <= SimulatedSouvenirCount; i++)
        {
            string id = $"souvenir:{i}";
            Add(id, $"手录纪念品 {i}", AugmentBucketKind.Souvenir, "纪念品 1.0");
        }

        RecalculateBucketWeights();
    }

    private void RecalculateBucketWeights()
    {
        var inputs = BucketWeights.Select(b => new AugmentBucketInput(
            b.Id,
            b.Name,
            b.Kind,
            b.IsUnlocked,
            b.SocketedCount,
            HasFirstUnlockBonus: b.Kind == AugmentBucketKind.ShardOrScepterSkill && b.IsUnlocked && SimulateFirstUnlockBonus)).ToArray();

        var eval = MidwayMechanicsCalculator.EvaluateAugmentBuckets(inputs, WeightRoundNumber, IsComponentCarrier);
        WeightSummaryText = _bucketModelNote.Length > 0 ? $"{eval.SummaryText} · {_bucketModelNote}" : eval.SummaryText;

        for (int i = 0; i < BucketWeights.Count && i < eval.Buckets.Count; i++)
        {
            var row = BucketWeights[i];
            var res = eval.Buckets[i];
            row.IsCapped = res.IsCapped;
            if (!res.IsUnlocked)
            {
                row.WeightText = "0.00（未解锁）";
                row.ChanceText = "不出池";
            }
            else
            {
                row.WeightText = $"权重 {res.EffectiveWeight:0.00}（占专属 {res.ExclusiveSharePct:0.#}%）";
                row.ChanceText = $"模拟占比 {res.OverallChancePct:0.#}%";
            }
        }

        RecalculateRarity();
        RefreshCardWeights(eval);
        if (SortByWeight)
            ApplyFilter();
    }

    private void RecalculateRarity()
    {
        var eval = MidwayMechanicsCalculator.EvaluateAugmentRarity(HasLegendaryChanceBlessing, ComponentPityStreak);
        ComponentCommonTierText = $"普通 {eval.ComponentCommonPct:0.#}%";
        ComponentUncommonTierText = $"罕见 {eval.ComponentUncommonPct:0.#}%";
        ComponentRareTierText = $"稀有 {eval.ComponentRarePct:0.#}%";
        ComponentLegendaryTierText = $"传说 {eval.ComponentLegendaryPct:0.#}%";
        ComponentRarityNoteText = eval.ComponentSummaryText;

        ScrollCommonTierText = $"普通 {eval.ScrollCommonPct:0.#}%";
        ScrollUncommonTierText = $"罕见 {eval.ScrollUncommonPct:0.#}%";
        ScrollRareTierText = $"稀有 {eval.ScrollRarePct:0.#}%";
        ScrollLegendaryTierText = $"传说 {eval.ScrollLegendaryPct:0.#}%";
        ScrollRarityNoteText = eval.ScrollSummaryText;

        RarityBannerText = IsComponentCarrier
            ? $"当前品级（散件孔）：普通 {eval.ComponentCommonPct:0.#}% · 罕见 {eval.ComponentUncommonPct:0.#}% · 稀有 {eval.ComponentRarePct:0.#}% · 传说 {eval.ComponentLegendaryPct:0.#}%"
              + (eval.ComponentPityStreak > 0 ? $"（含 {eval.ComponentPityStreak} 次保底 +{eval.ComponentPityBonusPct:0.#}%）" : "")
            : $"当前品级（独立卷轴）：普通 {eval.ScrollCommonPct:0.#}% · 罕见 {eval.ScrollUncommonPct:0.#}% · 稀有 {eval.ScrollRarePct:0.#}% · 传说 {eval.ScrollLegendaryPct:0.#}%（整数截断约 {eval.ScrollTruncatedLegendaryPct:0.##}%）";
    }

    private bool IsAffixPoolUnlocked(string basePool) => basePool switch
    {
        "shard" => ShardUnlocked,
        "scepter" => ScepterUnlocked,
        _ => true,
    };

    private static string FormatPct(double pct) => pct is > 0.0 and < 0.1 ? "<0.1" : $"{pct:0.#}";

    private static void SetCardWeight(
        AugmentCardViewModel card,
        bool active,
        double sharePct,
        double weight,
        double eqSharePct,
        string hint)
    {
        card.HasRefreshWeight = active;
        card.SortBucketSharePct = sharePct;
        card.SortBucketWeight = weight;
        card.SortEqualAffixSharePct = eqSharePct;
        card.WeightHintText = hint;
    }

    private void RefreshCardWeights(AugmentPoolEvaluation eval)
    {
        var bucketByTarget = new Dictionary<string, AugmentBucketResult>(StringComparer.Ordinal);
        foreach (var b in eval.Buckets)
        {
            if (b.Kind != AugmentBucketKind.Souvenir)
                bucketByTarget[b.Name] = b;
        }

        var unlockedCountByTarget = new Dictionary<string, int>(StringComparer.Ordinal);
        if (_activeHero is { } activeHero)
        {
            foreach (var a in _allAugments)
            {
                if (!a.IsRegularHeroSkillDrop || !string.Equals(a.HeroName, activeHero.Name, StringComparison.Ordinal))
                    continue;
                if (!IsAffixPoolUnlocked(a.BasePool))
                    continue;
                string targetKey = a.TargetName.Trim();
                unlockedCountByTarget[targetKey] = unlockedCountByTarget.GetValueOrDefault(targetKey) + 1;
            }
        }

        var souvenirBuckets = eval.Buckets
            .Where(b => b.Kind == AugmentBucketKind.Souvenir && b.IsUnlocked)
            .ToArray();

        foreach (var item in _allAugments)
        {
            if (item.Entry.DropDisabled)
            {
                SetCardWeight(item, false, 0, 0, 0, "常规掉落已禁用");
                continue;
            }

            switch (item.Category)
            {
                case "item_socket":
                    if (IsComponentCarrier)
                    {
                        SetCardWeight(item, false, 0, 0, 0, "通用物品池 · 散件孔不出（0%）");
                    }
                    else
                    {
                        int count = Math.Max(1, _droppableItemSocketCount);
                        double sortShare = _activeHero is not null ? eval.GenericChannelPct : MidwayMechanicsCalculator.AffixRegularWeight;
                        SetCardWeight(
                            item,
                            true,
                            sortShare,
                            1.0,
                            eval.GenericChannelPct / count,
                            $"通用物品池 · 模拟池占比 {FormatPct(eval.GenericChannelPct)}%（独立卷轴槽，共 {count} 类常规词条）");
                    }
                    break;

                case "event":
                    SetCardWeight(item, false, 0, 0, 0, "奇遇与后台事件获取（不进入商店常规刷新池）");
                    break;

                case "eldritch":
                    SetCardWeight(item, false, 0, 0, 0, "高难附带邪异词条（不占用正面强化分桶）");
                    break;

                case "hero_skill":
                    if (!item.IsRegularHeroSkillDrop)
                    {
                        SetCardWeight(item, false, 0, 0, 0, "特殊来源词条（不进入商店常规分桶）");
                        break;
                    }

                    if (_activeHero is { } hero)
                    {
                        if (!string.Equals(item.HeroName, hero.Name, StringComparison.Ordinal))
                        {
                            SetCardWeight(item, false, 0, 0, 0, $"非当前英雄（{item.HeroName}专属）");
                            break;
                        }

                        string targetKey = item.TargetName.Trim();
                        bool affixUnlocked = IsAffixPoolUnlocked(item.BasePool);
                        if (!bucketByTarget.TryGetValue(targetKey, out var res) || !res.IsUnlocked || !affixUnlocked)
                        {
                            string lockReason = item.BasePool == "scepter"
                                ? "需解锁神杖"
                                : item.BasePool == "shard"
                                    ? "需解锁魔晶"
                                    : "未解锁";
                            SetCardWeight(item, false, 0, 0, 0, $"所属桶不出此词条（{lockReason}）");
                        }
                        else
                        {
                            int unlockedCount = Math.Max(1, unlockedCountByTarget.GetValueOrDefault(targetKey, 1));
                            double eqShare = res.OverallChancePct / unlockedCount;
                            string detail = unlockedCount > 1
                                ? $"桶内 {unlockedCount} 条已开，等权参考 {FormatPct(eqShare)}%"
                                : "桶内 1 条已开";
                            SetCardWeight(
                                item,
                                true,
                                res.OverallChancePct,
                                res.EffectiveWeight,
                                eqShare,
                                $"所属桶权重 {res.EffectiveWeight:0.00} · 占专属 {FormatPct(res.ExclusiveSharePct)}% · 模拟桶占比 {FormatPct(res.OverallChancePct)}%（{detail}）");
                        }
                    }
                    else
                    {
                        if (!_heroTargetMeta.TryGetValue((item.HeroName, item.TargetName.Trim()), out var meta))
                            meta = new HeroSkillTargetMeta(item.BasePool is "shard" or "scepter", item.BasePool == "shard", item.BasePool == "scepter", false);

                        bool affixUnlocked = IsAffixPoolUnlocked(item.BasePool);
                        bool groupUnlocked = !meta.IsPureUpgrade || (meta.HasShard && ShardUnlocked) || (meta.HasScepter && ScepterUnlocked);
                        if (!groupUnlocked || !affixUnlocked)
                        {
                            string lockReason = item.BasePool == "scepter" || (meta.IsPureUpgrade && meta.HasScepter && !meta.HasShard)
                                ? "需解锁神杖"
                                : item.BasePool == "shard" || (meta.IsPureUpgrade && meta.HasShard && !meta.HasScepter)
                                    ? "需解锁魔晶"
                                    : "需解锁魔晶或神杖";
                            SetCardWeight(item, false, 0, 0, 0, $"所属桶不出此词条（{lockReason}）");
                        }
                        else
                        {
                            double baseW = meta.IsPureUpgrade
                                ? MidwayMechanicsCalculator.AffixShardScepterWeight + (SimulateFirstUnlockBonus ? MidwayMechanicsCalculator.AffixShardScepterFirstBonus : 0.0)
                                : meta.IsInnate
                                    ? MidwayMechanicsCalculator.AffixInnateWeight
                                    : MidwayMechanicsCalculator.AffixRegularWeight;
                            string kindLabel = meta.IsPureUpgrade ? "魔晶/神杖" : meta.IsInnate ? "先天" : "技能";
                            SetCardWeight(item, true, baseW, baseW, baseW, $"{kindLabel}初始桶权重 {baseW:0.00}（选英雄后算模拟桶占比）");
                        }
                    }
                    break;

                case "souvenir_affix":
                {
                    int svCount = !string.IsNullOrWhiteSpace(item.RefSouvenirId)
                        ? Math.Max(1, _souvenirAffixCountByRef.GetValueOrDefault(item.RefSouvenirId, 1))
                        : 1;
                    if (_activeHero is { } heroForSv)
                    {
                        bool inPool = string.Equals(item.SouvenirExclusiveHero, heroForSv.Name, StringComparison.Ordinal) ||
                                      item.SouvenirMainHeroes.Contains(heroForSv.Name) ||
                                      item.SouvenirFlexHeroes.Contains(heroForSv.Name);
                        if (!inPool)
                        {
                            SetCardWeight(item, false, 0, 0, 0, $"不在{heroForSv.Name}纪念品池（常规对局不出）");
                        }
                        else if (souvenirBuckets.Length == 0)
                        {
                            SetCardWeight(item, false, 0, 0, 0, "持有该纪念品后入池（初始桶权重 1.00；可在权重推算中手录纪念品数）");
                        }
                        else
                        {
                            double minW = souvenirBuckets.Min(b => b.EffectiveWeight);
                            double maxW = souvenirBuckets.Max(b => b.EffectiveWeight);
                            double maxExcl = souvenirBuckets.Max(b => b.ExclusiveSharePct);
                            double minAll = souvenirBuckets.Min(b => b.OverallChancePct);
                            double maxAll = souvenirBuckets.Max(b => b.OverallChancePct);
                            double eqShare = maxAll / svCount;
                            string hint = Math.Abs(maxW - minW) < 1e-6
                                ? $"若持有该纪念品：桶权重 {maxW:0.00} · 占专属 {FormatPct(maxExcl)}% · 模拟桶占比 {FormatPct(maxAll)}%（{(svCount > 1 ? $"该纪念品 {svCount} 条词条，等权参考 {FormatPct(eqShare)}%" : "该纪念品 1 条词条")}）"
                                : $"若持有该纪念品：桶权重 {minW:0.00}–{maxW:0.00} · 模拟桶占比 {FormatPct(minAll)}%–{FormatPct(maxAll)}%（该纪念品 {svCount} 条词条）";
                            SetCardWeight(item, true, maxAll, maxW, eqShare, hint);
                        }
                    }
                    else if (souvenirBuckets.Length == 0)
                    {
                        SetCardWeight(item, false, 0, 0, 0, "持有该纪念品后入池（初始桶权重 1.00；选英雄并手录纪念品后算桶占比）");
                    }
                    else
                    {
                        double maxW = souvenirBuckets.Max(b => b.EffectiveWeight);
                        double maxAll = souvenirBuckets.Max(b => b.OverallChancePct);
                        SetCardWeight(
                            item,
                            true,
                            maxW,
                            maxW,
                            maxW / svCount,
                            $"若持有该纪念品：桶权重 {maxW:0.00} · 示例占比 {FormatPct(maxAll)}%（选英雄后按实际技能池重算）");
                    }
                    break;
                }

                default:
                    SetCardWeight(item, false, 0, 0, 0, "");
                    break;
            }
        }
    }

    public int CountMatches(string query)
    {
        string[] tokens = Tokenize(query);
        if (tokens.Length == 0) return 0;
        return _allAugments.Count(a => tokens.All(t => a.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)));
    }

    public void ApplyExternalQuery(string query)
    {
        IsWeightPanelOpen = false;
        if (HasHero) Scope = "All";
        SelectedSkillFilter = "";
        NotifyScopeProperties();
        Query = query;
    }

    partial void OnQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasQuery));
        ApplyFilter();
        RefreshCrossMatches();
    }

    partial void OnScopeChanged(string value)
    {
        if (value is not ("HeroAvailable" or "HeroSkill"))
            SelectedSkillFilter = "";
        NotifyScopeProperties();
        ApplyFilter();
    }

    partial void OnSelectedSkillFilterChanged(string value)
    {
        foreach (var chip in SkillFilterChips)
            chip.IsSelected = string.Equals(chip.SkillName, value, StringComparison.Ordinal);
        ApplyFilter();
    }

    private void NotifyScopeProperties()
    {
        OnPropertyChanged(nameof(IsScopeHeroAvailable));
        OnPropertyChanged(nameof(IsScopeHeroSkill));
        OnPropertyChanged(nameof(IsScopeSouvenirAffix));
        OnPropertyChanged(nameof(IsScopeItemSocket));
        OnPropertyChanged(nameof(IsScopeEventEldritch));
        OnPropertyChanged(nameof(IsScopeAll));
        OnPropertyChanged(nameof(ShowSkillFilterBar));
    }

    [RelayCommand] private void SetScope(string? scope) => Scope = string.IsNullOrWhiteSpace(scope) ? "All" : scope;
    [RelayCommand] private void ClearQuery() => Query = "";
    [RelayCommand] private void SelectSkillFilter(string? skillName) => SelectedSkillFilter = skillName ?? "";
    [RelayCommand] private void JumpToSouvenir(string? souvenirId)
    {
        if (!string.IsNullOrWhiteSpace(souvenirId))
            _jumpToSouvenir?.Invoke(souvenirId);
    }
    [RelayCommand] private void JumpSearchToShop()
    {
        if (HasQuery) _jumpSearchToShop?.Invoke(Query);
    }
    [RelayCommand] private void JumpSearchToSouvenirs()
    {
        if (HasQuery) _jumpSearchToSouvenirs?.Invoke(Query);
    }

    private void RefreshCrossMatches()
    {
        CrossShopMatches = HasQuery ? (_countShopMatches?.Invoke(Query) ?? 0) : 0;
        CrossSouvenirMatches = HasQuery ? (_countSouvenirMatches?.Invoke(Query) ?? 0) : 0;
        OnPropertyChanged(nameof(HasCrossShopMatches));
        OnPropertyChanged(nameof(HasCrossSouvenirMatches));
        OnPropertyChanged(nameof(HasAnyCrossMatches));
        OnPropertyChanged(nameof(CrossShopLabel));
        OnPropertyChanged(nameof(CrossSouvenirLabel));
    }

    private void RebuildSkillFilterChips()
    {
        SkillFilterChips.Clear();
        if (string.IsNullOrWhiteSpace(ActiveHeroName))
        {
            OnPropertyChanged(nameof(ShowSkillFilterBar));
            return;
        }

        var skillGroups = _allAugments
            .Where(a => a.Category == "hero_skill" && string.Equals(a.HeroName, ActiveHeroName, StringComparison.Ordinal))
            .GroupBy(a => a.TargetName, StringComparer.Ordinal)
            .Where(g => !string.IsNullOrWhiteSpace(g.Key))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToArray();

        if (skillGroups.Length > 0)
        {
            SkillFilterChips.Add(new AugmentSkillFilterChip("", $"全部技能 ({skillGroups.Sum(g => g.Count())})", true));
            foreach (var g in skillGroups)
                SkillFilterChips.Add(new AugmentSkillFilterChip(g.Key, $"{g.Key} ({g.Count()})", false));
        }

        OnPropertyChanged(nameof(ShowSkillFilterBar));
    }

    private void ApplyFilter()
    {
        string? hero = ActiveHeroName;
        string[] tokens = Tokenize(Query);

        List<(AugmentCardViewModel Item, int Rank)> matched = [];
        foreach (var item in _allAugments)
        {
            string heroRole = "";
            int heroRank = 9;
            if (!string.IsNullOrWhiteSpace(hero))
            {
                if (item.Category == "hero_skill" && string.Equals(item.HeroName, hero, StringComparison.Ordinal))
                {
                    heroRole = "本英雄技能";
                    heroRank = 0;
                }
                else if (item.Category == "souvenir_affix")
                {
                    if (string.Equals(item.SouvenirExclusiveHero, hero, StringComparison.Ordinal))
                    {
                        heroRole = "专属纪念品";
                        heroRank = 1;
                    }
                    else if (item.SouvenirMainHeroes.Contains(hero))
                    {
                        heroRole = "核心纪念品";
                        heroRank = 2;
                    }
                    else if (item.SouvenirFlexHeroes.Contains(hero))
                    {
                        heroRole = "弹性纪念品";
                        heroRank = 3;
                    }
                }
                else if (item.Category == "item_socket")
                {
                    heroRole = "通用镶孔";
                    heroRank = 4;
                }
                else if (item.Category is "event" or "eldritch")
                {
                    heroRank = 5;
                }
            }
            item.CurrentHeroRole = heroRole;

            bool scopeOk = Scope switch
            {
                "HeroAvailable" => !string.IsNullOrWhiteSpace(hero)
                    ? heroRank <= 5
                    : true,
                "HeroSkill" => item.Category == "hero_skill" &&
                               (string.IsNullOrWhiteSpace(hero) || string.Equals(item.HeroName, hero, StringComparison.Ordinal)),
                "SouvenirAffix" => item.Category == "souvenir_affix" &&
                                   (string.IsNullOrWhiteSpace(hero) || heroRank is 1 or 2 or 3),
                "ItemSocket" => item.Category == "item_socket",
                "EventEldritch" => item.Category is "event" or "eldritch",
                _ => true,
            };
            if (!scopeOk) continue;

            if (!string.IsNullOrWhiteSpace(SelectedSkillFilter) &&
                !(item.Category == "hero_skill" && string.Equals(item.TargetName, SelectedSkillFilter, StringComparison.Ordinal)))
                continue;

            if (tokens.Length > 0 && !tokens.All(t => item.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)))
                continue;

            matched.Add((item, heroRank));
        }

        if (SortByWeight)
        {
            matched.Sort((a, b) =>
            {
                int cmp = b.Item.HasRefreshWeight.CompareTo(a.Item.HasRefreshWeight);
                if (cmp != 0) return cmp;
                if (a.Item.HasRefreshWeight)
                {
                    cmp = b.Item.SortBucketSharePct.CompareTo(a.Item.SortBucketSharePct);
                    if (cmp != 0) return cmp;
                    cmp = b.Item.SortBucketWeight.CompareTo(a.Item.SortBucketWeight);
                    if (cmp != 0) return cmp;
                    cmp = a.Rank.CompareTo(b.Rank);
                    if (cmp != 0) return cmp;
                    cmp = b.Item.SortEqualAffixSharePct.CompareTo(a.Item.SortEqualAffixSharePct);
                    if (cmp != 0) return cmp;
                }
                else
                {
                    cmp = a.Rank.CompareTo(b.Rank);
                    if (cmp != 0) return cmp;
                }
                cmp = string.CompareOrdinal(a.Item.TargetName, b.Item.TargetName);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Item.Name, b.Item.Name);
            });
        }
        else
        {
            matched.Sort((a, b) =>
            {
                int cmp = a.Rank.CompareTo(b.Rank);
                if (cmp != 0) return cmp;
                cmp = string.CompareOrdinal(a.Item.TargetName, b.Item.TargetName);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Item.Name, b.Item.Name);
            });
        }

        var ordered = matched.Select(m => m.Item).ToArray();
        if (!FilteredAugments.SequenceEqual(ordered))
        {
            FilteredAugments.Clear();
            foreach (var card in ordered)
                FilteredAugments.Add(card);
        }

        string scopeTitle = HasHero && Scope is "HeroAvailable" or "HeroSkill" or "SouvenirAffix"
            ? ActiveHeroName!
            : "全站强化";
        SummaryText = $"{scopeTitle} · {FilteredAugments.Count} / {_allAugments.Length} 条"
            + (SortByWeight ? " · 按权重" : "");
        OnPropertyChanged(nameof(IsFilteredEmpty));
    }

    private static string ResolvePool(WebAffixEntry af, ActivityCatalog catalog)
    {
        if (af.Category == "eldritch") return "eldritch";
        foreach (string key in af.ActivityKeys ?? [])
        {
            var pool = catalog.Find(key)?.Pool?.ToLowerInvariant();
            if (pool is "scepter" or "shard" or "eldritch")
                return pool;
        }
        return "";
    }

    private static bool IsRegularHeroSkillAffix(WebAffixEntry af, string basePool, ActivityCatalog catalog)
    {
        if (af.Category != "hero_skill" || af.DropDisabled || string.IsNullOrWhiteSpace(af.Target))
            return false;
        if (basePool == "eldritch")
            return false;
        foreach (string key in af.ActivityKeys ?? [])
        {
            var def = catalog.Find(key);
            if (def is null) continue;
            if (!string.IsNullOrEmpty(def.Kind) && !def.Kind.Equals("affix", StringComparison.OrdinalIgnoreCase))
                return false;
            if (def.Pool is { Length: > 0 } pool &&
                !pool.Equals("shard", StringComparison.OrdinalIgnoreCase) &&
                !pool.Equals("scepter", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static string FormatPoolBadge(string basePool, bool? hasScepter, bool? hasShard) => basePool switch
    {
        "scepter" => hasScepter == true ? "神杖池 · 已解锁 ✓" : hasScepter == false ? "神杖池 · 需神杖" : "神杖池",
        "shard" => hasShard == true ? "魔晶池 · 已解锁 ✓" : hasShard == false ? "魔晶池 · 需魔晶" : "魔晶池",
        "eldritch" => "邪异",
        _ => "",
    };

    private static string[] Tokenize(string? query) =>
        string.IsNullOrWhiteSpace(query) ? [] : query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
