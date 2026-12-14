using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public class WebsitePublicationTests
{
    private const string PublicId="a1B2c3D4e5F6g7H8i9J0kL";
    private static async Task<MatchReport> Sample(HttpClient http)
    {
        var a=typeof(WebsitePublicationTests).Assembly;
        using var dem=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(k=>k.EndsWith("9124305336-sanitized.dem",StringComparison.Ordinal)))!;
        return await new MatchSettlementSource(http).ImportAsync(dem,"sample.dem",default);
    }
    private static void AssertPrivate(string json)
    {
        foreach(var forbidden in new[]{"match_id","9124305336","start_time","activityTable","personaname","steamid","revokeToken","captureRunId","protectedToken","publicationId"})
            Assert.DoesNotContain(forbidden,json,StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact(Timeout=60000)]
    public async Task DownloadedAnonymousWorkSurvivesRestartAndCanBecomeANewBuildWithoutInventingAMatchId()
    {
        var dir=Directory.CreateTempSubdirectory("midway-public-reader-");
        var data=new EmbeddedFullPackDataProvider();var pack=data.LoadPack();var catalog=new ActivityCatalog(pack);
        try
        {
            using var http=new HttpClient();var report=await Sample(http);var player=report.Players.Single(p=>p.HeroId==40);
            var projected=WebsitePublicationCodec.ProjectReport(report,player.Slot,catalog);
            var build=BuildShareCodec.PlanFromReport(pack,catalog,player,catalog.HeroKey(40),"剧毒方案",out _);
            var pub=new WebsitePublication(WebsitePublicationCodec.Format,"剧毒方案","","","unknown",WebsitePublicationCodec.ProjectBuild(build),projected);
            AssertPrivate(Encoding.UTF8.GetString(WebsitePublicationCodec.Request(pub,false)));
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new PublicationFile(WebsitePublicationCodec.FileFormat,PublicId,pub),OverlayJsonContext.Default.PublicationFile);
            MainOverlayViewModel App()=>new(data,new SkiaIconCatalog(pack.WebpAssets),new NoOpWindowOverlayService(),
                new NoOpGsiStateFeed(),new InMemoryPreferencesStore(),dir.FullName);
            using(var one=App()){
                one.Builds.ImportPackage(bytes);
                await one.Builds.ReviewSourceCommand.ExecuteAsync(Assert.Single(one.Builds.Plans));
                var run=one.Reports.Current!.Run;
                Assert.Null(run.MatchId);Assert.Equal(RunPhase.Reference,run.Phase);
                Assert.False(one.Reports.CanRefresh);Assert.Equal(PublicId,run.Report!.PublicationId);
                Assert.Equal(71,run.Report.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
                Assert.Equal(40,one.Reports.SelectedPlayer!.Player.HeroId);
                Assert.Equal((report.MetadataVersion,report.EventId,report.ReplayBuild),(run.Report.MetadataVersion,run.Report.EventId,run.Report.ReplayBuild));
                one.Reports.SaveAsBuildCommand.Execute(null);one.Builds.SavePlan();Assert.All(one.Builds.Plans,r=>Assert.Equal(PublicId,r.Plan.Origin!.PublicationId));
                var exported=one.Builds.ExportPackage(one.Builds.Plans[0].Plan);using var doc=JsonDocument.Parse(exported);
                Assert.Equal(PublicId,WebsitePublicationCodec.ReadFile(doc.RootElement).PublicationId);
                one.Builds.ExtractCleanCommand.Execute(one.Builds.Plans[0]);var clean=one.Builds.Plans.Single(r=>!r.HasReport);
                Assert.DoesNotContain(PublicId,Encoding.UTF8.GetString(one.Builds.ExportPackage(clean.Plan)));
            }
            await using var opened=new MatchJournal(new MatchSettlementSource(http),dir.FullName);await opened.Ready;
            Assert.Equal(PublicId,Assert.Single(opened.Runs).Report!.PublicationId);
            using var raw=new MemoryStream(Encoding.UTF8.GetBytes(projected.GetRawText()));
            await Assert.ThrowsAsync<InvalidDataException>(()=>new MatchSettlementSource(http).ImportAsync(raw,"old.json",default));
        } finally{dir.Delete(true);}
    }

    [AvaloniaFact(Timeout=60000)]
    public async Task DesktopPreviewIsLocalAndRetryKeepsOneOwnerAcrossTimeoutAndRestart()
    {
        var dir=Directory.CreateTempSubdirectory("midway-publish-test-");var data=new EmbeddedFullPackDataProvider();var pack=data.LoadPack();var cat=new ActivityCatalog(pack);
        var transport=new RecordedServer();using var http=new HttpClient(transport);
        try
        {
            var source=await Sample(http);var player=source.Players.Single(p=>p.HeroId==40);
            var service=new WebsitePublicationService(dir.FullName,new Uri("http://127.0.0.1:18732/"),http);
            var plan=BuildShareCodec.PlanFromReport(pack,cat,player,cat.HeroKey(40),"剧毒 · 测试",out _);
            using var doc=JsonDocument.Parse(PortableSettlementCodec.WritePortableJson(source,cat));
            plan=plan with {Origin=new(player.Slot,doc.RootElement.Clone())};
            using var vm=new WebsitePublishViewModel(service,cat,pack,plan,null,null);
            var w=new WebsitePublishWindow { DataContext=vm };
            try{
                w.Show();Dispatcher.UIThread.RunJobs();Assert.Equal("方案和来源战报",vm.Scope);
                vm.SubmitToPlaza=true;vm.PreviewCommand.Execute(null);Assert.True(vm.IsPreview);AssertPrivate(vm.PublicJson);
                Assert.Equal(0,transport.Posts);
                if(Environment.GetEnvironmentVariable("PUBLICATION_EVIDENCE") is {Length:>0} folder){
                    Directory.CreateDirectory(folder);w.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                    using var frame=w.CaptureRenderedFrame();Assert.NotNull(frame);frame.Save(Path.Combine(folder,"desktop-publish-preview.png"));
                }
                await vm.ConfirmCommand.ExecuteAsync(null);Assert.True(vm.IsPreview);Assert.Equal("sending",Assert.Single(service.List()).State);
                await vm.ConfirmCommand.ExecuteAsync(null);Assert.True(vm.IsManager);Assert.Equal("待审核",Assert.Single(vm.Owned).Status);
                Assert.Equal(2,transport.Posts);Assert.True(transport.SameToken);Assert.Equal(1,transport.Created);
                var owner=Assert.Single(service.List());Assert.DoesNotContain(transport.TestToken!,File.ReadAllText(Directory.GetFiles(dir.FullName,"*.json",SearchOption.AllDirectories).Single()));
                var fresh=new WebsitePublicationService(dir.FullName,new Uri("http://127.0.0.1:18732/"),http);
                Assert.Equal(owner.Id,(await fresh.RefreshAsync(owner,default)).Id);
                vm.RequestRevokeCommand.Execute(vm.Owned[0]);Assert.Equal(0,transport.Deletes);
                await vm.RevokeCommand.ExecuteAsync(null);Assert.Equal(1,transport.Deletes);Assert.Empty(service.List());
            }finally {w.Close();}
        }finally{dir.Delete(true);}
    }

    [Fact(Timeout=60000)]
    public async Task NativeHttpContractAgainstConfiguredLoopbackOrRecordedService()
    {
        var dir=Directory.CreateTempSubdirectory("midway-native-wire-");
        try
        {
            var transport=new RecordedServer {LoseInitialReply=false};using var fake=new HttpClient(transport);
            var target=Environment.GetEnvironmentVariable("MIDWAY_TEST_PUBLICATION_LOOPBACK");
            var uri=new Uri(target??"http://127.0.0.1:18732/");
            Assert.Equal("127.0.0.1",uri.Host);Assert.Equal("http",uri.Scheme);
            var client=new WebsitePublicationService(dir.FullName,uri,target is null?fake:null);
            var build=new PublicationBuild(1,null,[new BuildGoal(BuildGoalKind.Equipment,["item_blink"])],null);
            var work=new WebsitePublication(WebsitePublicationCodec.Format,"隔离验收：目标方案","无配装槽位","","unknown",build,null);
            var r=await client.PublishAsync(work,false,default);Assert.Equal("link",r.State);
            if(target is not null){
                using var reader=new HttpClient();using var json=JsonDocument.Parse(await reader.GetByteArrayAsync(new Uri(uri,"api/publications/"+r.Id)));
                var file=WebsitePublicationCodec.ReadFile(json.RootElement);Assert.Equal(r.Id,file.PublicationId);Assert.Null(file.Publication.Report);
            }
            await client.RevokeAsync(r,default);
            Assert.Empty(client.List());
            if(target is not null && Environment.GetEnvironmentVariable("MIDWAY_TEST_LOCAL_BUILD_PACKAGE") is {Length:>0} path)
            {
                var plan=JsonSerializer.Deserialize(await File.ReadAllBytesAsync(path),OverlayJsonContext.Default.BuildPackage)!.Plan;
                var pack=new EmbeddedFullPackDataProvider().LoadPack();
                var cat=new ActivityCatalog(pack);var origin=plan.Origin!;
                var original=WebsitePublicationCodec.OriginReport(origin);
                var combined=work with {Title="桌面验收 · 剧毒方案",Build=WebsitePublicationCodec.ProjectBuild(plan),
                    Report=WebsitePublicationCodec.ProjectReport(original,origin.PlayerSlot,cat)};
                var posted=await client.PublishAsync(combined,false,default);
                try
                {
                    using var reader=new HttpClient();
                    var publicBytes=await reader.GetByteArrayAsync(new Uri(uri,"api/publications/"+posted.Id));
                    string text=Encoding.UTF8.GetString(publicBytes);
                    Assert.DoesNotContain(original.MatchId.ToString(),text);Assert.DoesNotContain(plan.Id,text);
                    using var json=JsonDocument.Parse(publicBytes);var file=WebsitePublicationCodec.ReadFile(json.RootElement);
                    var received=PortableSettlementCodec.ReadPublicReport(file.Publication.Report!.Value,file.PublicationId);
                    Assert.Equal(original.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0),received.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
                    Assert.Equal(original.Rounds.Length,received.Rounds.Length);Assert.Equal(plan.Goals.Length,file.Publication.Build!.Goals.Length);
                    Assert.Equal(origin.PlayerSlot,received.PublicationPlayerSlot);
                }
                finally{await client.RevokeAsync(posted,default);}
            }
        }finally{dir.Delete(true);}
    }
    [Fact]
    public void SupportsCustomHttpsEndpointAndRejectsPlainRemoteHttp()
    {
        var custom = new WebsitePublicationService(null, new Uri("https://plaza.example.org/"));
        Assert.False(custom.IsLocal);
        Assert.Equal("plaza.example.org", custom.HostLabel);
        Assert.Throws<ArgumentException>(() => new WebsitePublicationService(null, new Uri("http://plaza.example.org/")));
        Assert.Throws<ArgumentException>(() => new WebsitePublicationService(null, new Uri("https://plaza.example.org/sub/")));
        Assert.Throws<ArgumentException>(() => new WebsitePublicationService(null, new Uri("https://user:pass@plaza.example.org/")));
    }

    [Fact(Timeout = 60000)]
    public async Task SelfHostedSiteDoesNotUseAnotherServersReceipts()
    {
        var dir = Directory.CreateTempSubdirectory("midway-owners-");
        try
        {
            var endpoints = ServiceEndpoints.Parse("https://guide.example.org/", "https://plaza.example.org:8443");
            using var fake = new HttpClient(new RecordedServer { LoseInitialReply=false, Host="plaza.example.org" });
            var writer = new WebsitePublicationService(dir.FullName, endpoints.Publications, fake);
            var build = new PublicationBuild(1,null,[new BuildGoal(BuildGoalKind.Equipment,["item_blink"])],null);
            var work = new WebsitePublication(WebsitePublicationCodec.Format,"测试方案","","","unknown",build,null);
            var receipt = await writer.PublishAsync(work,false,default);
            Assert.Equal("plaza.example.org:8443", writer.HostLabel);
            Assert.Equal(new Uri(endpoints.Publications, "s/" + receipt.Id), writer.Link(receipt));
            Assert.Single(new WebsitePublicationService(dir.FullName,endpoints.Publications).List());
            Assert.Empty(new WebsitePublicationService(dir.FullName,ServiceEndpoints.DefaultPublications).List());
            Assert.Empty(new WebsitePublicationService(dir.FullName,new Uri("https://plaza.example.org/")).List());
            Assert.Empty(new WebsitePublicationService(dir.FullName,new Uri("https://plaza.example.org-8443/")).List());
        }
        finally { dir.Delete(true); }
    }

    [AvaloniaFact(Timeout=60000)]
    public async Task BrowserDownloadReopensInDesktopWithoutNetwork()
    {
        var root=Directory.CreateTempSubdirectory("midway-public-cross-");
        try
        {
            var pack=new EmbeddedFullPackDataProvider();using var http=new HttpClient();
            byte[] bytes;
            if(Environment.GetEnvironmentVariable("MIDWAY_TEST_BROWSER_PUBLICATION") is {Length:>0} file)
                bytes=await File.ReadAllBytesAsync(file);
            else
            {
                var cat=new ActivityCatalog(pack.LoadPack());var source=await Sample(http);var snapshot=WebsitePublicationCodec.ProjectReport(source,1,cat);
                bytes=JsonSerializer.SerializeToUtf8Bytes(new PublicationFile(WebsitePublicationCodec.FileFormat,PublicId,
                    new(WebsitePublicationCodec.Format,"测试","","","unknown",new(1,null,[new BuildGoal(BuildGoalKind.Equipment,["item_blink"])],null),snapshot)),OverlayJsonContext.Default.PublicationFile);
            }
            using var vm=new MainOverlayViewModel(pack,new SkiaIconCatalog(pack.LoadPack().WebpAssets),new NoOpWindowOverlayService(),
                new NoOpGsiStateFeed(),new InMemoryPreferencesStore(),root.FullName);
            vm.Builds.ImportPackage(bytes);var row=Assert.Single(vm.Builds.Plans);
            await vm.Builds.ReviewSourceCommand.ExecuteAsync(row);
            Assert.Null(vm.Reports.Current!.Run.MatchId);Assert.False(vm.Reports.CanRefresh);Assert.Equal(4,vm.Reports.Current.Players.Length);
            Assert.Equal(1,vm.Reports.SelectedPlayer!.Player.Slot);
        }finally{root.Delete(true);}
    }
    private sealed class RecordedServer:HttpMessageHandler
    {
        public string Host = "127.0.0.1";
        public int Posts,Created,Deletes;public string? TestToken;public bool SameToken;public bool LoseInitialReply=true;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Assert.Equal(Host,req.RequestUri!.Host);Assert.False(req.Headers.Contains("Origin"));
            var token=req.Headers.Authorization!.Parameter;Assert.Equal(43,token!.Length);TestToken??=token;
            SameToken=token==TestToken;
            if(req.Method==HttpMethod.Delete){Deletes++;return new(HttpStatusCode.NoContent);}
            string state="pending";
            if(req.Method==HttpMethod.Post){
                Posts++;if(Posts==1)Created++;
                var body=await req.Content!.ReadAsStringAsync(ct);AssertPrivate(body);
                using var doc=JsonDocument.Parse(body);state=doc.RootElement.GetProperty("visibility").GetString()=="plaza"?"pending":"link";
                if(Posts==1&&LoseInitialReply)throw new TaskCanceledException("simulated response loss");
            }
            return new(HttpStatusCode.OK){Content=new StringContent("{\"id\":\""+PublicId+"\",\"state\":\""+state+"\",\"url\":\"/s/"+PublicId+"\"}")};
        }
    }
}
