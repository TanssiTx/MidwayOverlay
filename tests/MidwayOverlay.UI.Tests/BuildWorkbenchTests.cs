using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class BuildWorkbenchTests
{
    private static readonly string Repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private const string Invoker = "npc_dota_hero_invoker", Sniper = "npc_dota_hero_sniper";
    private const string Scepter = "item_ultimate_scepter", Hammer = "item_mithril_hammer";
    private static (OverlayDataPack Pack, ActivityCatalog Catalog) Data()
    { var pack = new EmbeddedFullPackDataProvider().LoadPack(); return (pack, new ActivityCatalog(pack)); }
    private static BuildWorkspaceViewModel Workspace(string? directory = null)
    { var (pack, cat) = Data(); return new(pack, cat, directory); }
    private static GameLiveSnapshot Live(string? hero, ulong match = 9124305336, params string[] items) =>
        new(true, hero, null, 1900, items, 125) { MatchId = match, HasMidwayEvidence = true, IsLocalParticipant = true };
    private static void Choose(BuildWorkspaceViewModel vm, string purpose, string key)
    {
        vm.PickCommand.Execute(purpose);
        vm.Search = key;
        var match = Assert.Single(vm.PickResults, x => x.Key == key);
        vm.AcceptChoiceCommand.Execute(match);
    }
    private static void Goal(BuildWorkspaceViewModel vm, string category, string[] keys, int qty = 1, int level = 1, string? carrier = null)
    {
        vm.AddGoalCommand.Execute(null); vm.GoalKindLabel = category;
        foreach (var k in keys) Choose(vm, "goal", k);
        vm.QuantityText = qty.ToString(); vm.MinLevelText = level.ToString();
        if (carrier is not null) Choose(vm, "carrier", carrier);
        vm.CommitGoalCommand.Execute(null);
        Assert.True(vm.IsEditor, vm.Feedback);
    }
    [AvaloniaFact]
    public void ReferenceRevisionSurvivesEditsRestartAndRepeatedHeartbeats()
    {
        string dir = Directory.CreateTempSubdirectory("midway-build-").FullName;
        try
        {
            using (var vm = Workspace(dir))
            {
                vm.NewPlanCommand.Execute(null); vm.DraftName = "原力鞋路线"; vm.DraftHero = vm.Heroes.Single(h => h.Key == Sniper);
                Goal(vm, "装备", ["item_dc_force_boots"]); Goal(vm, "纪念品", ["item_dark_carnival_relic_eldwurms_heart"]);
                vm.SavePlanCommand.Execute(null); vm.UsePlan(Assert.Single(vm.Plans));
                vm.UpdateLive(Live(Sniper, 9124305336, "item_aether_lens"), Sniper);
                Assert.Contains("配方分件", vm.HintFor("item_force_staff"));
                Assert.Equal("", vm.HintFor("item_aether_lens"));
                Assert.Contains("1/3", vm.Progress[0].Status);
                Assert.Contains("待确认", vm.Progress[1].Status);
                vm.ConfirmOneCommand.Execute(vm.Progress[1]);
                Assert.True(vm.Progress[1].Met);
                int notices = 0; vm.ReferenceChanged += () => notices++;
                vm.UpdateLive(Live(Sniper, 9124305336, "item_aether_lens") with { GameTimeSeconds = 130 }, Sniper);
                Assert.Equal(0, notices);
                vm.EditPlanCommand.Execute(vm.Plans[0]); vm.DraftName = "改版";
                vm.MoveEarlierCommand.Execute(vm.DraftRows[1]);
                vm.SavePlanCommand.Execute(null);
                Assert.Equal(2, vm.Plans[0].Plan.Revision);
                Assert.Equal(1, vm.ActivePlan!.Revision); Assert.Equal("原力鞋路线", vm.ActivePlan.Name);
            }
            using (var restored = Workspace(dir))
            {
                Assert.Equal("原力鞋路线", restored.ActivePlan?.Name);
                Assert.Equal("改版", restored.Plans[0].Name);
                restored.UpdateLive(Live(Sniper), Sniper);
                Assert.True(restored.Progress[1].Met);
                restored.UpdateLive(Live(Sniper, 9124305337), Sniper);
                Assert.Null(restored.ActivePlan);
                restored.RequestDeleteCommand.Execute(restored.Plans[0]);
                restored.ConfirmDeleteCommand.Execute(null); Assert.Empty(restored.Plans);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void EligibleRoutesDoNotMixAlternativesOrReuseComponentsAndCompletedTargetsCanBeSold()
    {
        var (pack, cat) = Data(); var advisor = new BuildAdvisor(pack, cat);
        var p = new BuildPlan("example", 1, "测试", null, [
            new(BuildGoalKind.Equipment,["item_black_king_bar"]),
            new(BuildGoalKind.Equipment,["item_desolator"]),new(BuildGoalKind.Equipment,["item_dc_trident"])]);
        var snapshot = Live(Invoker, 9124305336, Hammer, "item_kaya_and_sange", "item_yasha");
        var a = advisor.Evaluate(p, snapshot, Invoker, new Dictionary<int, int>());
        Assert.Contains("配件 1/3", a.Goals[0].Status);
        Assert.DoesNotContain("配件 1/", a.Goals[1].Status);
        Assert.Contains("1,000 金", a.Goals[2].Status); Assert.False(a.Goals[2].Met);
        var made = advisor.Evaluate(p, Live(Invoker, 9124305336, "item_dc_trident"), Invoker, new Dictionary<int, int>());
        Assert.True(made.Goals[2].Met);
        Assert.False(advisor.Evaluate(p, Live(Invoker), Invoker, new Dictionary<int, int>()).Goals[2].Met);
        var limited = new BuildPlan("extra", 1, "跨池", null, [new(BuildGoalKind.Equipment, ["item_dc_enchanted_quiver"])]);
        var split = advisor.Evaluate(limited, Live(Sniper, 9124305336, "item_dc_ballista"), Sniper, new Dictionary<int, int>());
        Assert.Contains(split.Reasons["item_dc_ballista"], s => s.Text.Contains("需拆解"));
        Assert.False(split.Goals[0].Met);
        var alternatives = new BuildPlan("or", 1, "二选一", null, [new(BuildGoalKind.Equipment, ["item_black_king_bar", "item_desolator"], 2)]);
        var half = advisor.Evaluate(alternatives, Live(Sniper, 9124305336, "item_black_king_bar"), Sniper, new Dictionary<int, int>());
        Assert.Contains("已持有 1/2", half.Goals[0].Status);
        Assert.True(advisor.Evaluate(alternatives, Live(Sniper, 9124305336, "item_black_king_bar", "item_desolator"), Sniper, new Dictionary<int, int>()).Goals[0].Met);
    }

    [AvaloniaFact]
    public void OnlyObservedGoodsCanMatchAttachedAffixesAndRerollsExpireOffers()
    {
        using var vm = Workspace(); var (_, cat) = Data();
        string aff = cat.Entries.First(x => x.Kind == "affix" && string.Equals(x.Pool, "Scepter", StringComparison.OrdinalIgnoreCase)).Key;
        vm.NewPlanCommand.Execute(null); vm.DraftName = "体系";
        Goal(vm, "强化", [aff], level: 3); Goal(vm, "魔晶 / A 杖", [Scepter]); vm.SavePlanCommand.Execute(null); vm.UsePlan(vm.Plans[0]);
        const string carrier = "item_ogre_axe";
        vm.UpdateLive(Live(Invoker, 9124305336, Scepter) with { HasScepter = false }, Invoker);
        Assert.True(vm.Progress[1].Met);
        Assert.Equal("", vm.HintFor(carrier)); // 图鉴不能预报一把带目标强化的斧。
        vm.OpenShelfCommand.Execute(null); vm.NewOfferCommand.Execute(null); Choose(vm, "offer", carrier);
        Choose(vm, "offeraffix", aff); vm.OfferLevel = "4"; vm.OfferPrice = "2000"; vm.CommitOfferCommand.Execute(null);
        var row = Assert.Single(vm.ShelfRows); Assert.Contains("金币不足", row.Availability);
        Assert.Contains("目标强化", row.Advice); Assert.Contains("体系", row.Advice);
        Assert.Contains("金币不足", vm.HintFor(carrier));
        vm.ToggleSoldCommand.Execute(row); Assert.Contains("已售", vm.ShelfRows[0].Availability); Assert.False(vm.ShelfRows[0].HasAdvice); Assert.Equal("", vm.HintFor(carrier));
        vm.ToggleSoldCommand.Execute(vm.ShelfRows[0]); vm.UpdateLive(GameLiveSnapshot.Disconnected, Invoker);
        Assert.Contains("上次录入", vm.ShelfRows[0].Availability); Assert.False(vm.ShelfRows[0].HasAdvice); Assert.Equal("", vm.HintFor(carrier));
        vm.ConfirmShelfCommand.Execute(null); Assert.Contains("手动确认", vm.HintFor(carrier));
        vm.ResetShelfCommand.Execute(null); Assert.Empty(vm.ShelfRows); Assert.Equal("", vm.HintFor(carrier));
    }

    [AvaloniaFact]
    public void TargetAffixRequiresItsDeclaredCarrierAndKnownGrade()
    {
        var (pack, cat) = Data(); var advisor = new BuildAdvisor(pack, cat);
        const string aff = "item_dark_carnival_affix_relic_serpent_locket_burst_damage_pct", boots = "item_dc_boots_of_bearing";
        var p = new BuildPlan("1", 1, "毒蛇挂坠", null, [new(BuildGoalKind.Affix, [aff], 1, 3, boots)]);
        var snap = Live("npc_dota_hero_venomancer"); var advice = advisor.Evaluate(p, snap, null, new Dictionary<int, int>());
        string[] Reason(string carrier, int? level) => advisor.OfferReasons(new(Guid.NewGuid(), carrier, [new(aff, level)], null, false), advice, snap);
        Assert.Empty(Reason("item_ogre_axe", 4)); Assert.Empty(Reason(boots, 2));
        string uncertain = Assert.Single(Reason(boots, null)); Assert.StartsWith("待核对", uncertain); Assert.Contains("档位待确认", uncertain);
        Assert.StartsWith("目标强化", Assert.Single(Reason(boots, 3)));
        Assert.Contains("计划装到", Assert.Single(Reason(aff, 4)));
    }

    [AvaloniaFact]
    public void CorruptLibraryDoesNotGetOverwrittenWhenSavingANewPlan()
    {
        string dir = Directory.CreateTempSubdirectory("midway-build-").FullName;
        try
        {
            var file = Path.Combine(dir, "builds.json"); File.WriteAllText(file, "not valid json");
            using var vm = Workspace(dir); Assert.True(vm.IsError);
            vm.NewPlanCommand.Execute(null); vm.DraftName = "不能替换原文件"; Goal(vm, "装备", ["item_black_king_bar"]);
            vm.SavePlanCommand.Execute(null);
            Assert.True(vm.IsError); Assert.True(vm.IsEditor); Assert.Empty(vm.Plans);
            Assert.Equal("not valid json", File.ReadAllText(file));
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void NamedSouvenirsSupersedeManualCountsButActivatorDoesNot()
    {
        const string relic = "item_dark_carnival_relic_serpent_locket", activator = "item_dark_carnival_souvenir_activator";
        using var vm = Workspace(); vm.NewPlanCommand.Execute(null); vm.DraftName = "纪念品计数";
        Goal(vm, "纪念品", [relic], qty: 2); vm.SavePlanCommand.Execute(null); vm.UsePlan(vm.Plans[0]);
        vm.UpdateLive(Live(Invoker,9124305336,activator),Invoker);
        Assert.Contains("待确认",vm.Progress[0].Status);
        vm.UpdateLive(Live(Invoker,9124305336,relic),Invoker);
        Assert.Contains("1/2",vm.Progress[0].Status);
        vm.ConfirmOneCommand.Execute(vm.Progress[0]); Assert.True(vm.Progress[0].Met);
        Assert.Contains("手动确认共 2/2",vm.Progress[0].Status);
        vm.UpdateLive(Live(Invoker,9124305336,relic,relic),Invoker);
        Assert.False(vm.Progress[0].CanUndo);
        vm.UpdateLive(Live(Invoker,9124305336,activator),Invoker);
        Assert.False(vm.Progress[0].Met); Assert.Contains("待确认",vm.Progress[0].Status);
    }

    [AvaloniaFact]
    public void StaleInstanceKeepsOtherWindowsChanges()
    {
        string dir = Directory.CreateTempSubdirectory("midway-build-").FullName;
        try
        {
            using var first = Workspace(dir); using var second = Workspace(dir);
            first.NewPlanCommand.Execute(null); first.DraftName = "先保存的方案"; Goal(first, "装备", ["item_black_king_bar"]);
            first.SavePlanCommand.Execute(null);
            second.NewPlanCommand.Execute(null); second.DraftName = "另一个窗口的草稿"; Goal(second, "装备", ["item_dc_force_boots"]);
            second.SavePlanCommand.Execute(null); Assert.True(second.IsError); Assert.True(second.IsEditor);
            using var reopened = Workspace(dir); Assert.Equal("先保存的方案", Assert.Single(reopened.Plans).Name);
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public async Task BuildFromRealSettlementKeepsCarriersCountsAndLevels()
    {
        var assembly = typeof(BuildWorkbenchTests).Assembly;
        using var replay = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".9124305336-sanitized.dem", StringComparison.Ordinal)))!;
        using var client = new HttpClient();
        var report = await new MatchSettlementSource(client).ImportAsync(replay, "sample.dem", default);
        var player = Assert.Single(report.Players, p => p.HeroId == 40);
        using var vm = Workspace(); vm.CreateFromReport(player, "npc_dota_hero_venomancer");
        Assert.Equal(6, vm.DraftGoals.Where(g => g.Kind == BuildGoalKind.Equipment).Sum(g => g.Quantity));
        Assert.Equal(3, vm.DraftGoals.Where(g => g.Kind == BuildGoalKind.Souvenir).Sum(g => g.Quantity));
        Assert.Equal(20, vm.DraftGoals.Where(g => g.Kind == BuildGoalKind.Affix).Sum(g => g.Quantity));
        var boots = vm.DraftGoals.Where(g => g.CarrierKey == "item_dc_boots_of_bearing" && g.Keys[0].EndsWith("serpent_locket_burst_damage_pct", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { 3, 4 }, boots.Select(x => x.MinLevel).Order().ToArray());
        Assert.All(boots, g => Assert.Equal(1, g.Quantity));
    }

    [AvaloniaFact]
    public void NarrowWorkbenchCanCreatePickSaveAndReferenceWithPointer()
    {
        var (pack, cat) = Data(); using var vm = new BuildWorkspaceViewModel(pack, cat, null);
        var view = new BuildWorkspaceView { DataContext = vm }; var window = new Window { Width = 376, Height = 400, Content = view };
        try
        {
            window.Show();
            void Render() { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2); Dispatcher.UIThread.RunJobs(); }
            void Click(Button b)
            {
                b.BringIntoView(); Render(); var at = b.TranslatePoint(new(b.Bounds.Width / 2, b.Bounds.Height / 2), window)!.Value;
                Assert.True(b.IsEffectivelyVisible); window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); Render();
            }
            Button B(string name) => view.FindControl<Button>(name)!;
            Click(B("NewBuild")); Assert.True(vm.IsEditor);
            view.FindControl<TextBox>("BuildName")!.Text = "原力鞋对照"; Click(B("AddBuildGoal"));
            Click(B("PickBuildTarget")); var box = view.FindControl<TextBox>("BuildPickerSearch")!; box.Text = "原力鞋"; Render();
            var result = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.DataContext is BuildChoice { Key: "item_dc_force_boots" });
            Click(result); Click(B("CommitBuildGoal")); Click(B("SaveBuild")); Assert.Equal("原力鞋对照", Assert.Single(vm.Plans).Name);
            var use = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && (b.Content as string) == "本局参考");
            Click(use); Assert.Equal("原力鞋对照", vm.ActivePlan?.Name);
            string dir = Path.Combine(Repo, "artifacts/screenshots"); Directory.CreateDirectory(dir); Render();
            using (var b = window.CaptureRenderedFrame()) { Assert.NotNull(b); b.Save(Path.Combine(dir, "build-library-narrow.png")); }
            vm.UpdateLive(Live(Sniper, 9124305336, "item_aether_lens"), Sniper); vm.Expanded = true;
            window.Content = new BuildHomeReferenceView { DataContext = vm }; window.Height = 185; Render();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text?.Contains("配件 1/3") == true);
            using (var b = window.CaptureRenderedFrame()) { Assert.NotNull(b); b.Save(Path.Combine(dir, "build-reference-narrow.png")); }
        }
        finally { window.Close(); }
    }
}
