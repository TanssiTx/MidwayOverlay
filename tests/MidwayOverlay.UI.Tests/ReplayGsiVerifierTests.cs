using System.Net;
using System.Text;
using MidwayOverlay.Services;
using MidwayOverlay.Models;

namespace MidwayOverlay.UI.Tests;

public class ReplayGsiVerifierTests
{
    [Fact]
    public void OnlyEnginePlaybackMessagesIdentifyAReplayAndFailureRevokesTheRequest()
    {
        var log = new DotaReplayPlayback();
        log.ObserveLine("[Allies] Player: [Demo] Requesting playback of 'replays/123.dem'");
        Assert.Null(log.Current);
        log.ObserveLine("12/10 19:48:05 [Demo] Requesting playback of 'replays/123_42.dem'");
        var request=Assert.IsType<DotaReplayPlayback.Playback>(log.Current);
        Assert.Equal(123UL,request.MatchId); Assert.False(request.Confirmed);
        log.ObserveLine("[Demo] Playing back demo: 'replays/123_42.dem' at tick 99");
        Assert.Same(request,log.Current); Assert.True(request.Confirmed);
        log.ObserveLine("[Demo] Requesting playback of 'replays/456.dem'");
        Assert.NotSame(request,log.Current);
        log.ObserveLine("[DemoFile] CDemoFile::Open: couldn't open file replays/456.dem for reading.");
        Assert.Null(log.Current);
    }

    [Fact(Timeout=60000)]
    public async Task VerifiedJsonCanBeImportedAgainWithoutDuplicatingHistory()
    {
        using var http = new HttpClient();
        var source = new MatchSettlementSource(http);
        await using var journal = new MatchJournal(source,null);
        byte[] bytes; ulong id; int affixes;
        if (Environment.GetEnvironmentVariable("MIDWAY_TEST_VERIFIED_REPORT") is { Length: > 0 } path)
        {
            bytes=await File.ReadAllBytesAsync(path); id=9128211948; affixes=104;
        }
        else
        {
            var a=typeof(ReplayGsiVerifierTests).Assembly;
            using var raw=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(x=>x.EndsWith("9124305336-sanitized.dem")))!;
            var original=await source.ImportAsync(raw,"sample.dem",default);
            bytes=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(original,OverlayJsonContext.Default.MatchReport);
            id=9124305336; affixes=71;
        }
        foreach (var _ in new[]{1,2})
        {
            using var input=new MemoryStream(bytes);
            var run=await journal.ImportForMatchAsync(id,input,"verified.json",default);
            Assert.Equal(RunPhase.Reference,run.Phase); Assert.Equal(id,run.Report!.MatchId);
            Assert.Equal(4,run.Report.Players.Length); Assert.Equal(affixes,run.Report.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
        }
        Assert.Single(journal.Runs);
    }
    [Theory(Timeout=60000)]
    [InlineData(9124305336L,true)]
    [InlineData(9128211948L,false)]
    public async Task ReplayCaptureRequiresNewPlaybackEvidenceAndSameNumberSettlement(long id,bool valid)
    {
        var root=Directory.CreateTempSubdirectory("replay-option-");
        try
        {
            var a=typeof(ReplayGsiVerifierTests).Assembly;
            var replays=root.CreateSubdirectory("replays");
            var console=Path.Combine(root.FullName,"console.log");
            var request=$"[Demo] Requesting playback of 'replays/{id}.dem'\n";
            await File.WriteAllTextAsync(console,request); // 上次运行的记录不能触发本次采集。
            using(var src=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(x=>x.EndsWith("9124305336-sanitized.dem")))!)
            using(var dst=File.Create(Path.Combine(replays.FullName,id+".dem"))) src.CopyTo(dst);
            using var http=new HttpClient(new SocketsHttpHandler {UseProxy=false});
            await using var journal=new MatchJournal(new MatchSettlementSource(http),root.FullName);
            using var verifier=new ReplayGsiVerifier(root.FullName,new MatchSettlementSource(http),()=>replays.FullName,new CaptureLog(Path.Combine(root.FullName,"logs")),journal);
            var result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int triggers=0,personal=0;
            verifier.Changed+=s=>{
                if(s.StartsWith("收到比赛")) Interlocked.Increment(ref triggers);
                if(s.Contains("已采集")||s.Contains("核验未完成")) result.TrySetResult(s);
            };
            await using var feed=new LocalHttpGsiStateFeed("fixture",0);
            feed.RouteReplayFrame=verifier.TryObserve;
            feed.AuthenticatedFrame+=(_,_,_)=>Interlocked.Increment(ref personal);
            await feed.StartAsync();
            async Task Post(long number,string state,string token="fixture",string role="watching")
            {
                using var b=new StringContent($$$"""{"auth":{"token":"{{{token}}}"},"map":{"matchid":"{{{number}}}","game_state":"{{{state}}}","customgamename":"unknown_event_fixture"},"player":{"activity":"{{{role}}}"}}""",Encoding.UTF8,"application/json");
                using var r=await http.PostAsync($"http://127.0.0.1:{feed.Port}/",b);
                Assert.Equal(token=="fixture"?HttpStatusCode.OK:HttpStatusCode.Forbidden,r.StatusCode);
            }
            const string playing="DOTA_GAMERULES_STATE_GAME_IN_PROGRESS",end="DOTA_GAMERULES_STATE_POST_GAME";
            await Post(id,playing); Assert.Equal(1,personal);
            verifier.Enable(true);
            await Post(id,playing); await Post(id,end); // 仅观战，即使已有同号文件也不算播放。
            Assert.Equal(3,personal);
            await File.AppendAllTextAsync(console,request);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int count;
            do
            {
                count=personal; await Task.Delay(20,deadline.Token); await Post(id,end);
            } while(count!=personal); // 读到新的播放记录，但没有同场对局中帧。
            await Post(id,playing,role:"playing"); await Post(id,end,role:"playing");
            Assert.Equal(count+2,personal); // 播放请求不能拦截实战。
            await Post(id,playing); await Post(id,end,"wrong");
            Assert.Equal(0,triggers);
            await Post(id,end); await Post(id,end);
            string status=await result.Task.WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal(1,triggers);Assert.Equal(count+2,personal);
            var path=Path.Combine(verifier.DirectoryPath,id+".json");
            Assert.Equal(valid,File.Exists(path));
            if(valid) Assert.Equal(71,CaptureFiles.Read(path,OverlayJsonContext.Default.MatchReport).Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
            else Assert.Contains("未完成",status);
            Assert.Equal(valid ? 1 : 0,journal.Runs.Count);
            if(valid) Assert.Equal(RunPhase.Reference,journal.Runs.Single().Phase);
            verifier.Enable(false);await Post(id,playing);Assert.Equal(count+3,personal);
        }
        finally {root.Delete(true);}
    }
}
