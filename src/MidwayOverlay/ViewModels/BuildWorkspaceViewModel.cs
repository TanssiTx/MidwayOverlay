using System.Collections.Immutable;
using System.Text.Json;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed record BuildChoice(string Key, string Name, string Detail = "", string Search = "", IImage? Icon = null)
{
    public bool HasDetail => Detail.Length != 0;
    public bool HasIcon => Icon is not null;
    public override string ToString() => Name;
}

public sealed record BuildPreviewIcon(string Name, IImage? Icon)
{
    public bool HasIcon => Icon is not null;
}

public sealed record BuildHeroFilterChip(string Key, string Name, int Count, IImage? Portrait, bool IsSelected)
{
    public bool HasPortrait => Portrait is not null;
    public string Label => Key.Length == 0 ? $"全部 ({Count})" : $"{Name} ({Count})";
}

public sealed record SavedBuildRow(BuildPlan Plan, string HeroLabel, bool IsReference, IImage? HeroPortrait = null,
    BuildPreviewIcon[]? PreviewIcons = null, string BreakdownSummary = "")
{
    public string Name => Plan.Name;
    public string ReferenceAction => IsReference ? "取消参考" : "本局参考";
    public bool HasReport => Plan.Origin is not null;
    public string PackageAction => HasReport ? "分享方案和战报" : "导出方案包";
    public bool HasPortrait => HeroPortrait is not null;
    public bool HasLoadout => Plan.Loadout is not null;
    public BuildPreviewIcon[] Icons => PreviewIcons ?? [];
    public bool HasPreviewIcons => Icons.Length > 0;
    public string Caption => BreakdownSummary.Length > 0
        ? $"{HeroLabel} · {BreakdownSummary} · v{Plan.Revision}"
        : $"{HeroLabel}  ·  {Plan.Goals.Length} 项目标  ·  版本 {Plan.Revision}";
}

public sealed record BuildGoalRow(int Index, BuildGoal Goal, string Title, string Caption, IImage? Icon = null, string KindTag = "")
{
    public int Number => Index + 1;
    public bool HasIcon => Icon is not null;
    public bool HasKindTag => KindTag.Length > 0;
}

public sealed record BuildProgressRow(int Index, string Title, string Status, bool Met, bool CanConfirm, bool CanUndo)
{
    public int Number => Index + 1;
}

public sealed partial class BuildWorkspaceViewModel : ObservableObject, IDisposable
{
    private readonly OverlayDataPack _pack;
    private readonly ActivityCatalog _catalog;
    private readonly IIconCatalog? _icons;
    private readonly BuildAdvisor _advisor;
    private readonly BuildLibraryStore _store;
    private BuildLibraryState _state;
    private bool _storeUnavailable;
    private GameLiveSnapshot _live = GameLiveSnapshot.Disconnected;
    private string? _heroKey;
    private BuildAdvice _advice = new([], new(StringComparer.Ordinal));
    private Dictionary<string, string> _hints = new(StringComparer.Ordinal);
    private enum Page { Library, Workshop, Editor, Goal, Shelf, Offer, Picker }
    private Page _page, _returnPage;
    private readonly List<BuildGoal> _draftGoals = [];
    private BuildLoadout? _draftLoadout;
    private BuildReportOrigin? _draftOrigin;
    internal Func<BuildReportOrigin,Task>? ReviewReport { get; set; }
    [RelayCommand] private Task ReviewSource(SavedBuildRow row) =>
        row.Plan.Origin is { } origin && ReviewReport is { } review ? review(origin) : Task.CompletedTask;
    private string? _editId;
    private int _editGoal = -1;
    private string? _pendingDelete;
    private string _pickPurpose = "";
    private int _pickLimit = 60;
    private readonly List<string> _goalKeys = [];
    private string? _carrier;
    private readonly BuildChoice[] _items, _souvenirs, _affixes, _upgrades;
    private BuildWorkshopViewModel? _workshop;
    private HeroPoolProfile? _mainHero;
    private BuildHeroPool? _draftPool;
    private string? _originalHeroKey;
    internal Func<IReadOnlyDictionary<string,int>>? ReadBlessings { get; set; }
    internal Action<string>? SelectInitialHero { get; set; }
    public BuildWorkshopViewModel Workshop => _workshop ??= new(_pack, _catalog, _icons, SaveFromWorkshop, Say,
        _mainHero, ReadBlessings, SelectInitialHero) { IsWideLayout = IsWideLayout };
    internal void SyncSelectedHero(HeroPoolProfile? hero)
    {
        _mainHero = hero;
        _workshop?.SyncSelectedHero(hero);
    }
    internal void EnterWorkshop()
    {
        if (IsLibrary) { Say(); Go(Page.Workshop); }
    }
    internal bool CloseSubpage()
    {
        if (IsPicker) ClosePicker();
        else if (IsGoal) CancelGoal();
        else if (IsOffer) CancelOffer();
        else if (NeedsDeleteConfirmation) CancelDelete();
        else if (ActiveWorkshop is { } w)
        {
            if (w.IsShareOpen) w.CloseShare();
            else if (w.IsImportOpen) w.CloseImport();
            else if (w.ChoosingHero) w.ChoosingHero = false;
            else if (!w.IsWideLayout && !w.IsCompactSockets) w.CompactPane = "sockets";
            else return false;
        }
        else return false;
        return true;
    }
    public BuildWorkshopViewModel? ActiveWorkshop => IsWorkshop ? Workshop : null;
    public BuildPlan? ActivePlan => _state.Reference;
    internal ulong? ReferenceMatchId => _state.MatchId;
    public event Action? ReferenceChanged;
    public event Action? OpenWorkspaceRequested;
    public IReadOnlyList<BuildChoice> Heroes { get; }
    public IReadOnlyList<string> GoalKinds { get; } = ["装备", "纪念品", "强化", "魔晶 / A 杖"];
    public bool IsLibrary => _page == Page.Library;
    public bool IsWorkshop => _page == Page.Workshop;
    public bool IsEditor => _page == Page.Editor;
    public bool IsGoal => _page == Page.Goal;
    public bool IsShelf => _page == Page.Shelf;
    public bool IsOffer => _page == Page.Offer;
    public bool IsPicker => _page == Page.Picker;
    public bool HasReference => ActivePlan is not null;
    public bool NoPlans => Plans.Count == 0;
    public bool HasFilterControls => Plans.Count > 1;
    public bool NoVisiblePlans => Plans.Count > 0 && VisiblePlans.Count == 0;
    public bool EmptyDraft => DraftGoals.Count == 0;
    public bool IsAffixGoal => GoalKindLabel == "强化";
    public bool ShowQuantity => GoalKindLabel != "魔晶 / A 杖";
    public bool HasGoalChoice => _goalKeys.Count > 0;
    public bool HasCarrier => _carrier is not null;
    public bool HasFeedback => !string.IsNullOrEmpty(Feedback);
    public bool NeedsDeleteConfirmation => _pendingDelete is not null;
    public string DeletePrompt => _state.Plans.FirstOrDefault(x => x.Id == _pendingDelete) is { } p
        ? $"删除「{p.Name}」？已存战报里的参考版本仍会保留。" : "";
    public string CarrierLabel => _carrier is null ? "任意载体" : _advisor.Label(_carrier);
    public string EditHeading => _editId is null ? "新建方案" : "编辑方案";
    public string TargetHeading => _editGoal < 0 ? "添加目标" : "编辑目标";
    public string ChooseGoalLabel => _goalKeys.Count == 0 ? "选择目标…" : _advisor.Label(_goalKeys[0]);
    public string HomeCaption => ActivePlan is { } p ? p.Name : "Build 方案";
    public string ReferenceVersion => ActivePlan is { } p ? $"{HeroName(p.HeroKey)} · 版本 {p.Revision}" : "";
    public bool HeroMismatch => ActivePlan?.HeroKey is { } h && _heroKey is not null && _heroKey != h;
    public string HomeSummary => !HasReference ? "选择本局参考" : HeroMismatch ?
        $"此方案适用于{HeroName(ActivePlan!.HeroKey)}" :
        _advice.Goals.FirstOrDefault(g => !g.Met) is { } next ? $"{next.Title} · {next.Status}" : "全部目标已达成";
    public bool ShowExpanded => HasReference && Expanded;
    public bool ShowHomeSummary => HasReference && !Expanded;
    public bool NoPickResults => PickResults.Count == 0;

    [ObservableProperty] private IReadOnlyList<SavedBuildRow> _plans = [];
    [ObservableProperty] private IReadOnlyList<SavedBuildRow> _visiblePlans = [];
    [ObservableProperty] private IReadOnlyList<BuildHeroFilterChip> _heroFilters = [];
    [ObservableProperty] private string _libraryQuery = "";
    [ObservableProperty] private string _libraryHeroFilter = "";
    [ObservableProperty] private bool _isWideLayout;
    [ObservableProperty] private IReadOnlyList<BuildGoalRow> _draftRows = [];
    [ObservableProperty] private IReadOnlyList<BuildProgressRow> _progress = [];
    [ObservableProperty] private IReadOnlyList<BuildChoice> _pickResults = [];
    [ObservableProperty] private IReadOnlyList<BuildChoice> _chosenKeys = [];
    [ObservableProperty] private string _feedback = "";
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private bool _expanded;
    [ObservableProperty] private string _draftName = "";
    [ObservableProperty] private BuildChoice? _draftHero;
    [ObservableProperty] private string _goalKindLabel = "装备";
    [ObservableProperty] private string _quantityText = "1";
    [ObservableProperty] private string _minLevelText = "1";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _pickerTitle = "";
    [ObservableProperty] private bool _hasMoreChoices;

    public IReadOnlyList<BuildGoal> DraftGoals => _draftGoals;
    public BuildWorkspaceViewModel(OverlayDataPack pack, ActivityCatalog catalog, string? directory, IIconCatalog? icons = null, TimeProvider? shelfClock = null)
    {
        _pack = pack; _catalog = catalog; _icons = icons; _advisor = new(pack, catalog); _store = new(directory);
        _shelfClock = shelfClock ?? TimeProvider.System;
        try { _state = _store.Load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            _state = BuildLibraryStore.Empty; _storeUnavailable = true; Say("现有方案无法读取，已保留原文件：" + e.Message, true);
        }
        Heroes = [new("", "通用"), .. pack.Heroes.Select(h => new BuildChoice(h.InternalName, h.Name, h.PrimaryAttr, h.SearchKey, icons?.GetIcon(h.IconKey)))];
        _draftHero = Heroes[0];
        _items = pack.Equipment.Select(x => new BuildChoice(x.Key, x.Name, x.IsAntique ? "古董" : x.IsLto ? "8折特惠" : x.Recipe is null ? "商店物品" : "可合成", x.SearchKey, icons?.GetIcon(x.IconKey))).ToArray();
        _souvenirs = Entries("souvenir"); _affixes = Entries("affix");
        _upgrades = [new(BuildAdvisor.Scepter, "阿哈利姆神杖", "解锁神杖体系", "A杖 Aghanim 神杖", icons?.GetIcon(_catalog.Find("item_ultimate_scepter")?.IconKey)), new(BuildAdvisor.Shard, "阿哈利姆魔晶", "解锁魔晶体系", "Aghanim shard", icons?.GetIcon(_catalog.Find("item_aghanims_shard")?.IconKey))];
        _shelfExpiry.Tick += OnShelfExpired;
        RefreshLibrary(); Refresh(true);
    }
    private BuildChoice[] Entries(string kind) => _catalog.Entries.Where(x => x.Kind == kind).Select(x =>
        new BuildChoice(x.Key, x.Name, kind == "affix" ? string.Join("、", x.Targets.Select(_catalog.Label)) : "纪念品", x.Key, _icons?.GetIcon(x.IconKey))).ToArray();
    private IImage? ResolveIcon(string? key) => key switch
    {
        null or "" => null,
        BuildAdvisor.Scepter => _icons?.GetIcon(_catalog.Find("item_ultimate_scepter")?.IconKey),
        BuildAdvisor.Shard => _icons?.GetIcon(_catalog.Find("item_aghanims_shard")?.IconKey),
        _ => _icons?.GetIcon(_catalog.Find(key)?.IconKey ?? _pack.Equipment.FirstOrDefault(e => e.Key == key)?.IconKey),
    };
    private IImage? HeroPortrait(string? heroKey) => string.IsNullOrEmpty(heroKey)
        ? null
        : _icons?.GetIcon(_pack.Heroes.FirstOrDefault(h => h.InternalName == heroKey)?.IconKey);
    private string HeroName(string? key) => key is null ? "通用" : _pack.Heroes.FirstOrDefault(h => h.InternalName == key)?.Name ?? "未识别的英雄";
    private static BuildGoalKind Kind(string label) => label switch
    {
        "纪念品" => BuildGoalKind.Souvenir,
        "强化" => BuildGoalKind.Affix,
        "魔晶 / A 杖" => BuildGoalKind.Upgrade,
        _ => BuildGoalKind.Equipment
    };
    private static string Label(BuildGoalKind k) => k switch
    {
        BuildGoalKind.Souvenir => "纪念品",
        BuildGoalKind.Affix => "强化",
        BuildGoalKind.Upgrade => "魔晶 / A 杖",
        _ => "装备"
    };
    private string Caption(BuildGoal g) => g.Kind == BuildGoalKind.Affix ?
        $"强化 ×{g.Quantity} · 至少 {g.MinLevel} 级 · " + (g.CarrierKey is null ? "任意载体" : _advisor.Label(g.CarrierKey)) :
        g.Kind == BuildGoalKind.Upgrade ? "满足任一指定体系" : $"{Label(g.Kind)} ×{g.Quantity}";
    private void Say(string message = "", bool error = false) { IsError = error; Feedback = message; }
    partial void OnFeedbackChanged(string value) => OnPropertyChanged(nameof(HasFeedback));
    partial void OnExpandedChanged(bool value)
    { OnPropertyChanged(nameof(ShowExpanded)); OnPropertyChanged(nameof(ShowHomeSummary)); }
    partial void OnPlansChanged(IReadOnlyList<SavedBuildRow> value)
    {
        OnPropertyChanged(nameof(NoPlans));
        OnPropertyChanged(nameof(HasFilterControls));
        ApplyLibraryFilter();
    }
    partial void OnLibraryQueryChanged(string value) => ApplyLibraryFilter();
    partial void OnLibraryHeroFilterChanged(string value) => ApplyLibraryFilter();
    partial void OnIsWideLayoutChanged(bool value) { if (_workshop is not null) _workshop.IsWideLayout = value; }
    [RelayCommand] private void FilterLibraryHero(string? heroKey)
    {
        string target = heroKey ?? "";
        LibraryHeroFilter = LibraryHeroFilter == target && target.Length > 0 ? "" : target;
    }
    private void ApplyLibraryFilter()
    {
        var tokens = LibraryQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        VisiblePlans = Plans.Where(p =>
            (LibraryHeroFilter.Length == 0 || string.Equals(p.Plan.HeroKey ?? "__any__", LibraryHeroFilter, StringComparison.Ordinal)) &&
            (tokens.Length == 0 || tokens.All(t =>
                p.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                p.HeroLabel.Contains(t, StringComparison.OrdinalIgnoreCase))))
            .ToArray();
        OnPropertyChanged(nameof(NoVisiblePlans));
        var counts = Plans.GroupBy(p => p.Plan.HeroKey ?? "__any__", StringComparer.Ordinal)
            .Select(g => new BuildHeroFilterChip(
                g.Key,
                g.Key == "__any__" ? "通用" : HeroName(g.Key),
                g.Count(),
                g.Key == "__any__" ? null : HeroPortrait(g.Key),
                LibraryHeroFilter == g.Key))
            .OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();
        HeroFilters = [new BuildHeroFilterChip("", "全部", Plans.Count, null, LibraryHeroFilter.Length == 0), .. counts];
    }
    partial void OnPickResultsChanged(IReadOnlyList<BuildChoice> value) => OnPropertyChanged(nameof(NoPickResults));
    private void Go(Page page)
    {
        _page = page;
        OnPropertyChanged(nameof(ActiveWorkshop));
        foreach (var prop in new[] { nameof(IsLibrary), nameof(IsWorkshop), nameof(IsEditor), nameof(IsGoal), nameof(IsShelf), nameof(IsOffer), nameof(IsPicker) })
            OnPropertyChanged(prop);
    }
    private bool Save(BuildLibraryState next)
    {
        if (_storeUnavailable) { Say("现有方案文件无法读取，请先检查 builds.json；未覆盖原文件。", true); return false; }
        try { _store.Save(next); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        { Say("未能保存方案：" + e.Message, true); return false; }
        _state = next; return true;
    }
    private void RefreshLibrary() => Plans = _state.Plans.Select(x =>
    {
        var eqGoals = x.Goals.Where(g => g.Kind == BuildGoalKind.Equipment).ToArray();
        var svGoals = x.Goals.Where(g => g.Kind == BuildGoalKind.Souvenir).ToArray();
        var afGoals = x.Goals.Where(g => g.Kind == BuildGoalKind.Affix).ToArray();
        List<string> summaryParts = [];
        int eqCount = eqGoals.Sum(g => g.Quantity);
        int svCount = svGoals.Sum(g => g.Quantity);
        int afCount = afGoals.Sum(g => g.Quantity);
        if (eqCount > 0) summaryParts.Add($"{eqCount} 装备");
        if (svCount > 0) summaryParts.Add($"{svCount} 纪念品");
        if (afCount > 0) summaryParts.Add($"{afCount} 强化");
        if (summaryParts.Count == 0) summaryParts.Add($"{x.Goals.Length} 目标");

        var previewIcons = eqGoals.Concat(svGoals)
            .SelectMany(g => g.Keys.Take(1))
            .Distinct(StringComparer.Ordinal)
            .Take(6)
            .Select(k => new BuildPreviewIcon(_advisor.Label(k), ResolveIcon(k)))
            .Where(i => i.HasIcon)
            .ToArray();

        return new SavedBuildRow(
            x,
            HeroName(x.HeroKey),
            x.Id == ActivePlan?.Id && x.Revision == ActivePlan?.Revision,
            HeroPortrait(x.HeroKey),
            previewIcons,
            string.Join(" · ", summaryParts));
    }).ToArray();

    public string HintFor(string equipmentKey) => _hints.GetValueOrDefault(equipmentKey, "");
    public void UpdateLive(GameLiveSnapshot snapshot, string? selectedHeroKey)
    {
        var hero = snapshot.IsConnected && snapshot.HeroInternalName is { Length: > 0 } liveHero ? liveHero : selectedHeroKey;
        var previous = _live; bool sameHero = hero == _heroKey;
        _live = snapshot; _heroKey = hero;
        if (ActivePlan is not null && snapshot.MatchId is > 0 and var current)
        {
            if (_state.MatchId is > 0 && _state.MatchId != current)
            {
                EndReference(); return;
            }
            if (_state.MatchId is null)
            {
                var bound = _state with { MatchId = current };
                if (!Save(bound)) _state = bound; // 写入失败已提示；本次运行仍须区分前后两局。
            }
        }
        bool changedShelfMatch = HasOffers && _shelfMatchId is > 0 && snapshot.MatchId is > 0 && _shelfMatchId != snapshot.MatchId;
        if (HasOffers && _shelfMatchId is null && snapshot.MatchId is > 0) _shelfMatchId = snapshot.MatchId;
        bool invalidated = changedShelfMatch || IsShelfFresh && (!sameHero || !snapshot.IsConnected && previous.IsConnected ||
            snapshot.HasGameTime && previous.HasGameTime && snapshot.GameTimeSeconds < previous.GameTimeSeconds);
        if (changedShelfMatch) ClearShelfCore();
        else if (invalidated) InvalidateShelf();
        if (!invalidated && (ActivePlan is null && !HasOffers || sameHero && previous.IsConnected == snapshot.IsConnected &&
           previous.HasInventoryData == snapshot.HasInventoryData && previous.HasScepter == snapshot.HasScepter &&
           previous.HasShard == snapshot.HasShard && (_offers.Count == 0 || snapshot.CurrentGold == previous.CurrentGold) &&
           previous.OwnedItemKeys.SequenceEqual(snapshot.OwnedItemKeys))) return;
        Refresh();
    }

    private void Refresh(bool force = false)
    {
        _advice = ActivePlan is { } p && !HeroMismatch ? _advisor.Evaluate(p, _live, _heroKey, _state.ManualCounts) : new([], new(StringComparer.Ordinal));
        var replaced = _advice.Goals.Where(x => x.ObservedCount > 0 &&
            _state.ManualCounts.TryGetValue(x.Index, out var manual) && x.ObservedCount >= manual).ToArray();
        if (replaced.Length > 0)
        {
            var counts = new Dictionary<int,int>(_state.ManualCounts);
            foreach (var row in replaced) counts.Remove(row.Index);
            var nextState = _state with { ManualCounts = counts };
            // 已被实际背包证实的数量不留旧勾选，避免实时来源消失后又恢复为手动持有。
            if (!Save(nextState)) _state = nextState;
        }
        Progress = _advice.Goals.Select(x => new BuildProgressRow(x.Index, x.Title, x.Status, x.Met, x.CanConfirm,
            _state.ManualCounts.GetValueOrDefault(x.Index) > 0)).ToArray();
        var next = _advice.Reasons.ToDictionary(k => k.Key, k => "方案关注 · " + string.Join("；", k.Value.OrderBy(r => r.Kind).Take(2).Select(r => r.Text)), StringComparer.Ordinal);
        RefreshShelfRows(next);
        bool hintsChanged = next.Count != _hints.Count || next.Any(x => _hints.GetValueOrDefault(x.Key) != x.Value);
        _hints = next;
        foreach (var n in new[] { nameof(HasReference), nameof(HomeCaption), nameof(HomeSummary), nameof(HeroMismatch), nameof(ReferenceVersion), nameof(ShowExpanded), nameof(ShowHomeSummary) })
            OnPropertyChanged(n);
        if (force) OnPropertyChanged(nameof(ActivePlan));
        if (force || hintsChanged) ReferenceChanged?.Invoke();
    }

    [RelayCommand] private void OpenWorkspace() { Go(Page.Library); OpenWorkspaceRequested?.Invoke(); }
    [RelayCommand] private void OpenWorkshop() { Say(); Go(Page.Workshop); OpenWorkspaceRequested?.Invoke(); }
    [RelayCommand] private void OpenWorkshopShare() { Say(); Go(Page.Workshop); Workshop.OpenShare(); OpenWorkspaceRequested?.Invoke(); }
    [RelayCommand] private void OpenWorkshopImport() { Say(); Go(Page.Workshop); Workshop.OpenImport(); OpenWorkspaceRequested?.Invoke(); }
    [RelayCommand] private void OpenPlanInWorkshop(SavedBuildRow? row)
    {
        if (row is null) return;
        Say();
        Workshop.LoadFromPlan(row.Plan);
        Go(Page.Workshop);
    }
    [RelayCommand] private void SharePlan(SavedBuildRow? row)
    {
        if (row is null) return;
        Say();
        Workshop.OpenShareForPlan(row.Plan);
        Go(Page.Workshop);
    }
    [RelayCommand] private void OpenDraftInWorkshop()
    {
        if (string.IsNullOrEmpty(DraftHero?.Key) && !Workshop.HasWorkshopHero)
        {
            Workshop.LoadFromPlan(new("draft", 1, DraftName, null, [.. _draftGoals], _draftLoadout, _draftOrigin));
            Go(Page.Workshop);
            return;
        }
        var hero = (!string.IsNullOrEmpty(DraftHero?.Key)
            ? _pack.Heroes.FirstOrDefault(h => h.InternalName == DraftHero.Key)
            : null) ?? Workshop.SelectedHero.Hero;
        var loadout = BuildShareCodec.BuildLoadoutFromPlan(_pack,
            new BuildPlan(_editId ?? "draft", 1, string.IsNullOrWhiteSpace(DraftName) ? hero.Name : DraftName, hero.InternalName, [.. _draftGoals], _draftLoadout));
        Workshop.LoadFromLoadout(hero, loadout, DraftName, null,_draftOrigin);
        Say("已载入可模拟的配装。保存会新建方案，原目标方案不变。");
        Go(Page.Workshop);
    }
    [RelayCommand] private void OpenShelf() { Say(); Go(Page.Shelf); OpenWorkspaceRequested?.Invoke(); }
    [RelayCommand] private void BackToLibrary() { _workshop?.CancelPendingPlan(); CancelDelete(); Say(); Go(Page.Library); }
    [RelayCommand] private void ToggleExpanded() => Expanded = !Expanded;
    [RelayCommand]
    public void EndReference()
    {
        if (ActivePlan is null) return;
        var ended = _state with { Reference = null, MatchId = null, ManualCounts = [] };
        bool saved = Save(ended);
        _state = ended;
        Expanded = false; ClearShelfCore(); RefreshLibrary(); Refresh(true);
        if (saved) Say("已结束本局参考。");
        else Say("本次运行已结束参考；未能写回文件。" + Feedback, true);
    }
    [RelayCommand]
    private void ToggleReference(SavedBuildRow? row)
    {
        if(row is null) return;
        if(ActivePlan?.Id==row.Plan.Id && ActivePlan.Revision==row.Plan.Revision) EndReference();
        else UsePlan(row);
    }

    [RelayCommand]
    public void UsePlan(SavedBuildRow? row)
    {
        if (row is null) return;
        var p = row.Plan;
        if (ActivePlan?.Id == p.Id && ActivePlan.Revision == p.Revision) { Say("已经在参考这个版本。"); return; }
        if (!Save(_state with { Reference = p, MatchId = _live.MatchId is > 0 ? _live.MatchId : null, ManualCounts = [] })) return;
        RefreshLibrary(); Refresh(true); Say($"正在参考「{p.Name}」版本 {p.Revision}。");
    }
    [RelayCommand] private void ConfirmOne(BuildProgressRow? row) => ChangeManual(row, 1);
    [RelayCommand] private void UndoOne(BuildProgressRow? row) => ChangeManual(row, -1);
    private void ChangeManual(BuildProgressRow? row, int delta)
    {
        if (row is null || ActivePlan is not { } p || row.Index < 0 || row.Index >= p.Goals.Length) return;
        var g = p.Goals[row.Index];
        if (g.Kind is not (BuildGoalKind.Souvenir or BuildGoalKind.Affix)) return;
        var progress = _advice.Goals.FirstOrDefault(x => x.Index == row.Index);
        if (progress is null || delta > 0 && !progress.CanConfirm) return;
        var next = new Dictionary<int, int>(_state.ManualCounts);
        int old = next.GetValueOrDefault(row.Index);
        int value = delta > 0 ? Math.Min(g.Quantity, Math.Max(old, progress.ObservedCount) + 1) : Math.Max(0,old-1);
        if (value == old) return;
        if (value <= progress.ObservedCount) next.Remove(row.Index); else next[row.Index] = value;
        if (Save(_state with { ManualCounts = next })) Refresh();
    }

    [RelayCommand] private void NewPlan() => Edit(null, false);
    [RelayCommand] private void EditPlan(SavedBuildRow? row) { if (row is not null) Edit(row.Plan, false); }
    [RelayCommand] private void DuplicatePlan(SavedBuildRow? row) { if (row is not null) Edit(row.Plan, true); }
    private void Edit(BuildPlan? p, bool copy)
    {
        Say(); _editId = copy ? null : p?.Id; _draftOrigin = p?.Origin; _draftLoadout = p?.Loadout; DraftName = p is null ? "" : copy ? p.Name + " 副本" : p.Name;
        _originalHeroKey = p?.HeroKey;
        DraftHero = Heroes.FirstOrDefault(x => x.Key == (p is null ? _mainHero?.InternalName : p.HeroKey)) ?? Heroes[0]; _draftGoals.Clear();
        if (p is not null) _draftGoals.AddRange(p.Goals);
        RedrawDraft(); OnPropertyChanged(nameof(EditHeading)); Go(Page.Editor);
    }
    private void RedrawDraft()
    {
        DraftRows = _draftGoals.Select((g, i) => new BuildGoalRow(
            i, g, _advisor.Title(g), (InDraftPool(g) ? "" : "池外 · ") + Caption(g),
            ResolveIcon(g.Keys.FirstOrDefault()), Label(g.Kind))).ToArray();
        OnPropertyChanged(nameof(EmptyDraft));
    }
    partial void OnDraftHeroChanged(BuildChoice? value)
    {
        var hero = _pack.Heroes.FirstOrDefault(h => h.InternalName == value?.Key);
        _draftPool = hero is null ? null : new(_pack, hero);
        RedrawDraft();
    }
    private bool InDraftPool(BuildGoal g) => _draftPool is null ||
        g.Keys.All(key => _draftPool.CanTarget(g.Kind, key)) &&
        (g.CarrierKey is null || _draftPool.CanTarget(BuildGoalKind.Equipment, g.CarrierKey));
    private bool AllowChoice(string key) => _draftPool is null || _pickPurpose is "offer" or "offeraffix" or "hero" ||
        _draftPool.CanTarget(_pickPurpose == "carrier" ? BuildGoalKind.Equipment : Kind(GoalKindLabel), key);
    [RelayCommand]
    public void SavePlan()
    {
        string name = DraftName.Trim();
        if (name.Length is 0 or > 64 || _draftGoals.Count == 0) { Say("请填写 1–64 字的方案名称，并至少添加一个目标。", true); return; }
        if (_originalHeroKey != DraftHero?.Key && _draftGoals.Any(g => !InDraftPool(g)))
        { Say("请移除标为池外的目标，或改回原英雄。", true); return; }
        var prev = _state.Plans.FirstOrDefault(x => x.Id == _editId);
        var p = new BuildPlan(prev?.Id ?? Guid.NewGuid().ToString("N"), (prev?.Revision ?? 0) + 1, name,
            string.IsNullOrEmpty(DraftHero?.Key) ? null : DraftHero.Key, [.. _draftGoals], _draftLoadout, _draftOrigin,BuildShareCodec.CurrentRevision(_pack));
        var plans = prev is null ? _state.Plans.Add(p) : _state.Plans.Replace(prev, p);
        if (!Save(_state with { Plans = plans })) return;
        RefreshLibrary(); Go(Page.Library); Say(ActivePlan?.Id == p.Id ? $"已保存版本 {p.Revision}；本局仍参考版本 {ActivePlan.Revision}。" : "方案已保存。");
    }

    private BuildPlan? SaveFromWorkshop(HeroPoolProfile hero, BuildLoadout loadout, string? rawName, string? existingId, bool useImmediately)
    {
        var goals = BuildShareCodec.DeriveGoalsFromLoadout(_pack, _catalog, loadout);
        if (goals.IsDefaultOrEmpty)
        {
            Say("请先添加装备或纪念品。", true);
            return null;
        }
        string? firstKey = loadout.Slots.FirstOrDefault(s => s is not null)?.ItemKey;
        string? firstName = firstKey is not null ? _pack.Equipment.FirstOrDefault(e => e.Key == firstKey)?.Name : null;
        string name = (rawName ?? "").Trim();
        if (name.Length == 0) name = firstName is not null ? $"{hero.Name} · {firstName}" : $"{hero.Name} 构筑方案";
        if (name.Length > 64) name = name[..64];

        var prev = existingId is not null ? _state.Plans.FirstOrDefault(x => x.Id == existingId) : null;
        var p = new BuildPlan(prev?.Id ?? Guid.NewGuid().ToString("N"), (prev?.Revision ?? 0) + 1, name, hero.InternalName, goals, loadout, Workshop.SourceOrigin,BuildShareCodec.CurrentRevision(_pack));
        var plans = prev is null ? _state.Plans.Add(p) : _state.Plans.Replace(prev, p);
        if (!Save(_state with { Plans = plans })) return null;
        RefreshLibrary();
        if (useImmediately)
        {
            var row = Plans.FirstOrDefault(r => r.Plan.Id == p.Id);
            if (row is not null) UsePlan(row);
        }
        else
        {
            Say(ActivePlan?.Id == p.Id
                ? $"已保存 6 格方案「{p.Name}」版本 {p.Revision}；本局仍参考版本 {ActivePlan.Revision}。"
                : $"已保存「{p.Name}」版本 {p.Revision}。");
        }
        return p;
    }
    [RelayCommand]
    private void RequestDelete(SavedBuildRow? row)
    {
        if (row is null) return; _pendingDelete = row.Plan.Id; OnPropertyChanged(nameof(NeedsDeleteConfirmation)); OnPropertyChanged(nameof(DeletePrompt)); Say();
    }
    [RelayCommand] private void CancelDelete() { _pendingDelete = null; OnPropertyChanged(nameof(NeedsDeleteConfirmation)); }
    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_pendingDelete is not { } id) return;
        if (!Save(_state with { Plans = _state.Plans.RemoveAll(p => p.Id == id) })) return;
        CancelDelete(); RefreshLibrary(); Say("已删除模板；已引用的方案版本保留。");
    }

    [RelayCommand] private void AddGoal() => Compose(null);
    [RelayCommand] private void QuickAddGoal(string kind)
    {
        Compose(null);
        GoalKindLabel = kind;
        Pick("goal");
    }
    [RelayCommand] private void ChangeGoalKind(string kind) => GoalKindLabel = kind;
    [RelayCommand] private void EditGoal(BuildGoalRow? row) { if (row is not null) Compose(row); }
    private void Compose(BuildGoalRow? row)
    {
        Say(); _editGoal = row?.Index ?? -1; var g = row?.Goal;
        GoalKindLabel = g is null ? "装备" : Label(g.Kind);
        _goalKeys.Clear(); if (g is not null) _goalKeys.AddRange(g.Keys);
        _carrier = g?.CarrierKey; QuantityText = (g?.Quantity ?? 1).ToString(); MinLevelText = (g?.MinLevel ?? 1).ToString();
        DraftChoicesChanged(); OnPropertyChanged(nameof(TargetHeading)); Go(Page.Goal);
    }
    partial void OnGoalKindLabelChanged(string value)
    {
        _goalKeys.Clear(); _carrier = null; QuantityText = "1"; MinLevelText = "1";
        OnPropertyChanged(nameof(IsAffixGoal)); OnPropertyChanged(nameof(ShowQuantity)); DraftChoicesChanged();
    }
    private void DraftChoicesChanged()
    {
        ChosenKeys = _goalKeys.Select(k => new BuildChoice(k, _advisor.Label(k))).ToArray();
        foreach (var n in new[] { nameof(CarrierLabel), nameof(HasCarrier), nameof(HasGoalChoice), nameof(ChooseGoalLabel) }) OnPropertyChanged(n);
    }
    [RelayCommand] private void RemoveChoice(BuildChoice? choice) { if (choice is not null) _goalKeys.Remove(choice.Key); DraftChoicesChanged(); }
    [RelayCommand] private void AnyCarrier() { _carrier = null; DraftChoicesChanged(); }
    [RelayCommand] private void CancelGoal() { Say(); Go(Page.Editor); }
    [RelayCommand]
    private void CommitGoal()
    {
        if (_goalKeys.Count == 0) { Say("请先选择目标。", true); return; }
        if (!int.TryParse(QuantityText, out int qty) || qty is < 1 or > 99) { Say("目标数量须在 1 至 99 之间。", true); return; }
        if (!int.TryParse(MinLevelText, out int level) || level < 1 || level > 99) { Say("最低档位须在 1 至 99 之间。", true); return; }
        var kind = Kind(GoalKindLabel);
        var goal = new BuildGoal(kind, [.. _goalKeys], kind == BuildGoalKind.Upgrade ? 1 : qty, kind == BuildGoalKind.Affix ? level : 1, kind == BuildGoalKind.Affix ? _carrier : null);
        if (!InDraftPool(goal)) { Say("目标或载体不在当前英雄的可选池内。", true); return; }
        var oldKind = _editGoal >= 0 ? _draftGoals[_editGoal].Kind : kind;
        if (_editGoal >= 0) _draftGoals[_editGoal] = goal; else _draftGoals.Add(goal);
        UpdateDraftProjection(oldKind, kind);
        RedrawDraft(); Say(); Go(Page.Editor);
    }
    [RelayCommand] private void MoveEarlier(BuildGoalRow? row) => Move(row, -1);
    [RelayCommand] private void MoveLater(BuildGoalRow? row) => Move(row, 1);
    private void Move(BuildGoalRow? row, int delta)
    {
        if (row is null) return;
        int i = row.Index, j = i + delta; if (i < 0 || i >= _draftGoals.Count || j < 0 || j >= _draftGoals.Count) return;
        (_draftGoals[i], _draftGoals[j]) = (_draftGoals[j], _draftGoals[i]); RedrawDraft();
    }
    [RelayCommand]
    private void RemoveGoal(BuildGoalRow? row)
    {
        if (row is null || row.Index < 0 || row.Index >= _draftGoals.Count) return;
        _draftGoals.RemoveAt(row.Index);
        UpdateDraftProjection(row.Goal.Kind, row.Goal.Kind);
        RedrawDraft();
    }

    private void UpdateDraftProjection(BuildGoalKind before, BuildGoalKind after)
    {
        if (_draftLoadout is not { } original) return;
        if (before == BuildGoalKind.Upgrade && after == BuildGoalKind.Upgrade) return;
        var projected = BuildShareCodec.BuildLoadoutFromPlan(_pack, new("draft", 1, DraftName, DraftHero?.Key, [.. _draftGoals]));
        bool slotsChanged = before is BuildGoalKind.Affix or BuildGoalKind.Equipment || after is BuildGoalKind.Affix or BuildGoalKind.Equipment;
        _draftLoadout = original with { Slots = slotsChanged ? projected.Slots : original.Slots, SouvenirIds = projected.SouvenirIds };
    }

    [RelayCommand]
    private void Pick(string? purpose)
    {
        if (purpose is null) return;
        _returnPage = _page; _pickPurpose = purpose; PickerTitle = purpose switch
        {
            "hero" => "选择方案英雄",
            "carrier" => "选择强化载体",
            "offer" => "选择看到的商品",
            "offeraffix" => "选择商品上的强化",
            _ => "选择" + GoalKindLabel
        };
        _pickLimit = 60; Search = ""; FilterChoices(); Say(); Go(Page.Picker);
    }
    [RelayCommand] private void ClosePicker() { Say(); Go(_returnPage); }
    partial void OnSearchChanged(string value) { _pickLimit = 60; FilterChoices(); }
    [RelayCommand] private void ShowMoreChoices() { _pickLimit += 60; FilterChoices(); }
    private void FilterChoices()
    {
        IEnumerable<BuildChoice> choices = _pickPurpose switch
        {
            "hero" => Heroes,
            "carrier" => _items,
            "offer" => _items.Concat(_souvenirs).Concat(_affixes),
            "offeraffix" => _affixes,
            _ => Kind(GoalKindLabel) switch { BuildGoalKind.Equipment => _items, BuildGoalKind.Affix => _affixes, BuildGoalKind.Souvenir => _souvenirs, _ => _upgrades }
        };
        choices = choices.Where(x => AllowChoice(x.Key));
        var parts = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = choices.Where(x => parts.All(p => x.Name.Contains(p, StringComparison.OrdinalIgnoreCase) || x.Key.Contains(p, StringComparison.OrdinalIgnoreCase)
            || x.Search.Contains(p, StringComparison.OrdinalIgnoreCase) || x.Detail.Contains(p, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(x => parts.Length != 0 && x.Name.Equals(Search, StringComparison.OrdinalIgnoreCase)).Take(_pickLimit + 1).ToArray();
        HasMoreChoices = found.Length > _pickLimit;
        PickResults = HasMoreChoices ? found[.._pickLimit] : found;
    }
    [RelayCommand]
    private void AcceptChoice(BuildChoice? choice)
    {
        if (choice is null) return;
        if (!AllowChoice(choice.Key)) { Say("不在当前英雄的可选池内。", true); return; }
        switch (_pickPurpose)
        {
            case "hero": DraftHero = choice; break;
            case "carrier": _carrier = choice.Key; DraftChoicesChanged(); break;
            case "offer": _offerKey = choice.Key; _offerAffixes.Clear(); NotifyOfferDraft(); break;
            case "offeraffix": _offerAffixKey = choice.Key; NotifyOfferDraft(); break;
            default:
                if (!_goalKeys.Contains(choice.Key)) _goalKeys.Add(choice.Key); DraftChoicesChanged(); break;
        }
        ClosePicker();
    }

    public void CreateFromReport(MatchPlayer player, string? heroKey, MatchReport? source = null)
    {
        Edit(null, false); _draftGoals.Clear(); DraftName = HeroName(heroKey) + "结算方案";
        if(source?.PublicationId is { } shareId)
            _draftOrigin=new(player.Slot,WebsitePublicationCodec.ProjectReport(source,player.Slot,_catalog),shareId);
        else if (source is { MatchId: > 0 })
        {
            using var doc = JsonDocument.Parse(PortableSettlementCodec.WritePortableJson(source,_catalog,allowBasicAttachment:true));
            _draftOrigin = new(player.Slot,doc.RootElement.Clone());
        }
        DraftHero = Heroes.FirstOrDefault(h => h.Key == heroKey) ?? Heroes[0];
        _originalHeroKey = DraftHero.Key;
        var projection=BuildShareCodec.PlanFromReport(_pack,_catalog,player,heroKey,DraftName,out string note);
        _draftGoals.AddRange(projection.Goals);_draftLoadout=projection.Loadout;
        RedrawDraft(); Say((_draftOrigin is not null ? "已生成目标草稿，并附上本场队伍战报。" :
            source is null ? "已按这位队员的结算生成目标草稿。" : "已生成目标草稿；当前战绩尚未确认活动身份，补全后可附上战报。") + note); OpenWorkspaceRequested?.Invoke();
    }

    internal byte[] ExportPackage(BuildPlan plan) => WebsitePublicationCodec.ExportPlan(plan);

    internal void ImportPackage(ReadOnlyMemory<byte> data)
    {
        if(data.Length > 8*1024*1024) throw new InvalidDataException("方案包超过 8 MiB。");
        using var root=JsonDocument.Parse(data);
        if(root.RootElement.Text("format")==WebsitePublicationCodec.FileFormat)
        {
            var file=WebsitePublicationCodec.ReadFile(root.RootElement);
            var imported=WebsitePublicationCodec.AsPlan(file,_catalog);
            if(!Save(_state with { Plans=_state.Plans.Add(imported) }))return;
            RefreshLibrary();Go(Page.Library);Say("网站作品已另存为本地方案。");return;
        }
        var package=JsonSerializer.Deserialize(data.Span,OverlayJsonContext.Default.BuildPackage);
        if(package?.Format!="midway-build-package-v1" || !BuildLibraryStore.Valid(package.Plan))
            throw new InvalidDataException("不是有效的工具箱方案包。");
        var plan=package.Plan with { Id=Guid.NewGuid().ToString("N"), Revision=1 };
        if(plan.Origin is { } origin)
        {
            if(!PortableSettlementCodec.TryReadPortableJson(origin.Settlement,null,ReportSource.SavedJson,out var report) ||
                report is null || !report.Players.Any(p=>p.Slot==origin.PlayerSlot)) throw new InvalidDataException("随附战报或队员槽位无效。");
            using var doc=JsonDocument.Parse(PortableSettlementCodec.WritePortableJson(report,_catalog,allowBasicAttachment:true));
            plan=plan with { Origin=new(origin.PlayerSlot,doc.RootElement.Clone()) };
        }
        if (!Save(_state with { Plans=_state.Plans.Add(plan) })) return;
        RefreshLibrary(); Go(Page.Library); Say(plan.Origin is null ? "已导入方案。" : "已导入方案及战报，点击「复盘战报」查看。");
    }

    [RelayCommand] private void ExtractClean(SavedBuildRow row)
    {
        var source=row.Plan;
        BuildPlan clean;
        try { clean=BuildShareCodec.CleanPlan(_pack,_catalog,source); }
        catch(InvalidDataException ex){Say(ex.Message,true);return;}
        if(!Save(_state with { Plans=_state.Plans.Add(clean) })) return;
        RefreshLibrary(); Say("已另存纯净版：不含战报，已移除邪异和带代价的奇遇强化。原方案未改动。");
    }

    internal void PackageFeedback(string text,bool error=false)=>Say(text,error);
}
