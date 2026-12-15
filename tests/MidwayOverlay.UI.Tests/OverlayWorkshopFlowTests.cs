using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class OverlayWorkshopFlowTests
{
    private static readonly EmbeddedFullPackDataProvider Data = new();
    private static readonly string Evidence = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
        "../../../../../artifacts/workshop-checks"));

    [AvaloniaFact]
    public void EveryHeroHasTheRightPoolsAndCommandsCannotBypassThem()
    {
        var pack = Data.LoadPack();
        using var builds = new BuildWorkspaceViewModel(pack, new(pack), null);
        var ws = builds.Workshop;
        Assert.Equal(31, ws.WorkshopHeroes.Count);
        foreach (var option in ws.WorkshopHeroes)
        {
            ws.ChooseHero(option);
            var hero = option.Hero;
            var shop = hero.ShopItems.ToHashSet();
            var antique = hero.Antiques.Concat(hero.ExtraAntiques.Select(e => e.Key)).Concat(hero.LtoAntiques ?? []).ToHashSet();
            var universal = pack.Equipment.Where(e => e.IsLto).Select(e => e.Key).ToHashSet();
            foreach (var (tab, keys) in new[] { ("hero_shop", shop), ("hero_antique", antique), ("lto", universal) })
            {
                ws.EquipTab = tab;
                while (ws.HasMoreEquipItems) ws.ShowMoreEquipCommand.Execute(null);
                Assert.All(ws.EquipItems, item => Assert.Contains(item.Key, keys));
                var names = pack.Equipment.Where(e => keys.Contains(e.Key) && BuildWorkshopCalculator.IsEquippableInBuild(e))
                    .Select(e => e.Name).Distinct().Order();
                Assert.Equal(names, ws.EquipItems.Select(e => e.Name).Order());
            }
            var foreign = pack.Equipment.First(e => e.IsEquippable && !e.IsLto && !shop.Contains(e.Key) && !antique.Contains(e.Key));
            ws.EquipQuery = foreign.Name;
            Assert.DoesNotContain(ws.EquipItems, item => item.Key == foreign.Key);
            ws.EquipItem(foreign.Key);
            Assert.Null(ws.CurrentLoadout.Slots[0]);
            var own = hero.ShopItems.First();
            ws.EquipItem(own);
            ws.ReplaceActiveItem(foreign.Key);
            Assert.Equal(own, ws.CurrentLoadout.Slots[0]!.ItemKey);
            ws.AffixTab = "hero_skill";
            Assert.NotEmpty(ws.PaletteItems);
            Assert.All(ws.PaletteItems, a => Assert.Contains(pack.WebAffixes!, entry => entry.Id == a.Id && entry.Hero == hero.Name));
            ws.SocketAffix(pack.WebAffixes!.First(a => a.Category == "hero_skill" && a.Hero != hero.Name).Id);
            Assert.Null(ws.CurrentLoadout.Slots[0]!.Sockets[0]);
            ws.ShowFlex = false;
            Assert.Equal(hero.SouvenirPool!, ws.SouvenirChoices.Select(s => s.Id));
            ws.ShowFlex = true;
            Assert.Equal(hero.FlexSouvenirPool!, ws.SouvenirChoices.Select(s => s.Id));
            var blocked = pack.Souvenirs!.First(s => !hero.SouvenirPool!.Contains(s.Id) && !hero.FlexSouvenirPool!.Contains(s.Id));
            ws.ToggleSouvenir(blocked.Id);
            Assert.Empty(ws.SelectedSouvenirs);
            var ids = hero.SouvenirPool!.Take(13).ToArray();
            foreach (var id in ids) ws.ToggleSouvenir(id);
            Assert.Equal(ids.Take(12), ws.SelectedSouvenirs.Select(s => s.Id));
            ws.ToggleSouvenir(ids[0]);
            ws.ToggleSouvenir(ids[12]);
            Assert.Equal(ids.Skip(1), ws.SelectedSouvenirs.Select(s => s.Id));
            ws.ShowLinkedAffixesCommand.Execute(null);
            Assert.All(ws.PaletteItems, a => Assert.Contains(pack.WebAffixes!, entry =>
                entry.Id == a.Id && ws.SelectedSouvenirs.Any(s => s.Id == entry.RefSouvenirId)));
            Assert.False(ws.HasPoolWarning);
            ws.ClearWorkshop();
        }
    }

    [AvaloniaFact]
    public void WorkshopBudgetUpdatesWithTheLoadoutAndChargesForScepterAffixes()
    {
        var pack = Data.LoadPack();
        using var workspace = new BuildWorkspaceViewModel(pack, new(pack), null);
        var w = workspace.Workshop;
        w.ChooseHero(w.WorkshopHeroes.Single(h => h.Name == "莉娜"));
        w.EquipItem("item_octarine_core");
        var item = pack.Equipment.Single(e => e.Key == "item_octarine_core");
        int holes = w.CurrentLoadout.Slots[0]!.MaxSockets;
        Assert.Equal(MidwayMechanicsCalculator.EvaluateFullAugmentFeasibility(item.Cost, holes).SummaryText, w.BudgetEstimate);
        w.AffixTab = "hero_skill";
        w.SocketAffix("hs-178");
        Assert.Contains("神杖 4,200", w.BudgetEstimate);
        w.SetCompactPaneCommand.Execute("tooltip");
        w.ToggleTotalsPaneCommand.Execute("totals");
        var view = new BuildWorkshopView { DataContext = w };
        var window = new Window { Width = 424, Height = 810, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var budget = view.FindControl<TextBlock>("BudgetEstimateText")!;
            budget.BringIntoView();
            window.UpdateLayout();
            Assert.True(budget.IsEffectivelyVisible);
            Assert.Equal(w.BudgetEstimate, budget.Text);
            Directory.CreateDirectory(Evidence);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(Evidence, "budget-38000.png"));
            w.ClearWorkshop();
            Assert.Contains("先选一件装备", budget.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NewGoalsAreScopedButGenericShelfAndLegacyPlansStayReadable()
    {
        var pack = Data.LoadPack();
        using var vm = new BuildWorkspaceViewModel(pack, new(pack), null);
        var sniper = pack.Heroes.Single(h => h.Slug == "sniper");
        const string forbidden = "item_dark_carnival_relic_serpent_locket";
        vm.NewPlanCommand.Execute(null);
        vm.DraftHero = vm.Heroes.Single(h => h.Key == sniper.InternalName);
        vm.QuickAddGoalCommand.Execute("纪念品");
        vm.Search = forbidden;
        Assert.Empty(vm.PickResults);
        vm.AcceptChoiceCommand.Execute(new BuildChoice(forbidden, "毒蛇挂坠"));
        Assert.False(vm.HasGoalChoice);
        vm.ClosePickerCommand.Execute(null);
        vm.CancelGoalCommand.Execute(null);
        vm.DraftHero = vm.Heroes[0];
        vm.QuickAddGoalCommand.Execute("纪念品");
        vm.Search = forbidden;
        vm.AcceptChoiceCommand.Execute(Assert.Single(vm.PickResults));
        vm.CommitGoalCommand.Execute(null);
        vm.DraftHero = vm.Heroes.Single(h => h.Key == sniper.InternalName);
        vm.DraftName = "跨池目标";
        vm.SavePlan();
        Assert.Empty(vm.Plans);
        Assert.Contains("池外", vm.DraftRows[0].Caption);
        vm.PickCommand.Execute("offer");
        vm.Search = forbidden;
        Assert.Single(vm.PickResults);
        var old = new BuildPlan("legacy", 2, "旧方案", sniper.InternalName, [new(BuildGoalKind.Souvenir, [forbidden])]);
        vm.Workshop.LoadFromPlan(old);
        Assert.Equal("毒蛇挂坠", Assert.Single(vm.Workshop.SelectedSouvenirs).Name);
        Assert.Contains("毒蛇挂坠", vm.Workshop.PoolWarning);
        vm.Workshop.ToggleSouvenir(vm.Workshop.SelectedSouvenirs[0].Id);
        Assert.False(vm.Workshop.HasPoolWarning);
    }

    [AvaloniaFact]
    public void EquipmentAndSocketLibrariesSupportConsecutiveChoicesAndReplacementKeepsSockets()
    {
        var pack = Data.LoadPack();
        using var workspace = new BuildWorkspaceViewModel(pack, new(pack), null);
        var w = workspace.Workshop;
        w.ChooseHero(w.WorkshopHeroes[0]);
        w.IsWideLayout = true;
        var equipment = w.EquipItems.Take(7).ToArray();
        foreach (var item in equipment.Take(6))
        {
            w.EquipItem(item.Key);
            Assert.True(w.IsEquipLibrary);
        }
        w.EquipItem(equipment[6].Key);
        Assert.Equal(equipment.Take(6).Select(i => i.Key), w.CurrentLoadout.Slots.Select(s => s!.ItemKey));
        w.IsWideLayout = false;
        w.SelectSlot(1);
        w.TargetSocket(0);
        int expectedSockets = w.CurrentLoadout.Slots[1]!.MaxSockets;
        var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        Assert.Equal(BuildWorkshopCalculator.GetDefaultSocketCount(equipment[1].Key, equipByKey), expectedSockets);
        for (int i = 1; i <= expectedSockets; i++)
        {
            Assert.Contains($"孔 {i}", w.AffixDestination);
            w.SocketAffix("is-1");
            Assert.Equal(i < expectedSockets, w.IsCompactLibrary);
        }
        var sockets = w.CurrentLoadout.Slots[1]!.Sockets;
        Assert.All(sockets, s => Assert.Equal("is-1", s?.AffixId));
        w.ReplaceActiveItem(equipment[6].Key);
        Assert.Equal(equipment[6].Key, w.CurrentLoadout.Slots[1]!.ItemKey);
        int replacedSockets = BuildWorkshopCalculator.GetDefaultSocketCount(equipment[6].Key, equipByKey);
        Assert.Equal(replacedSockets, w.CurrentLoadout.Slots[1]!.MaxSockets);
        Assert.Equal(Math.Min(sockets.Length, replacedSockets), w.CurrentLoadout.Slots[1]!.Sockets.Count(s => s?.AffixId == "is-1"));

        // 验证真实默认孔位（排除合成卷轴）与远古第 5 档词条
        Assert.Equal(8, BuildWorkshopCalculator.GetDefaultSocketCount("item_dc_princes_knife", equipByKey));
        Assert.Equal(3, BuildWorkshopCalculator.GetDefaultSocketCount("item_dc_devils_will", equipByKey));
        Assert.Equal(3, BuildWorkshopCalculator.GetDefaultSocketCount("item_dagon_5", equipByKey));
        Assert.Equal(2, BuildWorkshopCalculator.GetDefaultSocketCount("item_black_king_bar", equipByKey));
        Assert.Equal(2, BuildWorkshopCalculator.GetDefaultSocketCount("item_necronomicon_3", equipByKey));
        w.PaletteTier = 5;
        w.ClearSocket(0);
        w.SocketAffix("is-3");
        Assert.Equal(5, w.CurrentLoadout.Slots[1]!.Sockets[0]!.Tier);
        Assert.Equal(2, BuildWorkshopCalculator.ComputeSlotCalc(w.CurrentLoadout.Slots[1], pack.WebAffixes!.ToDictionary(a => a.Id, StringComparer.Ordinal)).ExtraCharges);
    }

    [AvaloniaFact]
    public void WebLinkAndSavedPlansKeepSouvenirsAndPreviewButPublicationUsesOriginalContract()
    {
        var pack = Data.LoadPack();
        var hero = pack.Heroes.Single(h => h.Slug == "invoker");
        var ids = hero.SouvenirPool!.Take(2).ToArray();
        using var vm = new BuildWorkspaceViewModel(pack, new(pack), null);
        var ws = vm.Workshop;
        ws.ChooseHero(ws.WorkshopHeroes.Single(x => x.Hero == hero));
        foreach (var id in ids) ws.ToggleSouvenir(id);
        ws.PreviewTreeCommand.Execute("full");
        ws.SaveWorkshopPlan();
        var plan = Assert.Single(vm.Plans).Plan;
        Assert.Equal(2, plan.Goals.Count(g => g.Kind == BuildGoalKind.Souvenir));
        Assert.Equal(ids, plan.Loadout!.SouvenirIds!.Value);
        var link = BuildShareCodec.PackBuildLink(pack, hero, plan.Loadout);
        Assert.EndsWith($"&sv={ids[0]}%2C{ids[1]}&tm=full", link);
        Assert.True(BuildShareCodec.TryUnpackBuildLink(link, pack, out var decoded, out _));
        Assert.Equal("full", decoded!.Loadout.TreeMode);
        Assert.Equal(ids, decoded.Loadout.SouvenirIds!.Value);
        Assert.False(BuildShareCodec.TryUnpackBuildLink(link.Replace(ids[1], ids[0]), pack, out _, out _));
        Assert.False(BuildShareCodec.TryUnpackBuildLink(link.Replace("tm=full", "tm=custom&td=99999999"), pack, out _, out _));
        var projection = WebsitePublicationCodec.ProjectBuild(plan);
        Assert.Null(projection.Loadout!.TreeMode);
        Assert.Null(projection.Loadout.SouvenirIds);
        Assert.Equal(plan.Goals, projection.Goals);
        Assert.Equal(ids, BuildShareCodec.BuildLoadoutFromPlan(pack, plan with { Loadout = projection.Loadout }).SouvenirIds!.Value);
        var restored = JsonSerializer.Deserialize(JsonSerializer.Serialize(plan, OverlayJsonContext.Default.BuildPlan), OverlayJsonContext.Default.BuildPlan)!;
        ws.ClearWorkshop(); ws.LoadFromPlan(restored);
        Assert.Equal(ids, ws.SelectedSouvenirs.Select(s => s.Id));
        Assert.True(ws.TreeFull);
        var full = BuildWorkshopCalculator.ComputeBuildTotals(pack, hero, ws.CurrentLoadout);
        Assert.Equal(50, full.StatTotals["作用范围"].Sum);
        Assert.Equal(9, full.StatTotals["每级生命值"].Sum);
        var panel = BuildWorkshopCalculator.ComputeHeroPanelValues(hero, 30, full);
        Assert.Equal(5, panel.Cooldown, 5);
        Assert.Equal(80, panel.CastRange);
        Assert.Equal(hero.BaseStats!.Range + 80, panel.Range);
        Assert.Equal(Math.Floor(hero.BaseStats.Hp + panel.WholeStr * 20 + 270), panel.Hp);
        var axe = pack.Heroes.Single(h => h.Slug == "axe");
        Assert.Equal(40, BuildWorkshopCalculator.ComputeBuildTotals(pack, axe, ws.CurrentLoadout).StatTotals["攻击距离"].Sum);
    }

    [AvaloniaFact]
    public void HeroHubFollowsSelectionAndGsiWithoutRewritingWorkshopOrBlessingProgress()
    {
        var pack = Data.LoadPack();
        using var icons = new SkiaIconCatalog(pack.WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(Data, icons, windows, new NoOpGsiStateFeed(), new InMemoryPreferencesStore());
        var drawer = new OverlayDrawerWindow(vm, windows) { Width = 424, Height = 740 };
        void Click(string id) => HudGroupsAndWindowControlsTests.Click(drawer, drawer.FindControl<Button>(id)!);
        void Shot(string name)
        {
            Directory.CreateDirectory(Evidence);
            OverlayUiVisualTests.RenderAndSave(drawer, Path.Combine(Evidence, name + ".png"));
        }
        try
        {
            drawer.Show();
            Click("OpenEnhancements");
            Assert.True(vm.IsSouvenirsTab);
            Click("HeroAbilitiesButton");
            Assert.True(vm.IsHeroPickerOpen);
            vm.SelectHero("祈求者");
            Assert.True(vm.Codex.IsAbilitiesActive);
            Shot("hero-abilities");
            Click("HeroAugmentsButton");
            Assert.True(vm.Codex.IsAugmentsActive);
            Shot("hero-augments");
            Click("HeroPoolsButton");
            Assert.True(vm.Codex.IsPoolsActive);
            Shot("hero-pools");
            Click("HeroOverviewButton");
            Assert.Equal("祈求者", vm.Codex.SelectedHero?.Name);
            Shot("hero-stats");
            vm.SwitchSectionCommand.Execute("Codex:Heroes");
            vm.Codex.HeroQuery = "风行者";
            vm.Codex.SelectHeroByName("风行者");
            vm.SwitchSectionCommand.Execute("Enhance");
            Assert.Equal("祈求者", vm.Codex.SelectedHero?.Name);
            Click("HeroAugmentsButton");
            vm.SwitchSectionCommand.Execute("Codex:Heroes");
            Assert.Equal("风行者", vm.Codex.SelectedHero?.Name);
            Assert.Equal("风行者", vm.Codex.HeroQuery);
            vm.SwitchSectionCommand.Execute("InGameRoot");
            Assert.True(vm.Codex.IsAugmentsActive);
            Click("HeroOverviewButton");
            vm.ApplyLiveSnapshot(new(true, "npc_dota_hero_axe", null, 20, [], 100));
            Assert.Equal("斧王", vm.Codex.SelectedHero?.Name);
            Assert.True(vm.Codex.IsOverviewActive);
            vm.SwitchSectionCommand.Execute("Build");
            var ws = vm.Builds.Workshop;
            Assert.Equal("斧王", ws.SelectedHero.Name);
            ws.EquipItem(ws.EquipItems[0].Key);
            vm.ApplyLiveSnapshot(new(true, "npc_dota_hero_invoker", null, 50, [], 200));
            Assert.Equal("斧王", ws.SelectedHero.Name);
            Assert.NotNull(ws.CurrentLoadout.Slots[0]);
            ws.ChooseHero(ws.WorkshopHeroes.Single(h => h.Name == "祈求者"));
            Assert.Null(ws.CurrentLoadout.Slots[0]);
            ws.ChooseHero(ws.WorkshopHeroes.Single(h => h.Name == "斧王"));
            Assert.NotNull(ws.CurrentLoadout.Slots[0]);
            vm.Codex.BlessingTracks[0].Depth = 2;
            ws.PreviewTreeCommand.Execute("custom");
            Assert.Equal("20000000", ws.CurrentLoadout.TreeDepths);
            ws.ImportInputText = BuildShareCodec.PackBuildLink(pack, ws.SelectedHero.Hero, ws.CurrentLoadout)
                .Replace("td=20000000", "td=12345678");
            ws.ParseImport(); ws.ApplyImportedToWorkshop();
            Assert.Equal("12345678", ws.CurrentLoadout.TreeDepths);
            Assert.Equal(2, vm.Codex.BlessingTracks[0].Depth);
            drawer.Width = 376; drawer.Height = 520;
            Shot("build-short");
            drawer.SetContentScale(1.35); Shot("build-scale135");
            ws.SetLibraryModeCommand.Execute("souvenir"); Shot("souvenir-scale135");
            ws.SetLibraryModeCommand.Execute("equip"); Shot("equipment-scale135");
            ws.TargetSocket(1); Shot("affix-scale135");
            void Escape()
            {
                drawer.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                drawer.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Dispatcher.UIThread.RunJobs();
            }
            Escape();
            Assert.True(ws.IsCompactSockets && vm.IsBuildTab);
            ws.OpenImport(); Escape();
            Assert.False(ws.IsImportOpen);
            Assert.True(vm.IsBuildTab);
            vm.SwitchSectionCommand.Execute("Reports");
            vm.Reports.ToggleCapturePanelCommand.Execute(null);
            Shot("reports-capture-scale135");
            Escape();
            Assert.True(vm.IsReportsTab && !vm.Reports.IsCaptureExpanded);
            vm.SwitchSectionCommand.Execute("Enhance"); Shot("hero-scale135");
            drawer.SetContentScale(1);
            vm.ToggleWideModeCommand.Execute(null); drawer.Width = 1100; drawer.Height = 800;
            Shot("hero-wide");
        }
        finally { drawer.Close(); }
    }

    [AvaloniaFact]
    public void RecordingAndLocalSearchRespectConflictsAndTextInput()
    {
        using var windows = new NoOpWindowOverlayService();
        using var icons = new SkiaIconCatalog(Data.LoadPack().WebpAssets);
        var store = new InMemoryPreferencesStore();
        using var vm = new MainOverlayViewModel(Data, icons, windows, new NoOpGsiStateFeed(), store);
        var drawer = new OverlayDrawerWindow(vm, windows) { Width = 424, Height = 740 };
        void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            drawer.KeyPress(key, modifiers, physical, null);
            drawer.KeyRelease(key, modifiers, physical, null);
            Dispatcher.UIThread.RunJobs();
        }
        try
        {
            drawer.Show();
            vm.SwitchSectionCommand.Execute("Options");
            Dispatcher.UIThread.RunJobs();
            drawer.UpdateLayout();
            var record = drawer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RecordButton" &&
                b.DataContext is ShortcutBindingViewModel { Id: "Search" });
            HudGroupsAndWindowControlsTests.Click(drawer, record);
            Press(Key.A, PhysicalKey.A);
            Assert.True(vm.Options.IsRecording);
            Press(Key.F11, PhysicalKey.F11);
            Assert.False(vm.Options.SaveCommand.CanExecute(null));
            Assert.Contains("重复", vm.Options.Feedback);
            HudGroupsAndWindowControlsTests.Click(drawer, record);
            Press(Key.F7, PhysicalKey.F7, RawInputModifiers.Control);
            Assert.True(vm.Options.SaveCommand.CanExecute(null));
            vm.Options.SaveCommand.Execute(null);
            Assert.Equal("Ctrl+F7", store.Load().Shortcuts!.EffectiveSearch.ToString());
            Directory.CreateDirectory(Evidence);
            OverlayUiVisualTests.RenderAndSave(drawer, Path.Combine(Evidence, "search-setting.png"));
            vm.SwitchSectionCommand.Execute("Bonus");
            Press(Key.OemQuestion, PhysicalKey.Slash);
            Assert.True(vm.IsBonusTab);
            Press(Key.F7, PhysicalKey.F7, RawInputModifiers.Control);
            Assert.True(vm.IsShopTab);
            var search = drawer.FindControl<TextBox>("EquipmentSearchBox")!;
            Assert.True(search.IsFocused);
            search.Text = "鞋子";
            search.SelectionStart = search.SelectionEnd = 2;
            Press(Key.F7, PhysicalKey.F7, RawInputModifiers.Control);
            Assert.Equal(search.SelectionStart, search.SelectionEnd);
            drawer.EndSearch();
            foreach (var (section, box) in new[] { ("Souvenirs", "SouvenirSearchBox"), ("Augments", "AugmentSearchBox") })
            {
                vm.SwitchSectionCommand.Execute(section);
                Press(Key.F7, PhysicalKey.F7, RawInputModifiers.Control);
                Assert.True(drawer.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == box).IsFocused);
                drawer.EndSearch();
            }
        }
        finally { drawer.Close(); }
    }
}
