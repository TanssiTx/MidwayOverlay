using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed record WorkshopSouvenir(string Id, string Name, string Detail, IImage? Icon, bool Selected)
{
    public string ActionLabel => Selected ? "移除" : "加入";
    public bool HasIcon => Icon is not null;
}

public sealed partial class BuildWorkshopViewModel
{
    private readonly Func<IReadOnlyDictionary<string, int>>? _readBlessings;
    private readonly Action<string>? _selectInitialHero;
    private readonly Dictionary<string, SouvenirGuideEntry> _souvenirs;
    private readonly List<string> _selectedIds = [];
    private readonly Dictionary<string, (BuildLoadout Data, string Name, string? Id, BuildReportOrigin? Origin)> _drafts = [];
    private BuildHeroPool _pool;
    private string? _treeMode, _treeDepths;
    private BuildPlan? _pendingGeneric;
    private bool _shareAfterChoice;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowHeroPicker), nameof(ShowWorkbench), nameof(ShowCompactNav), nameof(ShowSaveBar))]
    private bool _hasWorkshopHero;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowHeroPicker), nameof(ShowWorkbench), nameof(ShowCompactNav), nameof(ShowSaveBar))]
    private bool _choosingHero;
    [ObservableProperty] private string _heroQuery = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowLevelSlider))] private bool _showDetails;
    public bool ShowLevelSlider => IsWideLayout || ShowDetails;
    [ObservableProperty] private string _souvenirQuery = "";
    [ObservableProperty] private bool _showFlex;
    [ObservableProperty] private bool _selectedOnly;
    [ObservableProperty] private IReadOnlyList<WorkshopSouvenir> _souvenirChoices = [];
    [ObservableProperty] private IReadOnlyList<WorkshopSouvenir> _selectedSouvenirs = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPoolWarning))]
    private string _poolWarning = "";

    public bool HasPoolWarning => PoolWarning.Length != 0;
    public bool ShowHeroPicker => !HasWorkshopHero || ChoosingHero;
    public bool ShowWorkbench => !ShowHeroPicker;
    public bool ShowSaveBar => ShowWorkbench && ShowMainSection;
    public bool IsSouvenirLibrary => LibraryMode == "souvenir";
    public bool NoSouvenirs => SouvenirChoices.Count == 0;
    public bool HasSouvenirs => _selectedIds.Count > 0;
    public string SouvenirCount => $"纪念品 {_selectedIds.Count}/12";
    public string TreeLabel => _treeMode switch
    {
        "custom" => $"进度快照 · {_treeDepths!.Sum(c => c - '0')} / 64",
        "full" => "满级 · 64 / 64",
        _ => "不计入"
    };
    public bool TreeOff => _treeMode == null;
    public bool TreeCurrent => _treeMode == "custom";
    public bool TreeFull => _treeMode == "full";
    public IEnumerable<WorkshopHeroOption> FilteredHeroes => WorkshopHeroes.Where(h =>
        h.Hero.SearchKey.Contains(HeroQuery.Trim(), StringComparison.OrdinalIgnoreCase));

    partial void OnHeroQueryChanged(string value) => OnPropertyChanged(nameof(FilteredHeroes));
    [RelayCommand] private void ToggleWorkshopHero() { HeroQuery = ""; ChoosingHero = !ChoosingHero; }
    [RelayCommand] private void ToggleDetails() => ShowDetails = !ShowDetails;

    private bool HasDraft => _linkedPlanId != null || SourceOrigin != null || _treeMode != null || HeroLevel != 1 ||
        HasSouvenirs || _slots.Any(s => s != null) || !string.IsNullOrWhiteSpace(PlanName);

    internal void SyncSelectedHero(HeroPoolProfile? hero)
    {
        if (HasDraft || ChoosingHero) return;
        if (hero is null) { HasWorkshopHero = false; CompactPane = "sockets"; return; }
        SwitchDraft(hero);
    }

    [RelayCommand]
    public void ChooseHero(WorkshopHeroOption option)
    {
        if (!HasWorkshopHero || option != SelectedHero) SwitchDraft(option.Hero);
        ChoosingHero = false;
        _selectInitialHero?.Invoke(option.Name);
    }

    private void SwitchDraft(HeroPoolProfile hero)
    {
        if (_pendingGeneric is { } pending)
        {
            var share = _shareAfterChoice;
            _pendingGeneric = null;
            _shareAfterChoice = false;
            SelectedHero = WorkshopHeroes.First(h => h.Hero == hero);
            HasWorkshopHero = true;
            LoadFromPlan(pending);
            if (share) OpenShare();
            return;
        }
        if (HasWorkshopHero && SelectedHero.Hero == hero) return;
        if (HasWorkshopHero && HasDraft)
            _drafts[SelectedHero.InternalName] = (CurrentLoadout, PlanName, _linkedPlanId, SourceOrigin);
        if (_drafts.Remove(hero.InternalName, out var draft))
            LoadFromLoadout(hero, draft.Data, draft.Name, draft.Id, draft.Origin);
        else
            ApplyLoadoutInternal(hero, new(1, [null, null, null, null, null, null]), "", null);
        _feedbackCallback("", false);
    }

    [RelayCommand]
    private void PreviewTree(string mode)
    {
        _treeDepths = null;
        _treeMode = mode is "custom" or "full" ? mode : null;
        if (_treeMode == "custom")
        {
            var saved = _readBlessings?.Invoke();
            var tracks = _pack.BlessingsTree?.Tracks ?? [];
            _treeDepths = string.Concat(tracks.Select(t => Math.Clamp(saved?.GetValueOrDefault(t.Id) ?? 0, 0, t.Nodes.Count)));
            if (_treeDepths.Length != 8)
            {
                _treeDepths = _treeMode = null;
                _feedbackCallback("图鉴缺少完整的永久升级数据。", true);
            }
        }
        RecalculateAll();
    }

    [RelayCommand] private void SetSouvenirTab(string tab) => ShowFlex = tab == "flex";
    partial void OnShowFlexChanged(bool value) => RebuildSouvenirs();
    partial void OnSouvenirQueryChanged(string value) => RebuildSouvenirs();
    partial void OnSelectedOnlyChanged(bool value) => RebuildPalette();

    [RelayCommand]
    public void ToggleSouvenir(string id)
    {
        if (!_selectedIds.Remove(id))
        {
            if (!HasWorkshopHero || !_pool.HasSouvenir(id) || !_souvenirs.ContainsKey(id))
            { _feedbackCallback("该纪念品不在当前英雄的可选池内。", true); return; }
            if (_selectedIds.Count >= BuildLoadout.MaxSouvenirs)
            { _feedbackCallback("最多选择 12 件纪念品，请先移除一件。", true); return; }
            _selectedIds.Add(id);
        }
        _feedbackCallback("", false);
        RefreshSelections();
        RebuildPalette();
    }

    [RelayCommand] private void ShowLinkedAffixes()
    {
        PaletteQuery = "";
        AffixTab = "souvenir_affix";
        SelectedOnly = true;
        SetLibraryMode("affix");
    }

    private WorkshopSouvenir Describe(string id) => _souvenirs.TryGetValue(id, out var s)
        ? new(id, s.Name, s.Description, _icons?.GetIcon(s.IconKey), _selectedIds.Contains(id))
        : new(id, "未收录的纪念品", "", null, true);

    private void RebuildSouvenirs()
    {
        if (_suppressRecalc) return;
        var hero = SelectedHero.Hero;
        var ids = ShowFlex ? hero.FlexSouvenirPool : hero.SouvenirPool;
        var terms = SouvenirQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        SouvenirChoices = (ids ?? []).Where(id => _souvenirs.TryGetValue(id, out var s) &&
            terms.All(t => s.SearchKey.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                s.Description.Contains(t, StringComparison.OrdinalIgnoreCase))).Select(Describe).ToArray();
        OnPropertyChanged(nameof(NoSouvenirs));
    }

    private void RefreshSelections()
    {
        SelectedSouvenirs = _selectedIds.Select(Describe).ToArray();
        var outside = new List<string>();
        foreach (var slot in _slots.OfType<BuildSlotConfig>())
        {
            if (!_equipByKey.TryGetValue(slot.ItemKey, out var eq) || !_pool.CanEquip(eq))
                outside.Add(eq?.Name ?? "未收录装备");
            foreach (var socket in slot.Sockets.OfType<BuildSocketEntry>())
                if (!_affixById.TryGetValue(socket.AffixId, out var affix) || !_pool.CanSocket(affix))
                    outside.Add(affix?.Name ?? "未收录强化");
        }
        outside.AddRange(SelectedSouvenirs.Where(s => !_pool.HasSouvenir(s.Id)).Select(s => s.Name));
        PoolWarning = outside.Count == 0 ? "" : "保留池外项目：" + string.Join("、", outside.Distinct());
        OnPropertyChanged(nameof(SouvenirCount));
        OnPropertyChanged(nameof(HasSouvenirs));
        OnPropertyChanged(nameof(TreeLabel));
        OnPropertyChanged(nameof(TreeOff));
        OnPropertyChanged(nameof(TreeCurrent));
        OnPropertyChanged(nameof(TreeFull));
        RebuildSouvenirs();
    }
}
