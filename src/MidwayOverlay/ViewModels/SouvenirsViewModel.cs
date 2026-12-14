using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.ViewModels;

public sealed record SouvenirAffixRow(
    string Id,
    string Name,
    string Description,
    IImage? Icon,
    CodexPropertyRow[] Properties)
{
    public bool HasIcon => Icon is not null;
    public bool HasDescription => Description.Length > 0;
    public bool HasProperties => Properties.Length > 0;
}

public sealed record SouvenirAttrRow(string Label, string Value);

public sealed partial class SouvenirCardViewModel : ObservableObject
{
    public required SouvenirGuideEntry Entry { get; init; }
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public string Id => Entry.Id;
    public string Name => Entry.Name;
    public string EnglishName => Entry.EnglishName;
    public bool HasEnglishName => !string.IsNullOrWhiteSpace(EnglishName);
    public string Description => Entry.Description;
    public required SouvenirAttrRow[] BaseAttrs { get; init; }
    public bool HasBaseAttrs => BaseAttrs.Length > 0;
    public required SouvenirAffixRow[] LinkedAffixes { get; init; }
    public bool HasLinkedAffixes => LinkedAffixes.Length > 0;
    public string AffixCountLabel => LinkedAffixes.Length > 0 ? $"{LinkedAffixes.Length} 条镶嵌词条" : "无专属镶嵌词条";
    public string? ExclusiveHero => Entry.Hero;
    public bool IsHeroExclusive => !string.IsNullOrWhiteSpace(ExclusiveHero);
    public IReadOnlyList<string> MainHeroes => Entry.MainHeroes;
    public IReadOnlyList<string> FlexHeroes => Entry.FlexHeroes;
    public bool HasMainHeroes => MainHeroes.Count > 0;
    public bool HasFlexHeroes => FlexHeroes.Count > 0;
    public string MainHeroesHeading => $"核心纪念品池（{MainHeroes.Count} 位英雄）";
    public string FlexHeroesHeading => $"弹性纪念品池（{FlexHeroes.Count} 位英雄）";
    public string PoolSummary => IsHeroExclusive
        ? $"英雄专属 · {ExclusiveHero}"
        : (MainHeroes.Count, FlexHeroes.Count) switch
        {
            (> 0, > 0) => $"核心 {MainHeroes.Count} · 弹性 {FlexHeroes.Count}",
            (> 0, 0) => $"核心池 {MainHeroes.Count} 英雄",
            (0, > 0) => $"弹性池 {FlexHeroes.Count} 英雄",
            _ => "通用纪念品",
        };

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCurrentHeroRole))] private string _currentHeroRole = "";
    public bool HasCurrentHeroRole => CurrentHeroRole.Length > 0;
}

public sealed partial class SouvenirsViewModel : ObservableObject
{
    private readonly SouvenirCardViewModel[] _allSouvenirs;
    private readonly Dictionary<string, SouvenirCardViewModel> _byId;
    private readonly Dictionary<string, SouvenirCardViewModel> _byName;
    private readonly Action<string> _selectHero;
    private Action<string>? _jumpSearchToShop;
    private Action<string>? _jumpSearchToAugments;
    private Func<string, int>? _countShopMatches;
    private Func<string, int>? _countAugmentMatches;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _poolScope = "All"; // All | HeroPool | MainPool | FlexPool | Exclusive | General
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasHero), nameof(HeroScopeLabel))] private string? _activeHeroName;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedSouvenir), nameof(ShowDetailPane))] private SouvenirCardViewModel? _selectedSouvenir;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowDetailPane))] private bool _isWideLayout;
    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty] private int _crossShopMatches;
    [ObservableProperty] private int _crossAugmentMatches;

    public ObservableCollection<SouvenirCardViewModel> FilteredSouvenirs { get; } = [];
    public bool HasHero => !string.IsNullOrWhiteSpace(ActiveHeroName);
    public bool HasSelectedSouvenir => SelectedSouvenir is not null;
    public bool ShowDetailPane => HasSelectedSouvenir || IsWideLayout;
    public bool HasQuery => !string.IsNullOrWhiteSpace(Query);
    public bool IsFilteredEmpty => FilteredSouvenirs.Count == 0;
    public int TotalCount => _allSouvenirs.Length;
    public string HeroScopeLabel => HasHero ? $"{ActiveHeroName}可用" : "当前英雄";
    public bool HasCrossShopMatches => HasQuery && CrossShopMatches > 0;
    public bool HasCrossAugmentMatches => HasQuery && CrossAugmentMatches > 0;
    public bool HasAnyCrossMatches => HasCrossShopMatches || HasCrossAugmentMatches;
    public string CrossShopLabel => $"装备命中 {CrossShopMatches} 项 ›";
    public string CrossAugmentLabel => $"强化命中 {CrossAugmentMatches} 项 ›";

    public bool IsScopeAll => PoolScope == "All";
    public bool IsScopeHeroPool => PoolScope == "HeroPool";
    public bool IsScopeMainPool => PoolScope == "MainPool";
    public bool IsScopeFlexPool => PoolScope == "FlexPool";
    public bool IsScopeExclusive => PoolScope == "Exclusive";
    public bool IsScopeGeneral => PoolScope == "General";

    public SouvenirsViewModel(OverlayDataPack pack, IIconCatalog icons, Action<string> selectHero)
    {
        _selectHero = selectHero;
        var affixById = (pack.WebAffixes ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);
        _allSouvenirs = (pack.Souvenirs ?? []).Select(s =>
        {
            var linked = s.LinkedAffixIds
                .Where(affixById.ContainsKey)
                .Select(id =>
                {
                    var af = affixById[id];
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
                    return new SouvenirAffixRow(af.Id, af.Name, af.Description, icons.GetIcon(af.IconKey), props);
                })
                .ToArray();

            var baseAttrs = s.Attrs
                .Where(r => r.Count >= 2)
                .Select(r => new SouvenirAttrRow(r[0], string.Join(" / ", r.Skip(1))))
                .ToArray();

            return new SouvenirCardViewModel
            {
                Entry = s,
                Icon = icons.GetIcon(s.IconKey),
                BaseAttrs = baseAttrs,
                LinkedAffixes = linked,
            };
        }).ToArray();

        _byId = _allSouvenirs.ToDictionary(s => s.Id, StringComparer.Ordinal);
        _byName = _allSouvenirs
            .GroupBy(s => s.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        ApplyFilter();
    }

    public void SyncSelectedHero(string? heroName)
    {
        if (string.Equals(ActiveHeroName, heroName, StringComparison.Ordinal)) return;
        ActiveHeroName = heroName;
        if (HasHero)
        {
            if (PoolScope is "All" or "Exclusive" or "General")
                PoolScope = "HeroPool";
        }
        else if (PoolScope is "HeroPool" or "MainPool" or "FlexPool")
        {
            PoolScope = "All";
        }
        NotifyScopeProperties();
        ApplyFilter();
    }

    public void SelectByIdOrName(string idOrName)
    {
        SouvenirCardViewModel? match = _byId.GetValueOrDefault(idOrName) ?? _byName.GetValueOrDefault(idOrName);
        if (match is null) return;
        if (!FilteredSouvenirs.Contains(match))
        {
            Query = "";
            PoolScope = "All";
            NotifyScopeProperties();
            ApplyFilter();
        }
        SelectedSouvenir = match;
    }

    public void ConfigureCrossSearch(
        Func<string, int> countShopMatches,
        Func<string, int> countAugmentMatches,
        Action<string> jumpSearchToShop,
        Action<string> jumpSearchToAugments)
    {
        _countShopMatches = countShopMatches;
        _countAugmentMatches = countAugmentMatches;
        _jumpSearchToShop = jumpSearchToShop;
        _jumpSearchToAugments = jumpSearchToAugments;
    }

    public int CountMatches(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return 0;
        var tokens = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return _allSouvenirs.Count(s => tokens.All(t => s.Entry.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)));
    }

    public void ApplyExternalQuery(string query)
    {
        PoolScope = "All";
        NotifyScopeProperties();
        Query = query;
    }

    partial void OnQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasQuery));
        ApplyFilter();
        CrossShopMatches = HasQuery ? (_countShopMatches?.Invoke(value) ?? 0) : 0;
        CrossAugmentMatches = HasQuery ? (_countAugmentMatches?.Invoke(value) ?? 0) : 0;
        OnPropertyChanged(nameof(HasCrossShopMatches));
        OnPropertyChanged(nameof(HasCrossAugmentMatches));
        OnPropertyChanged(nameof(HasAnyCrossMatches));
        OnPropertyChanged(nameof(CrossShopLabel));
        OnPropertyChanged(nameof(CrossAugmentLabel));
    }

    partial void OnPoolScopeChanged(string value)
    {
        NotifyScopeProperties();
        ApplyFilter();
    }

    partial void OnSelectedSouvenirChanged(SouvenirCardViewModel? oldValue, SouvenirCardViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    private void NotifyScopeProperties()
    {
        OnPropertyChanged(nameof(IsScopeAll));
        OnPropertyChanged(nameof(IsScopeHeroPool));
        OnPropertyChanged(nameof(IsScopeMainPool));
        OnPropertyChanged(nameof(IsScopeFlexPool));
        OnPropertyChanged(nameof(IsScopeExclusive));
        OnPropertyChanged(nameof(IsScopeGeneral));
    }

    [RelayCommand] private void SetScope(string? scope) => PoolScope = string.IsNullOrWhiteSpace(scope) ? "All" : scope;
    [RelayCommand] private void ClearQuery() => Query = "";
    [RelayCommand] private void ToggleSelectSouvenir(SouvenirCardViewModel? card)
    {
        if (card is null) return;
        if (!IsWideLayout && ReferenceEquals(SelectedSouvenir, card))
            SelectedSouvenir = null;
        else
            SelectedSouvenir = card;
    }
    [RelayCommand] private void CloseDetail() => SelectedSouvenir = null;
    [RelayCommand] private void PickHero(string? heroName)
    {
        if (!string.IsNullOrWhiteSpace(heroName)) _selectHero(heroName);
    }
    [RelayCommand] private void JumpSearchToShop()
    {
        if (HasQuery) _jumpSearchToShop?.Invoke(Query);
    }
    [RelayCommand] private void JumpSearchToAugments()
    {
        if (HasQuery) _jumpSearchToAugments?.Invoke(Query);
    }

    private void ApplyFilter()
    {
        string? hero = ActiveHeroName;
        var tokens = string.IsNullOrWhiteSpace(Query)
            ? []
            : Query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        List<SouvenirCardViewModel> matched = [];
        foreach (var s in _allSouvenirs)
        {
            string role = "";
            if (!string.IsNullOrWhiteSpace(hero))
            {
                if (string.Equals(s.ExclusiveHero, hero, StringComparison.Ordinal)) role = "英雄专属";
                else if (s.MainHeroes.Contains(hero, StringComparer.Ordinal)) role = "核心池";
                else if (s.FlexHeroes.Contains(hero, StringComparer.Ordinal)) role = "弹性池";
            }
            s.CurrentHeroRole = role;

            bool scopeOk = PoolScope switch
            {
                "HeroPool" => role.Length > 0,
                "MainPool" => role is "英雄专属" or "核心池",
                "FlexPool" => role == "弹性池",
                "Exclusive" => s.IsHeroExclusive,
                "General" => !s.IsHeroExclusive,
                _ => true,
            };
            if (!scopeOk) continue;

            if (tokens.Length > 0 && !tokens.All(t => s.Entry.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase)))
                continue;

            matched.Add(s);
        }

        // 选中英雄时优先展示：英雄专属 -> 核心池 -> 弹性池 -> 其他
        if (!string.IsNullOrWhiteSpace(hero))
        {
            matched.Sort((a, b) =>
            {
                static int Rank(string r) => r switch { "英雄专属" => 0, "核心池" => 1, "弹性池" => 2, _ => 3 };
                int cmp = Rank(a.CurrentHeroRole).CompareTo(Rank(b.CurrentHeroRole));
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Name, b.Name);
            });
        }

        FilteredSouvenirs.Clear();
        foreach (var item in matched) FilteredSouvenirs.Add(item);

        SummaryText = $"{(HasHero && PoolScope is "HeroPool" or "MainPool" or "FlexPool" ? ActiveHeroName : "全部纪念品")} · {FilteredSouvenirs.Count} / {_allSouvenirs.Length} 件";
        OnPropertyChanged(nameof(IsFilteredEmpty));

        if (SelectedSouvenir is not null && !FilteredSouvenirs.Contains(SelectedSouvenir))
            SelectedSouvenir = IsWideLayout ? FilteredSouvenirs.FirstOrDefault() : null;
        else if (IsWideLayout && SelectedSouvenir is null)
            SelectedSouvenir = FilteredSouvenirs.FirstOrDefault();
    }
}
