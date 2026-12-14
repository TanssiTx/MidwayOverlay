using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class WorkshopParityTests
{
    private static readonly string Evidence = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
        "..", "..", "..", "..", "..", "artifacts", "workshop-checks"));
    private static readonly EmbeddedFullPackDataProvider Data = new();
    private static string WebCode(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+','-').Replace('/','_');
    private const string Fixture = """[1,"27160998/27219811","hoodwink",11,[null,null,null,null,null,["item_greater_crit",[["is-1",4],["is-1",4],["is-5",3]]]]]""";

    [AvaloniaFact]
    public void WebBuildHasSixOrderedSlotsAndMatchesHeroAndSocketCalculations()
    {
        var pack = Data.LoadPack();
        var code = WebCode(Fixture);
        Assert.True(BuildShareCodec.TryUnpackBuildLink("#view=builder&b=" + code, pack, out var d, out var error), error);
        var loadout = d!.Loadout;
        Assert.Equal("森海飞霞", d.Hero.Name);
        Assert.Equal(11, loadout.Level);
        var calc = BuildWorkshopCalculator.ComputeSlotCalc(loadout.Slots[5]);
        Assert.Equal(250, calc.TotalStatPct); // 两枚 100% 基础强化，均受稀有档 25% 增幅。
        Assert.Equal(125, calc.SocketDetails[0].EffVal);
        var totals = BuildWorkshopCalculator.ComputeBuildTotals(pack, d.Hero, loadout);
        var v = BuildWorkshopCalculator.ComputeHeroPanelValues(d.Hero, 11, totals);
        Assert.Equal(920, v.Hp);
        Assert.Equal(36, v.Str);
        Assert.Equal("391–398", v.AttackText);
        Assert.Equal([7, 6, 8, 7], BuildWorkshopCalculator.BuildHeroDetailSheet(d.Hero, 11, totals).Select(g => g.Rows.Count));
        Assert.True(d.RevisionMismatch);
        Assert.Equal(WebCode(Fixture.Replace(d.Revision, BuildShareCodec.CurrentRevision(pack))), BuildShareCodec.PackBuildCode(pack, d.Hero, loadout));
        Assert.False(BuildShareCodec.TryUnpackBuildLink(WebCode(Fixture.Replace("\"is-5\",3", "\"is-5\",1")), pack, out _, out _));
        using var builds = new BuildWorkspaceViewModel(pack, new(pack), null);
        var ws = builds.Workshop;
        ws.OpenImport(); ws.ImportInputText = code; ws.ParseImport();
        Assert.True(ws.HasImportPreview);
        ws.ImportInputText = "无效输入";
        ws.ApplyImportedToWorkshop();
        Assert.False(ws.HasImportPreview); Assert.Equal(1, ws.HeroLevel);
        ws.ImportInputText = code; ws.ParseImport(); ws.SaveImportedToLibrary();
        Assert.Equal(1, ws.HeroLevel); // 直接存入方案库不替换正在编辑的配装。
        Assert.Equal("item_greater_crit", Assert.Single(builds.Plans).Plan.Loadout!.Slots[5]!.ItemKey);
    }

    [AvaloniaFact]
    public async Task PortableReportAndAnonymousSummaryKeepDifferentContracts()
    {
        var pack = Data.LoadPack(); var catalog = new ActivityCatalog(pack);
        using var http = new HttpClient();
        var source = new MatchSettlementSource(http);
        var asm = typeof(WorkshopParityTests).Assembly;
        using var input = asm.GetManifestResourceStream(asm.GetManifestResourceNames().Single(n => n.EndsWith("9124305336-sanitized.dem")))!;
        var report = await source.ImportAsync(input, "sample.dem", default);
        var file = PortableSettlementCodec.WritePortableJson(report, catalog);
        var imported = await source.ImportAsync(new MemoryStream(file), "portable.json", default);
        Assert.Equal(report.MatchId, imported.MatchId);
        Assert.Equal(report.Rounds.Length, imported.Rounds.Length);
        var original = report.Players.Single(p => p.HeroId == 40);
        var player = imported.Players.Single(p => p.HeroId == 40);
        Assert.Equal(1_133_636, player.TotalDamage);
        var boots = player.Items.Single(i => i.Key == "item_dc_boots_of_bearing");
        Assert.Equal(original.Items.Single(i => i.Key == boots.Key).Affixes, boots.Affixes);
        Assert.Equal(7, boots.Affixes!.Length);
        Assert.Equal(original.BossSources, player.BossSources);
        var simulation = BuildShareCodec.BuildLoadoutFromReport(pack, catalog, player, out string conversionNote);
        Assert.Contains("附属邪异", conversionNote);
        Assert.Equal(6, simulation!.Slots.Length);
        var simBoots = simulation.Slots.Single(s => s?.ItemKey == boots.Key)!;
        Assert.Equal(6, simBoots.Sockets.Length);
        Assert.DoesNotContain(simBoots.Sockets, s => s?.AffixId.StartsWith("eld-",StringComparison.Ordinal) == true);
        string link = PortableSettlementCodec.PackSummaryLink(report, player.Slot);
        var (summary, slot) = PortableSettlementCodec.UnpackSummaryLink(link);
        Assert.Equal(player.Slot, slot); Assert.Equal(0UL, summary.MatchId);
        Assert.Equal(4, summary.Players.Length); Assert.Empty(summary.Rounds);
        Assert.Equal(1_133_636, summary.Players.Single(p => p.Slot == slot).TotalDamage);
        Assert.Throws<InvalidDataException>(() => PortableSettlementCodec.UnpackSummaryLink(WebCode("""["1",true,0,0,0,[]]""")));
        Directory.CreateDirectory(Evidence);
        File.WriteAllBytes(Path.Combine(Evidence,"report.json"),file);
        File.WriteAllText(Path.Combine(Evidence,"summary-link.txt"), link);
    }

    [AvaloniaFact]
    public void CompactAndWideWorkshopSupportEditingAndSharingWithoutGsi()
    {
        var pack = Data.LoadPack();
        using var icons = new SkiaIconCatalog(pack.WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(Data, icons, windows, new NoOpGsiStateFeed(), new InMemoryPreferencesStore());
        var w = new OverlayDrawerWindow(vm, windows) { Width=376, Height=740 };
        void Layout() { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2); Dispatcher.UIThread.RunJobs(); }
        Button Named(string name) => w.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name && b.IsEffectivelyVisible);
        void Click(Control c)
        {
            c.BringIntoView(); Layout();
            var p = c.TranslatePoint(new Point(c.Bounds.Width/2, c.Bounds.Height/2), w)!.Value;
            w.MouseDown(p,MouseButton.Left);w.MouseUp(p,MouseButton.Left); Layout();
        }
        void Capture(string name)
        {
            Layout(); using var frame = w.CaptureRenderedFrame(); Assert.NotNull(frame);
            Directory.CreateDirectory(Evidence); frame.Save(Path.Combine(Evidence,name));
        }
        try
        {
            w.Show(); Layout();
            Assert.True(Named("WindowModeButton").IsEffectivelyEnabled);
            var scroll = w.FindControl<ScrollViewer>("QuickComponentsScroll")!;
            var thumb = scroll.GetVisualDescendants().OfType<Thumb>().Single(t => t.IsEffectivelyVisible);
            var pill = thumb.GetVisualDescendants().OfType<Border>().Single(b=>b.Name=="VisualPill");
            Assert.Equal(14,thumb.Bounds.Height); Assert.Equal(4,pill.Bounds.Height);
            var point = thumb.TranslatePoint(new Point(thumb.Bounds.Width/2,1),w)!.Value;
            w.MouseMove(point); Layout(); Assert.Equal(4,pill.Bounds.Height);
            w.MouseDown(point,MouseButton.Left); w.MouseMove(point + new Vector(35,0)); w.MouseUp(point + new Vector(35,0),MouseButton.Left);
            Layout(); Assert.True(scroll.Offset.X > 0);
            Capture("compact-shop.png");
            Click(Named("OpenBuildTabButton"));
            var ws = vm.Builds.Workshop;
            Assert.True(vm.Builds.IsWorkshop); Assert.True(ws.ShowHeroPicker);
            Capture("compact-heroes.png");
            Click(w.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible &&
                b.Command == ws.ChooseHeroCommand && b.CommandParameter is WorkshopHeroOption { Name: "祈求者" }));
            Assert.Equal("祈求者",ws.SelectedHero.Name);
            Assert.All(ws.CurrentLoadout.Slots, slot => Assert.Null(slot));
            Assert.Equal("祈求者", vm.SelectedHero?.Name);
            Capture("compact-workshop.png");
            var tile = w.GetVisualDescendants().OfType<Button>().Single(b=>b.IsEffectivelyVisible && b.Command==ws.SelectSlotCommand && Equals(b.CommandParameter,5));
            Click(tile); Assert.True(ws.IsCompactLibrary && ws.IsEquipLibrary);
            Capture("compact-equipment.png");
            var pick = w.GetVisualDescendants().OfType<Button>().First(b=>b.IsEffectivelyVisible && b.Command==ws.EquipItemCommand);
            var key = (string)pick.CommandParameter!;
            Click(pick); Assert.Equal(key,ws.CurrentLoadout.Slots[5]?.ItemKey);
            Assert.True(ws.IsCompactSockets);
            Click(w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Command == ws.TargetSocketCommand));
            Assert.True(ws.IsCompactLibrary && ws.IsAffixLibrary);
            Capture("compact-affixes.png");
            Click(w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Command == ws.SocketAffixCommand));
            Assert.NotNull(ws.CurrentLoadout.Slots[5]!.Sockets[0]);
            Click(w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible &&
                b.Command == ws.SetLibraryModeCommand && Equals(b.CommandParameter, "souvenir")));
            Click(w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Command == ws.ToggleSouvenirCommand));
            Assert.Single(ws.SelectedSouvenirs);
            var flex = w.GetVisualDescendants().OfType<Button>().Single(b => b.Command == ws.SetSouvenirTabCommand && Equals(b.CommandParameter, "flex"));
            Click(flex);
            Assert.True(ws.ShowFlex);
            Click(w.GetVisualDescendants().OfType<Button>().Single(b => b.Command == ws.SetSouvenirTabCommand && Equals(b.CommandParameter, "core")));
            Assert.False(ws.ShowFlex);
            Capture("compact-souvenirs.png");
            ws.PlanName = "六格配装"; ws.SaveWorkshopPlan();
            Assert.Single(vm.Builds.Plans);
            vm.ToggleWideModeCommand.Execute(null); w.Width=1100; w.Height=800; Layout();
            Assert.True(ws.IsWideLayout);
            Assert.True(ws.ShowLibrarySection && ws.ShowSocketsSection);
            Capture("wide-workshop.png");
            ws.SetLibraryModeCommand.Execute("equip"); Capture("wide-equipment.png");
            ws.ShowLinkedAffixesCommand.Execute(null); Capture("wide-linked.png");
            ws.PreviewTreeCommand.Execute("full"); ws.ShowDetails = true;
            Capture("wide-totals.png");
            Click(Named("WorkshopShareButton"));
            Assert.True(ws.IsShareOpen); Assert.NotNull(ws.SharePreviewBitmap);
            Directory.CreateDirectory(Evidence);
            File.WriteAllText(Path.Combine(Evidence,"build-link.txt"),ws.ShareLink);
            var png = ws.RenderCurrentShareImage(false)!; var webp = ws.RenderCurrentShareImage(true)!;
            Assert.Equal("PNG",Encoding.ASCII.GetString(png,1,3));
            Assert.Equal("WEBP",Encoding.ASCII.GetString(webp,8,4));
            File.WriteAllBytes(Path.Combine(Evidence,"build-share.png"),png);
            Capture("wide-build-sharing.png");
            ws.CloseShare();
            Click(w.GetVisualDescendants().OfType<Button>().Single(b=>b.IsEffectivelyVisible && Equals(b.Content,"← 方案库")));
            Assert.True(vm.Builds.IsLibrary);
        }
        finally { w.Close(); }
    }

    private sealed class Capture : ILiveMatchCapture
    {
        public bool Enabled;
        public string Status => Enabled ? "等待比赛" : "已关闭";
        public event Action<string>? StatusChanged;
        public void Enable(bool enabled) { Enabled=enabled;StatusChanged?.Invoke(Status); }
        public void Retry() { }
        public string? MatchStatus(ulong matchId) => null;
        public void Dispose() { }
    }

    [AvaloniaFact]
    public async Task ReportGuideAndSharedPreviewLeaveSelectedHistoryUntouched()
    {
        var pack=Data.LoadPack(); using var icons=new SkiaIconCatalog(pack.WebpAssets);
        using var http=new HttpClient(); await using var journal=new MatchJournal(new MatchSettlementSource(http),null);
        using var vm=new ReportsViewModel(journal,new(pack),icons,(_,_)=>{},TimeSpan.Zero);
        using var file=new MemoryStream("""{"guide_format":"midway-settlement-v1","coverage":"basic","match_id":"9124305336","event":{"event_name":"dark_carnival"},"players":[{"player_slot":2,"hero_id":40}]}"""u8.ToArray());
        await vm.ImportFileAsync(file,"web.json");
        var current=vm.Current!; var selected=vm.SelectedPlayer;
        vm.OpenImportCommand.Execute(null);
        var view=new ReportsView{DataContext=vm};
        var window=new Window{Width=376,Height=740,Content=view,Background=Avalonia.Media.Brush.Parse("#080e18")};
        void Layout() { Dispatcher.UIThread.RunJobs();window.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);Dispatcher.UIThread.RunJobs(); }
        try
        {
            window.Show();Layout();
            var guide=view.GetVisualDescendants().OfType<Expander>().Single(e=>e.IsEffectivelyVisible && Equals(e.Header,"在哪里找到录像和 JSON？"));
            guide.IsExpanded=true; guide.BringIntoView(); Layout();
            Directory.CreateDirectory(Evidence);
            using(var frame=window.CaptureRenderedFrame()){Assert.NotNull(frame);frame.Save(Path.Combine(Evidence,"report-import-guide.png"));}
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),t=>t.IsEffectivelyVisible && t.Text==vm.ReplayDirectoryPath);
            var summary=PortableSettlementCodec.PackSummaryLink(current.Run.Report! with {
                Won=true, Players=[new MatchPlayer{Slot=0,HeroId=2,HeroDamage=1200,UnitDamage=300},new MatchPlayer{Slot=1,HeroId=40}]
            },0);
            vm.SharedSummaryInput=summary;vm.ImportSummaryLinkCommand.Execute(null);Layout();
            Assert.Equal("获胜",vm.SummaryPreview!.Title);Assert.Equal(2,vm.SummaryPreview.Players.Length);
            Assert.Equal("1,500",vm.SummaryPreview.Players.Single(p=>p.IsSelected).Metrics[0].Value);
            Assert.Same(current,vm.Current);Assert.Same(selected,vm.SelectedPlayer); Assert.Single(journal.Runs);
            vm.BackToReportCommand.Execute(null);Assert.True(vm.ShowDetail);Assert.Null(Assert.IsType<ReportRunDisplay>(vm.Current).Run.Report!.Won);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void WorkshopProjectionDoesNotOverwriteCustomGoalsOrTheirReference()
    {
        var pack=Data.LoadPack();var catalog=new ActivityCatalog(pack);
        string dir=Directory.CreateTempSubdirectory("midway-manual-goals-").FullName;
        try
        {
            var original=new BuildPlan("original",3,"优先顺序",null,[
                new(BuildGoalKind.Souvenir,["item_dark_carnival_relic_serpent_locket"]),
                new(BuildGoalKind.Equipment,["item_black_king_bar","item_blink"])]);
            var store=new BuildLibraryStore(dir);store.Load();
            store.Save(BuildLibraryStore.Empty with {Plans=[original],Reference=original});
            using(var vm=new BuildWorkspaceViewModel(pack,catalog,dir))
            {
                vm.OpenPlanInWorkshopCommand.Execute(Assert.Single(vm.Plans));
                Assert.True(vm.Workshop.ShowHeroPicker);
                vm.Workshop.ChooseHero(vm.Workshop.WorkshopHeroes.Single(h => h.Name == "剧毒术士"));
                vm.Workshop.SaveWorkshopPlan();
                Assert.Equal(2,vm.Plans.Count);
            }
            using var reopened=new BuildWorkspaceViewModel(pack,catalog,dir);
            var saved=reopened.Plans.Single(p=>p.Plan.Id=="original").Plan;
            Assert.Equal(3,saved.Revision);Assert.Equal(original.Goals[1].Keys.ToArray(),saved.Goals[1].Keys.ToArray());
            Assert.Equal(BuildGoalKind.Souvenir,saved.Goals[0].Kind);Assert.Equal("original",reopened.ActivePlan!.Id);
            Assert.Single(reopened.Plans,p=>p.HasLoadout);
        }
        finally {Directory.Delete(dir,true);}
    }
    private sealed class Prefs : IUserPreferencesStore
    {
        public bool Fail;
        private UserOverlayPrefs _value = UserOverlayPrefs.Default;
        public UserOverlayPrefs Load()=>_value;
        public void Save(UserOverlayPrefs prefs) { if(Fail) throw new IOException("fixture"); _value=prefs; }
    }
    [AvaloniaFact]
    public void CaptureSwitchOnlyStartsAfterReadinessAndSuccessfulSave()
    {
        var pack = Data.LoadPack(); using var icons = new SkiaIconCatalog(pack.WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        var feed = new NoOpGsiStateFeed(); var prefs = new Prefs(); var capture = new Capture();
        using var vm = new MainOverlayViewModel(Data,icons,windows,feed,prefs,liveCapture:capture);
        vm.RefreshGsiReadiness(GsiConfigState.Installed,false);
        Assert.False(vm.Reports.CanChangeCapture);
        Assert.False(vm.CanChangeAutoLookup);
        vm.Reports.AutoCaptureGameCache=true;
        Assert.False(capture.Enabled); Assert.False(vm.Reports.AutoCaptureGameCache);
        vm.RefreshGsiReadiness(GsiConfigState.NeedsUpgrade,true);
        Assert.False(vm.Reports.CanChangeCapture);
        feed.PushSnapshot(new(true,null,null,null,[],0)); Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Reports.CanChangeCapture);
        prefs.Fail=true; vm.Reports.AutoCaptureGameCache=true;
        Assert.False(capture.Enabled); Assert.False(vm.Options.AutoCaptureGameCache); Assert.False(prefs.Load().AutoCaptureGameCache);
        prefs.Fail=false; vm.Reports.AutoCaptureGameCache=true;
        Assert.True(capture.Enabled); Assert.True(vm.Options.CaptureActive); Assert.True(prefs.Load().AutoCaptureGameCache);
        feed.PushSnapshot(GameLiveSnapshot.Disconnected); Dispatcher.UIThread.RunJobs();
        vm.RefreshGsiReadiness(GsiConfigState.Installed,null);
        Assert.True(vm.Reports.CanChangeCapture);
        vm.Reports.AutoCaptureGameCache=false;
        Assert.False(capture.Enabled); Assert.False(vm.Reports.CanChangeCapture);
    }
}
