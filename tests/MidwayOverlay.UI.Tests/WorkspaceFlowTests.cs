using System.Net;
using System.Text;
using Avalonia;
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

public sealed class WorkspaceFlowTests
{
    private sealed class PendingSource : HttpMessageHandler
    {
        public int Queries;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("https://api.opendota.com/api/matches/9124305336?meta=1", request.RequestUri!.AbsoluteUri);
            Interlocked.Increment(ref Queries);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("""
                    {"match_id":9124305336,"game_mode":19,"lobby_type":12,"duration":2244,
                     "players":[{"player_slot":1,"hero_id":40,"item_neutral":12422,"item_0":1955,
                         "custom_game":{"team":2,"winner":true}}],
                     "metadata":{"data":null,"error":"no gcdata"}}
                    """, Encoding.UTF8, "application/json")
            });
        }
    }

    [AvaloniaFact]
    public async Task RealDrawerConnectsBasicReportReplayReferenceAndHomeShop()
    {
        string dir = Directory.CreateTempSubdirectory("midway-workspace-").FullName;
        var httpSource = new PendingSource();
        using var http = new HttpClient(httpSource);
        var journal = new MatchJournal(new MatchSettlementSource(http), dir);
        var prefs = new FileUserPreferencesStore(Path.Combine(dir,"prefs.json"));
        var data = new EmbeddedFullPackDataProvider();
        using var windows = new NoOpWindowOverlayService();
        var feed = new NoOpGsiStateFeed();
        var vm = new MainOverlayViewModel(data,new SkiaIconCatalog(data.LoadPack().WebpAssets),windows,feed,prefs,dir,journal);
        var drawer = new OverlayDrawerWindow(vm, windows) { Width = 376, Height = 620 };
        void Layout() { Dispatcher.UIThread.RunJobs(); drawer.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2); Dispatcher.UIThread.RunJobs(); }
        void Click(Control control)
        {
            control.BringIntoView(); Layout();
            var p=control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),drawer)!.Value;
            drawer.MouseDown(p,MouseButton.Left);drawer.MouseUp(p,MouseButton.Left);Layout();
        }
        void Capture(string file)
        {
            Layout();
            using var bitmap=drawer.CaptureRenderedFrame();Assert.NotNull(bitmap);
            string dest = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","..","artifacts","screenshots"));
            Directory.CreateDirectory(dest);bitmap!.Save(Path.Combine(dest,file));
        }
        try
        {
            drawer.Show(); Layout();
            Click(drawer.FindControl<Button>("OpenReportsButton")!);
            Assert.True(vm.IsReportsTab);
            Assert.False(vm.ShowSearchShortcut);
            vm.RefreshGsiReadiness(GsiConfigState.Installed, true);
            var capture = drawer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReportCaptureButton");
            Assert.False(drawer.FindControl<ScrollViewer>("ReportCapturePanel")!.IsEffectivelyVisible);
            Click(capture);
            Assert.True(drawer.FindControl<CheckBox>("ReportsAutoCaptureSwitch")!.IsEffectivelyVisible);
            Click(drawer.FindControl<CheckBox>("AutoLookupToggle")!);
            Assert.True(prefs.Load().AutoLookupReports);
            Click(capture);
            vm.Reports.MatchNumber="9124305336";
            await vm.Reports.QueryCommand.ExecuteAsync(null); Layout();
            Assert.Equal(1,httpSource.Queries);
            Assert.True(vm.Reports.NeedsDetail);
            Assert.Contains(".dem",vm.Reports.PendingNotice);
            var oldId=Assert.Single(journal.Runs).Id;
            var asm=typeof(WorkspaceFlowTests).Assembly;
            await using(var input=asm.GetManifestResourceStream(asm.GetManifestResourceNames()
                .Single(n=>n.EndsWith("9124305336-sanitized.dem",StringComparison.Ordinal)))!)
                await vm.Reports.ImportFileAsync(input,"9124305336.dem");
            Layout();
            Assert.Equal(oldId,Assert.Single(journal.Runs).Id);
            var venom=vm.Reports.Current!.Players.Single(p=>p.Player.HeroId==40);
            vm.Reports.PickPlayerCommand.Execute(venom);
            Assert.Equal(1_133_636,venom.Player.TotalDamage);
            Capture("workspace-9124305336-report.png");
            vm.Reports.SaveAsBuildCommand.Execute(null);
            Assert.True(vm.IsBuildTab);Assert.True(vm.Builds.IsEditor);
            vm.Builds.DraftName="剧毒 · 毒蛇挂坠";
            vm.Builds.SavePlan();vm.Builds.UsePlan(Assert.Single(vm.Builds.Plans));
            vm.SwitchSectionCommand.Execute("Shop");
            vm.EquipmentQuery = "宽容";
            feed.PushSnapshot(new(true,"npc_dota_hero_venomancer",null,2130,
                ["item_dc_spell_prism","item_dark_carnival_souvenir_activator"],83) {
                MatchId=9124305337UL,HasMidwayEvidence=true,IsLocalParticipant=true,PlayerSlot=1,
                GameState="DOTA_GAMERULES_STATE_GAME_IN_PROGRESS", InventorySlots=[
                    new("slot1","item_dc_spell_prism"),new("neutral0","item_dark_carnival_souvenir_activator")]
            });
            Layout();
            Assert.True(vm.IsShopTab && vm.Builds.HasReference);
            Assert.Contains("剧毒",vm.Builds.HomeCaption);
            Assert.Contains(vm.Builds.Progress,p=>p.Title.Contains("毒蛇挂坠") && p.Status.Contains("待确认"));
            Assert.Contains(vm.Builds.Progress,p=>p.Title=="法术棱镜" && p.Met);
            var hints=drawer.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.IsEffectivelyVisible).Select(t=>t.Text).ToArray();
            Assert.Contains(hints,t=>t?.Contains("方案关注")==true);
            Capture("workspace-9124305336-home.png");
            // 另一场的迟到终局只影响对应战报，不能改当前选中的英雄或取消本局 Build。
            feed.PushSnapshot(new(true,"npc_dota_hero_lina",null,0,[],2244) {
                MatchId=9124305336,HasMidwayEvidence=true,IsLocalParticipant=true,PlayerSlot=3,
                GameState="DOTA_GAMERULES_STATE_POST_GAME",InventorySlots=[]
            });
            Assert.True(vm.Builds.HasReference);
            Assert.Equal("剧毒术士", vm.SelectedHero?.Name);
            vm.Builds.OpenWorkspaceCommand.Execute(null);Assert.True(vm.IsBuildTab && vm.IsInputPage);
            drawer.KeyPress(Key.Escape,RawInputModifiers.None,PhysicalKey.Escape,null);
            drawer.KeyRelease(Key.Escape,RawInputModifiers.None,PhysicalKey.Escape,null);
            Assert.True(vm.IsShopTab && vm.ShowSearchShortcut);

            // 在结算页给下一局选方案时，重复的 POST_GAME 不能将其绑回刚结束的一局。
            vm.AutoLookupReports = false;
            var terminal = new GameLiveSnapshot(true,"npc_dota_hero_venomancer",null,0,[],2244) {
                MatchId=9124305337,HasMidwayEvidence=true,IsLocalParticipant=true,PlayerSlot=1,
                GameState="DOTA_GAMERULES_STATE_POST_GAME",InventorySlots=[]
            };
            feed.PushSnapshot(terminal);
            Assert.False(vm.Builds.HasReference);
            vm.Builds.UsePlan(Assert.Single(vm.Builds.Plans));
            feed.PushSnapshot(terminal);
            feed.PushSnapshot(terminal with { MatchId = 9124305338, GameState = "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS" });
            Assert.True(vm.Builds.HasReference);
        }
        finally
        {
            drawer.Close();vm.Dispose();
            Directory.Delete(dir,true);
        }
    }

    [AvaloniaFact]
    public async Task SameMatchSettlementAfterDisconnectClosesOnlyItsBoundBuild()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var windows = new NoOpWindowOverlayService();
        using var http = new HttpClient(new PendingSource());
        var journal = new MatchJournal(new MatchSettlementSource(http), null);
        var feed = new NoOpGsiStateFeed();
        using var vm = new MainOverlayViewModel(data, new SkiaIconCatalog(data.LoadPack().WebpAssets),
            windows, feed, new InMemoryPreferencesStore(), journal: journal);
        vm.Builds.CreateFromReport(new MatchPlayer { HasShard = true }, "npc_dota_hero_venomancer");
        vm.Builds.SavePlan();
        var plan = Assert.Single(vm.Builds.Plans);
        vm.Builds.UsePlan(plan);
        var live = new GameLiveSnapshot(true,"npc_dota_hero_venomancer",null,2130,[],83) {
            MatchId=9124305336,HasMidwayEvidence=true,IsLocalParticipant=true,PlayerSlot=1,
            GameState="DOTA_GAMERULES_STATE_GAME_IN_PROGRESS",InventorySlots=[]
        };
        feed.PushSnapshot(live);
        feed.PushSnapshot(GameLiveSnapshot.Disconnected);
        Assert.True(vm.Builds.HasReference);
        var asm = typeof(WorkspaceFlowTests).Assembly;
        await using var input = asm.GetManifestResourceStream(asm.GetManifestResourceNames()
            .Single(n => n.EndsWith("9124305336-sanitized.dem", StringComparison.Ordinal)))!;
        var ended = await journal.ImportForMatchAsync(9124305336, input, "9124305336.dem", default);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(RunPhase.Ended, ended.Phase);
        Assert.Equal(plan.Plan.Id, ended.ReferencePlan?.Id);
        Assert.False(vm.Builds.HasReference);
        vm.Builds.UsePlan(plan);
        feed.PushSnapshot(live with { GameState = "DOTA_GAMERULES_STATE_POST_GAME" });
        feed.PushSnapshot(live with { MatchId = 9124305337 });
        Assert.True(vm.Builds.HasReference);
    }
}
