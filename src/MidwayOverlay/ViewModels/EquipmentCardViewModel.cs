using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using MidwayOverlay.Models;

namespace MidwayOverlay.ViewModels;

public enum EquipmentSourceKind
{
    ShopPool = 0,
    DirectAntique = 1,
    CrossPoolAntique = 2,
    LtoItem = 3,
    Component = 4,
    LtoCraft = 5,
}

public sealed partial class RecipeComponentViewModel : ObservableObject
{
    public string Key { get; }
    public string Name { get; }
    public int Cost { get; }
    public string CostText => Cost > 0 ? $"{Cost:N0}" : string.Empty;
    public IImage? Icon { get; }
    public bool IsScroll { get; }

    [ObservableProperty]
    private bool _isOwned;

    [ObservableProperty]
    private bool _isInShopShelf;

    public bool ShowShelfHighlight => IsInShopShelf && !IsOwned;

    partial void OnIsOwnedChanged(bool value) => OnPropertyChanged(nameof(ShowShelfHighlight));
    partial void OnIsInShopShelfChanged(bool value) => OnPropertyChanged(nameof(ShowShelfHighlight));

    public RecipeComponentViewModel(string key, string name, int cost, IImage? icon, bool isScroll, bool isOwned)
    {
        Key = key;
        Name = name;
        Cost = cost;
        Icon = icon;
        IsScroll = isScroll;
        _isOwned = isOwned;
    }
}

public sealed partial class ComponentQuickChipViewModel : ObservableObject
{
    public string Key { get; }
    public string Name { get; }
    public bool IsLto { get; }
    public int TargetCount { get; }
    public string TargetCountText => $"→{TargetCount}";
    public IImage? Icon { get; }

    [ObservableProperty]
    private bool _isActive;

    public ComponentQuickChipViewModel(string key, string name, bool isLto, int targetCount, IImage? icon)
    {
        Key = key;
        Name = name;
        IsLto = isLto;
        TargetCount = targetCount;
        Icon = icon;
    }
}

public sealed class TargetLinkViewModel(string key, string name, int cost, IImage? icon)
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    public string CostText { get; } = cost > 0 ? $"{cost:N0}" : string.Empty;
    public IImage? Icon { get; } = icon;
}

public sealed partial class EquipmentCardViewModel : ObservableObject
{
    public EquipmentEntry Entry { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasBuildHint))]
    private string _buildHint = "";
    public bool HasBuildHint => BuildHint.Length > 0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPinnedTargetHint))]
    private string _pinnedTargetHint = "";
    public bool HasPinnedTargetHint => PinnedTargetHint.Length > 0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNextRefreshHint))]
    private string _nextRefreshHint = "";
    public bool HasNextRefreshHint => NextRefreshHint.Length > 0;
    public bool HasCandidateWeight { get; internal set; }
    public double CandidateWeight { get; internal set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShelfButtonLabel))]
    private bool _isOnShopShelf;
    public string ShelfButtonLabel => IsOnShopShelf ? "在售 ✓" : "货架 +";
    public int LeafComponentCount { get; }
    public string LeafComponentsText { get; }
    public bool HasLeafBreakdown => LeafComponentCount > 1 && LeafComponentsText.Length > 0;
    public string LeafCountBadge => $"基础散件 {LeafComponentCount}";
    public string Key => Entry.Key;
    public string Name => Entry.Name;
    public string? VariantSubtitle => Entry.VariantSubtitle;
    public bool HasVariantSubtitle => !string.IsNullOrWhiteSpace(Entry.VariantSubtitle);
    public string Behavior => Entry.Behavior;
    public int Cost => Entry.Cost;
    public string CostText => Entry.UsesReferencePrice() ? Entry.FormatCost() : Entry.Cost > 0 ? $"{Entry.Cost:N0}" : "—";
    public bool IsLto => Entry.IsLto;
    public bool IsAntique => Entry.IsAntique;
    public EquipmentSourceKind SourceKind { get; }
    public string SourceBadge { get; }
    public string? ExtraViaNote { get; }
    public bool HasExtraViaNote => !string.IsNullOrWhiteSpace(ExtraViaNote);
    public IImage? Icon { get; }
    private readonly IReadOnlyList<RecipeComponentViewModel>[] _routes;
    private int _routeIndex;
    private int? _preferredRoute;
    public IReadOnlyList<RecipeComponentViewModel> Components => _routes[_routeIndex];
    public IReadOnlyList<RecipeComponentViewModel> AllComponents { get; }
    public bool HasAlternativeRoutes => _routes.Length > 1;
    public string RouteLabel => $"配方 {_routeIndex + 1}/{_routes.Length} ›";
    public string RouteIngredients => string.Join(" + ", Components.GroupBy(c => c.Name)
        .Select(group => group.Count() > 1 ? $"{group.Key} ×{group.Count()}" : group.Key));
    public bool HasRecipe => Components.Count > 0;
    public IReadOnlyList<StatEntry> Stats => Entry.Stats;
    public IReadOnlyList<AbilitySection> Abilities => Entry.Abilities;
    public IReadOnlyList<string> Notes => Entry.Notes;
    public IReadOnlyList<TargetLinkViewModel> BuildsIntoLinks { get; }
    public bool HasBuildsInto => BuildsIntoLinks.Count > 0;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isPinned;

    [ObservableProperty]
    private bool _isCraftedAntique;

    [ObservableProperty]
    private int _remainingGold;

    [ObservableProperty]
    private int _ownedComponentCount;

    [ObservableProperty]
    private bool _canAffordNow;

    public bool HasPartialProgress => OwnedComponentCount > 0 && RemainingGold > 0;
    public bool IsReadyToComplete => HasRecipe && RemainingGold == 0;
    public string RemainingGoldText => Entry.UsesReferencePrice() ? Entry.FormatCost() : RemainingGold > 0 ? $"还差 {RemainingGold:N0} 金" : "配件齐备";
    public string PinButtonLabel => IsPinned ? "取消钉住" : "钉到挂件";
    public string CraftedButtonLabel => IsCraftedAntique ? "已打造 ✓" : "标记已打造";

    public EquipmentCardViewModel(
        EquipmentEntry entry,
        EquipmentSourceKind sourceKind,
        string sourceBadge,
        string? extraViaNote,
        IImage? icon,
        IReadOnlyList<RecipeComponentViewModel> components,
        IReadOnlyList<TargetLinkViewModel> buildsIntoLinks,
        IReadOnlyList<IReadOnlyList<RecipeComponentViewModel>>? alternativeRoutes = null,
        int leafComponentCount = 0,
        string leafComponentsText = "")
    {
        Entry = entry;
        SourceKind = sourceKind;
        SourceBadge = entry.UsesReferencePrice() || (entry.AntiqueAvailability == "recipe" && sourceBadge == "古董") ? entry.AvailabilityLabel()! : sourceBadge;
        ExtraViaNote = extraViaNote;
        Icon = icon;
        _routes = [components, ..alternativeRoutes ?? []];
        AllComponents = HasAlternativeRoutes ? _routes.SelectMany(route => route).DistinctBy(c => c.Key).ToArray() : components;
        BuildsIntoLinks = buildsIntoLinks;
        LeafComponentCount = leafComponentCount;
        LeafComponentsText = leafComponentsText;
        _remainingGold = entry.Cost;
    }

    partial void OnIsPinnedChanged(bool value) => OnPropertyChanged(nameof(PinButtonLabel));
    partial void OnIsCraftedAntiqueChanged(bool value) => OnPropertyChanged(nameof(CraftedButtonLabel));
    partial void OnRemainingGoldChanged(int value)
    {
        OnPropertyChanged(nameof(HasPartialProgress));
        OnPropertyChanged(nameof(IsReadyToComplete));
        OnPropertyChanged(nameof(RemainingGoldText));
    }

    partial void OnOwnedComponentCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasPartialProgress));
    }

    public void RecalculateOwnership(IReadOnlySet<string> ownedKeys, int? currentPlayerGold)
        => RecalculateOwnership(ownedKeys.ToDictionary(key => key, _ => 1), currentPlayerGold);

    public void PreferNextRoute(string? componentKey)
    {
        for (int step = 1; step <= _routes.Length; step++)
        {
            int index = (_routeIndex + step) % _routes.Length;
            if (componentKey is null || _routes[index].Any(c => c.Key == componentKey))
            {
                _preferredRoute = index;
                return;
            }
        }
    }

    public void RecalculateOwnership(IReadOnlyDictionary<string, int> counts, int? currentPlayerGold, string? reverseKey = null)
    {
        if (Components.Count == 0)
        {
            OwnedComponentCount = counts.ContainsKey(Key) ? 1 : 0;
            RemainingGold = OwnedComponentCount > 0 ? 0 : Cost;
            CanAffordNow = !Entry.UsesReferencePrice() && currentPlayerGold.HasValue && currentPlayerGold.Value >= RemainingGold;
            return;
        }

        // 反查只展示包含该散件的路线；未手动指定时选背包补差最少的一条。
        bool restrictRoute = reverseKey is not null && AllComponents.Any(c => c.Key == reverseKey);
        int best = -1, bestCost = int.MaxValue, bestOwned = 0;
        for (int i = 0; i < _routes.Length; i++)
        {
            if (restrictRoute && !_routes[i].Any(c => c.Key == reverseKey)) continue;
            Dictionary<string, int> available = new(counts, StringComparer.Ordinal);
            int owned = 0, cost = 0;
            foreach (var comp in _routes[i])
            {
                var lookupKey = comp.IsScroll && !available.ContainsKey(comp.Key)
                    ? $"item_recipe_{Key["item_".Length..]}" : comp.Key;
                int copies = available.GetValueOrDefault(lookupKey);
                comp.IsOwned = copies > 0;
                if (comp.IsOwned) { available[lookupKey] = copies - 1; owned++; }
                else cost += comp.Cost;
            }
            if (best < 0 || i == _preferredRoute || (best != _preferredRoute && cost < bestCost))
            {
                best = i; bestCost = cost; bestOwned = owned;
            }
        }
        if (_routeIndex != best)
        {
            _routeIndex = best;
            OnPropertyChanged(nameof(Components));
            OnPropertyChanged(nameof(RouteLabel));
            OnPropertyChanged(nameof(RouteIngredients));
        }
        OwnedComponentCount = bestOwned;
        RemainingGold = bestCost;
        CanAffordNow = currentPlayerGold.HasValue && currentPlayerGold.Value >= RemainingGold;
    }
}
