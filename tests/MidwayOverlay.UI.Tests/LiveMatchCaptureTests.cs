using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.UI.Tests;

public sealed class LiveMatchCaptureTests
{
    private const ulong Id = 9124305336;
    private const string End = "DOTA_GAMERULES_STATE_POST_GAME", Playing = "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS";
    private static readonly ActivityCatalog Catalog = new(new EmbeddedFullPackDataProvider().LoadPack());
    private static byte[] Meta()
    {
        using var s = typeof(LiveMatchCaptureTests).Assembly.GetManifestResourceStream(
            "MidwayOverlay.UI.Tests.Fixtures.Settlement.9124305336.meta.zst")!;
        using var data = new MemoryStream(); s.CopyTo(data); return data.ToArray();
    }
    private sealed class Files : IDisposable
    {
        public readonly string App = Directory.CreateTempSubdirectory("midway-capture-test-").FullName;
        public string Dir => Path.Combine(App,"captures",Id.ToString());
        public string Inbox => Path.Combine(App,"in");
        public Files(int max = 3)
        {
            Directory.CreateDirectory(Inbox);
            CaptureFiles.Write(Path.Combine(App,"live-capture.json"),new CaptureSettings {
                InputDirectory = Inbox, RetrySeconds = 1, MaxAttempts = max, RequestTimeoutSeconds = 3 },OverlayJsonContext.Default.CaptureSettings);
        }
        public void Dispose() => Directory.Delete(App,true);
    }
    private sealed class Locator(bool available = true) : IMatchLocator
    {
        public int Calls;
        public bool Configured => available;
        public string Source => "simulated-gc";
        public Task<ReplayLocation> LocateAsync(ulong id, ulong? account, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (!available) throw new CaptureConfigurationException("需要配置测试会话。");
            return Task.FromResult(new ReplayLocation(id,413,12,[new(1,40,26)]));
        }
    }
    private sealed class Reply(Func<HttpRequestMessage,int,HttpResponseMessage> fn) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) =>
            Task.FromResult(fn(req, Interlocked.Increment(ref Calls)));
    }
    private static void Observe(LiveMatchCapture c, string state = End, ulong? id = Id, bool? own = true, string? custom = "dark_carnival")
    {
        using var payload = JsonDocument.Parse("""{"added":{"unknown":[1,2]},"auth":{"token":"must-not-appear"}}""");
        c.Observe(new GameLiveSnapshot(true, "npc_dota_hero_venomancer",null,100,[],1)
            { GameState = state, MatchId = id, HasMidwayEvidence = custom == "dark_carnival", CustomGameName = custom,
                IsLocalParticipant = own, HeroId = 40, PlayerSlot = 1 }, payload.RootElement,DateTimeOffset.UtcNow);
    }
    private static async Task<CaptureRun> Until(LiveMatchCapture c, Func<CaptureRun,bool> done)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            if (c.Find(Id) is { } r && done(r)) return r;
            await Task.Delay(15, stop.Token);
        }
    }

    [Fact(Timeout = 60000)]
    public async Task AuthenticatedLoopbackOnlyCapturesAfterOptInAndSameParticipantEnd()
    {
        using var fs = new Files();
        var reply = new Reply((_,_) => throw new InvalidOperationException("本地样本不应查网"));
        using var http = new HttpClient(reply); var locator = new Locator();
        await using var journal = new MatchJournal(new MatchSettlementSource(http),fs.App);
        using var capture = new LiveMatchCapture(fs.App,journal,http,Catalog,locator,()=>null,"fixture");
        await using var feed = new LocalHttpGsiStateFeed("test-authorization",0);
        feed.AuthenticatedFrame += capture.Observe;
        await feed.StartAsync();
        using var post = new HttpClient();
        async Task<HttpStatusCode> Frame(string state, string id, string activity, string token = "test-authorization")
        {
            var text = $$$"""{"map":{"game_state":"{{{state}}}","matchid":"{{{id}}}","customgamename":"dark_carnival"},"auth":{"token":"{{{token}}}"},"previously":{"auth":{"token":"also-secret"}},"added":{"unknown":77},"player":{"activity":"{{{activity}}}","player_slot":1},"hero":{"id":40,"name":"npc_dota_hero_venomancer"}}""";
            using var b = new StringContent(text,Encoding.UTF8,"application/json");
            using var r = await post.PostAsync($"http://127.0.0.1:{feed.Port}/",b);
            return r.StatusCode;
        }
        Assert.Equal(HttpStatusCode.OK,await Frame(End,Id.ToString(),"playing"));
        Assert.False(Directory.Exists(capture.DirectoryPath));
        capture.Enable(true);
        Assert.Equal(HttpStatusCode.Forbidden,await Frame(End,Id.ToString(),"playing","incorrect"));
        Assert.Empty(Directory.EnumerateDirectories(capture.DirectoryPath));
        await Frame(Playing,Id.ToString(),"playing");
        await Frame(End,Id.ToString(),"spectating"); await Frame(End,Id.ToString(),"menu");
        await Frame("DOTA_GAMERULES_STATE_DISCONNECT",Id.ToString(),"menu");
        await Frame(End,"0","playing"); await Frame(End,"888","playing");
        Assert.Null(capture.Find(888)); Assert.Null(capture.Find(Id)!.EndReceivedUtc);
        Assert.Equal(0,locator.Calls); Assert.Empty(journal.Runs);
        var source = Path.Combine(fs.Inbox,$"{Id}.meta.bz2");
        await File.WriteAllBytesAsync(source,Meta());
        await Task.WhenAll(Enumerable.Range(0,5).Select(_=>Frame(End,Id.ToString(),"playing")));
        var run = await Until(capture,r=>r.Stage == CaptureStage.Archived);
        Assert.Equal(1,run.Attempts); Assert.Equal(0,locator.Calls); Assert.Equal(0,reply.Calls);
        Assert.Equal("fixture",run.InputContext); Assert.Equal("test-gsi-replay",run.Trigger);
        Assert.True(run.EndReceivedUtc <= run.FirstAttemptUtc && run.FirstAttemptUtc <= run.FirstRawUtc && run.FirstRawUtc <= run.ArchivedUtc);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Meta())),run.Raw!.Sha256);
        Assert.Equal(Meta(),await File.ReadAllBytesAsync(Path.Combine(fs.Dir,run.Raw.File)));
        Assert.Equal(25755,new FileInfo(Path.Combine(fs.Dir,"activity.vbkv")).Length);
        var preserved = CaptureFiles.Read(Path.Combine(fs.Dir,"report.json"),OverlayJsonContext.Default.MatchReport);
        Assert.Equal(run.CaptureRunId,preserved.CaptureRunId); Assert.Equal(1133636,preserved.Players.Single(p=>p.HeroId==40).TotalDamage);
        Assert.True(File.Exists(Path.Combine(fs.Dir,"before-end.json"))); Assert.True(File.Exists(Path.Combine(fs.Dir,"after-end.json")));
        var lines = File.ReadAllLines(Path.Combine(fs.Dir,"gsi.ndjson"));
        Assert.True(lines.Length >= 5);
        foreach (var line in lines)
        {
            Assert.DoesNotContain("secret",line); Assert.DoesNotContain("authorization",line); Assert.DoesNotContain("\"auth\"",line);
            using var json = JsonDocument.Parse(line);
            Assert.Equal(77,json.RootElement.GetProperty("payload").GetProperty("added").GetProperty("unknown").GetInt32());
        }
        var report = Assert.Single(journal.Runs).Report!;
        Assert.Equal(new[] {18,20,20,13},report.Players.Select(p=>p.Items.Sum(i=>i.Affixes?.Length??0)));
        Assert.Equal(1133636,report.Players.Single(p=>p.HeroId==40).TotalDamage);
        File.Delete(source); capture.Enable(false);
        await Frame(Playing,"9999","playing"); Assert.Null(capture.Find(9999));
        await using var reopened = new MatchJournal(new MatchSettlementSource(http),fs.App);
        await reopened.Ready;
        Assert.Equal(run.CaptureRunId,Assert.Single(reopened.Runs).CaptureRunId);
        using var manual = new MemoryStream(Meta());
        var updated = await reopened.ImportForMatchAsync(Id,manual,"manual.meta",default);
        Assert.Null(updated.Report!.CaptureRunId);
        Assert.Equal(run.CaptureRunId,CaptureFiles.Read(Path.Combine(fs.Dir,"report.json"),OverlayJsonContext.Default.MatchReport).CaptureRunId);
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task NormalWindowShowsCapturedReportAfterLeavingGame()
    {
        using var fs = new Files();
        await File.WriteAllBytesAsync(Path.Combine(fs.Inbox,$"{Id}.meta.zst"),Meta());
        using var offline = new HttpClient(new Reply((_,_)=>throw new InvalidOperationException("仅使用本地结算")));
        var journal = new MatchJournal(new MatchSettlementSource(offline),fs.App);
        var capture = new LiveMatchCapture(fs.App,journal,offline,Catalog,new Locator(false),()=>null,"fixture");
        await using var feed = new LocalHttpGsiStateFeed("fixture",0);
        feed.AuthenticatedFrame += capture.Observe;
        var prefs = new InMemoryPreferencesStore();
        prefs.Save(UserOverlayPrefs.Default with { AutoCaptureGameCache = true, VerifyReplaySettlement = true });
        var data = new EmbeddedFullPackDataProvider();
        using var windows = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(data,new SkiaIconCatalog(data.LoadPack().WebpAssets),
            windows,feed,prefs,fs.App,journal,capture,Catalog);
        using var verifier = new ReplayGsiVerifier(fs.App,new MatchSettlementSource(offline),()=>Path.Combine(fs.App,"replays"),
            new CaptureLog(Path.Combine(fs.App,"logs")),journal);
        App.ConnectReplayReceiver(vm,feed,verifier);
        var session = new OverlayWindowSession(vm,windows);
        var drawer = session.Drawer;
        try
        {
            drawer.Show();
            windows.RaiseGameWindowChangedForTest(new(true,new(0,0,1280,720)));
            var button = drawer.FindControl<Button>("WindowModeButton")!;
            HudGroupsAndWindowControlsTests.Click(drawer,button);
            windows.RaiseGameWindowChangedForTest(new(false,default));
            Assert.True(drawer.IsVisible && vm.NormalWindow);
            vm.SwitchSectionCommand.Execute("Reports");
            Assert.True(vm.Reports.ShowImport);
            await feed.StartAsync();
            using var post = new HttpClient(new SocketsHttpHandler { UseProxy=false });
            async Task Send(string state, ulong number = Id, string activity = "playing", string name = "#fixture/opaque")
            {
                // 实况给出 3，结算中的剧毒术士在槽位 1。
                using var body = new StringContent($$$$"""{"auth":{"token":"fixture"},"map":{"matchid":"{{{{number}}}}","game_state":"{{{{state}}}}","customgamename":"{{{{name}}}}"},"player":{"activity":"{{{{activity}}}}","player_slot":3,"gold":549},"hero":{"id":40,"name":"npc_dota_hero_venomancer"},"items":{"slot0":{"name":"item_blink"}}}""",Encoding.UTF8,"application/json");
                using var r = await post.PostAsync($"http://127.0.0.1:{feed.Port}/",body);
                r.EnsureSuccessStatusCode(); Dispatcher.UIThread.RunJobs();
            }
            drawer.UpdateLayout();
            var toggle = drawer.FindControl<CheckBox>("ReportsReplayCapture")!;
            Assert.False(drawer.FindControl<ScrollViewer>("ReportCapturePanel")!.IsEffectivelyVisible);
            HudGroupsAndWindowControlsTests.Click(drawer, drawer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReportCaptureButton"));
            Assert.True(toggle.IsEffectivelyVisible && toggle.IsChecked==true);
            Assert.Equal("录像采集(beta)",toggle.Content);
            HudGroupsAndWindowControlsTests.Click(drawer,toggle);
            Assert.False(prefs.Load().VerifyReplaySettlement); Assert.True(prefs.Load().AutoCaptureGameCache);
            HudGroupsAndWindowControlsTests.Click(drawer,toggle);
            Assert.True(prefs.Load().VerifyReplaySettlement && vm.Options.VerifyReplaySettlement);
            Assert.True(prefs.Load().AutoCaptureGameCache);
            var shots = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"../../../../../artifacts/screenshots"));
            OverlayUiVisualTests.RenderAndSave(drawer,Path.Combine(shots.FullName,"capture-replay-option.png"));
            await Send(End, Id+2, "spectating"); await Send(End, Id+3, name:"another_custom_game");
            Assert.Null(capture.Find(Id+2)); Assert.Null(capture.Find(Id+3));
            await Send(Playing);
            Assert.True(vm.IsGsiSynchronized); Assert.Equal(549,vm.CurrentGold);
            Assert.Empty(journal.Runs); // 非常规名称与普通装备不足以确认活动身份。
            await Send(End); await Send(End);
            await Until(capture,r=>r.Stage==CaptureStage.Archived);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Id,Assert.Single(journal.Runs).MatchId);
            Assert.Equal(4,vm.Reports.Current!.Players.Length);
            Assert.Equal(new[] { 128, 40, 126, 25 }, vm.Reports.Current.Players.Select(p => p.Player.HeroId));
            Assert.Equal((1, "剧毒术士", 1133636L), (vm.Reports.SelectedPlayer!.Player.Slot,
                vm.Reports.SelectedPlayer.Name, vm.Reports.SelectedPlayer.Player.TotalDamage));
            Assert.StartsWith("剧毒术士 · ", Assert.Single(vm.Reports.History).ShortLabel);
            var captureReport = CaptureFiles.Read(Path.Combine(fs.Dir,"report.json"),OverlayJsonContext.Default.MatchReport);
            Assert.Equal(25, captureReport.Players.Single(p => p.Slot == 3).HeroId);
            Assert.True(drawer.GetVisualDescendants().OfType<ReportsView>().Single().FindControl<ScrollViewer>("DetailScroll")!.IsEffectivelyVisible);
            OverlayUiVisualTests.RenderAndSave(drawer,Path.Combine(shots.FullName,"capture-normal-report.png"));
        }
        finally { drawer.Close(); }
    }

    [Fact(Timeout = 60000)]
    public async Task RestartAfter404RetriesOnlyCdnAndPreservesRunAndRoster()
    {
        using var fs = new Files(); var locator = new Locator();
        var replies = new Reply((req,count) => {
            Assert.Equal($"http://replay413.dota2.com.cn/570/{Id}_12.meta.bz2",req.RequestUri!.AbsoluteUri);
            return count == 1 ? new(HttpStatusCode.NotFound) : new(HttpStatusCode.OK) {Content = new ByteArrayContent(Meta())};
        });
        using var http = new HttpClient(replies);
        await using var journal = new MatchJournal(new MatchSettlementSource(http),fs.App);
        Guid first;
        using (var one = new LiveMatchCapture(fs.App,journal,http,Catalog,locator,()=>null,"fixture"))
        {
            one.Enable(true); Observe(one,Playing); Observe(one); Observe(one);
            var pending = await Until(one,r=>r.NextAttemptUtc.HasValue);
            Assert.Equal(CaptureStage.WaitingForMetadata,pending.Stage); Assert.Contains("404",pending.Problem);
            first=pending.CaptureRunId; one.Enable(false);
        }
        Assert.Empty(journal.Runs);
        using var two = new LiveMatchCapture(fs.App,journal,http,Catalog,locator,()=>null,"fixture");
        two.Enable(true);
        var done = await Until(two,r=>r.Stage==CaptureStage.Archived);
        Assert.Equal(first,done.CaptureRunId); Assert.Equal(1,locator.Calls); Assert.Equal(2,replies.Calls);
        Assert.Equal("simulated-gc",done.LocationSource);
        Assert.Equal("valve-cdn",done.Raw!.Source);
        Assert.Equal(26,journal.Runs.Single().Report!.Players.Single(p=>p.HeroId==40).Level);
        Observe(two); Assert.Equal(2,two.Find(Id)!.Attempts);
    }

    [Theory(Timeout = 60000)]
    [InlineData("wrong-id")]
    [InlineData("crc")]
    [InlineData("truncated")]
    public async Task BadRawIsRetainedButCannotProduceACompleteReport(string issue)
    {
        using var fs = new Files(max:1); var locator = new Locator(false);
        using var http = new HttpClient(new Reply((_,_)=>throw new InvalidOperationException("禁止测试联网")));
        await using var journal = new MatchJournal(new MatchSettlementSource(http),fs.App);
        using var capture = new LiveMatchCapture(fs.App,journal,http,Catalog,locator,()=>null,"fixture");
        using var compressed = new SharpCompress.Compressors.ZStandard.DecompressionStream(new MemoryStream(Meta()));
        using var buf = new MemoryStream(); compressed.CopyTo(buf); byte[] bytes = buf.ToArray();
        if (issue == "crc") { int offset = bytes.AsSpan().IndexOf("VBKV"u8); Assert.True(offset > 0); bytes[offset+4] ^= 8; }
        if (issue == "truncated") bytes=bytes[..^15];
        var target = issue == "wrong-id" ? Id+1 : Id;
        await File.WriteAllBytesAsync(Path.Combine(fs.Inbox,$"{target}.meta"),bytes);
        capture.Enable(true); Observe(capture,id:target);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while(capture.Find(target)?.Stage != CaptureStage.Expired) await Task.Delay(10,stop.Token);
        var run = capture.Find(target)!;
        Assert.NotNull(run.FirstRawUtc); Assert.Null(run.ArchivedUtc); Assert.Null(run.ReportId); Assert.Empty(journal.Runs);
        string dir = Path.Combine(capture.DirectoryPath,target.ToString());
        Assert.Single(Directory.GetFiles(dir,"*.raw")); Assert.False(File.Exists(Path.Combine(dir,"activity.vbkv")));
        string log = string.Join("\n",File.ReadLines(Path.Combine(dir,"attempts.ndjson")).Select(s=>JsonDocument.Parse(s).RootElement.GetProperty("result").GetString()));
        Assert.Contains(issue switch {"crc"=>"CRC32","wrong-id"=>"比赛号",_=>"截断"},log);
    }

    [Fact(Timeout = 60000)]
    public async Task DurableReceiptRecoversWithoutSourceOrNetworkEvenAfterWindowExpires()
    {
        using var fs = new Files();
        var locator = new Locator(false); using var http = new HttpClient(new Reply((_,_)=>throw new Exception()));
        await using var journal = new MatchJournal(new MatchSettlementSource(http),fs.App);
        Directory.CreateDirectory(fs.Dir);
        var original = new CaptureRun { CaptureRunId=Guid.NewGuid(), MatchId=Id, Trigger="test-gsi-replay", InputContext="fixture",
            DiscoveredUtc=DateTimeOffset.UtcNow.AddDays(-2),EndReceivedUtc=DateTimeOffset.UtcNow.AddDays(-1), Stage=CaptureStage.WaitingForMetadata,
            FirstAttemptUtc=DateTimeOffset.UtcNow.AddDays(-1),RetryUntilUtc=DateTimeOffset.UtcNow.AddHours(-23),Attempts=2 };
        CaptureFiles.Write(Path.Combine(fs.Dir,"run.json"),original,OverlayJsonContext.Default.CaptureRun);
        var bytes = Meta();
        var sha = Convert.ToHexString(SHA256.HashData(bytes));
        await File.WriteAllBytesAsync(Path.Combine(fs.Dir,"input.part"),bytes);
        var receipt = new CaptureInput(sha+".raw","local-meta","历史输入（已移走）",bytes.Length,sha,original.FirstAttemptUtc.Value,true);
        CaptureFiles.Write(Path.Combine(fs.Dir,"incoming.json"),receipt,OverlayJsonContext.Default.CaptureInput);
        using var capture = new LiveMatchCapture(fs.App,journal,http,Catalog,locator,()=>null,"fixture");
        capture.Enable(true);
        var run = await Until(capture,s=>s.Stage==CaptureStage.Archived);
        Assert.Equal(original.CaptureRunId,run.CaptureRunId); Assert.Equal(2,run.Attempts); Assert.Equal(0,locator.Calls);
        Assert.False(File.Exists(Path.Combine(fs.Dir,"incoming.json"))); Assert.Equal(71,journal.Runs.Single().Report!.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
    }

    [Fact(Timeout = 60000)]
    public async Task BusyLocalFileDoesNotDelayGcAndCanBeCapturedOnceClosed()
    {
        using var fs = new Files();
        var locator = new Locator(false);
        using var http = new HttpClient(new Reply((_,_)=>throw new InvalidOperationException("禁止测试联网")));
        await using var journal = new MatchJournal(new MatchSettlementSource(http),fs.App);
        using var capture = new LiveMatchCapture(fs.App,journal,http,Catalog,locator,()=>null,"fixture");
        using (var writer = new FileStream(Path.Combine(fs.Inbox,$"{Id}.meta"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            await writer.WriteAsync(Meta());
            capture.Enable(true); Observe(capture);
            var pending = await Until(capture,r=>r.Stage==CaptureStage.NeedsConfiguration && r.NextAttemptUtc.HasValue);
            Assert.Null(pending.FirstRawUtc); Assert.Equal(1,locator.Calls); Assert.Empty(journal.Runs);
        }
        var done = await Until(capture,r=>r.Stage==CaptureStage.Archived);
        Assert.Equal(2,done.Attempts); Assert.Equal(1,locator.Calls);
    }

    [Fact]
    public void PreflightChecksOnlyThisGamesLaunchOptionsAndTheActualGsiEndpoint()
    {
        using var fs=new Files();
        var dir=Directory.CreateDirectory(Path.Combine(fs.App,"userdata","42","config")).FullName;
        var file=Path.Combine(dir,"localconfig.vdf");
        string prefix = "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"100\" { \"LaunchOptions\" \"-gamestateintegration\" } \"570\" { ";
        string suffix=" } } } } } }";
        File.WriteAllText(file,prefix+"\"LaunchOptions\" \"-novid -gamestateintegration-disabled\""+suffix);
        Assert.False(GsiConfigInstaller.InspectLaunchOption(fs.App,42));
        File.WriteAllText(file,prefix+"\"LaunchOptions\" \"-novid -gamestateintegration -console\""+suffix);
        Assert.True(GsiConfigInstaller.InspectLaunchOption(fs.App,42));
        Assert.Null(GsiConfigInstaller.InspectLaunchOption(fs.App,43));
        File.WriteAllText(Path.Combine(fs.App,"gameinfo.gi"),"test");
        string token=new('a',64);
        string cfg=File.ReadAllText(GsiConfigInstaller.Install(fs.App,token));
        Assert.Equal(GsiConfigState.Installed,GsiConfigInstaller.InspectContents(cfg,token));
        Assert.Equal(GsiConfigState.NeedsUpgrade,GsiConfigInstaller.InspectContents(cfg.Replace("41955","41999"),token));
        Assert.Equal(GsiConfigState.TokenMismatch,GsiConfigInstaller.InspectContents(cfg,new string('b',64)));
    }

    [Fact]
    public async Task GcCodecValidatesMatchIdAndUsesTheActualCluster()
    {
        await ValveMatchLocator.CheckCodecAsync();
        Assert.Equal($"http://replay151.valve.net/570/{Id}_7.meta.bz2",ValveMatchLocator.MetadataUri(new(Id,151,7,[])).AbsoluteUri);
    }
}
