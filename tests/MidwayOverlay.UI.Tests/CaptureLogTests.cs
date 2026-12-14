using System.Net;
using System.Text;
using MidwayOverlay.Services;

namespace MidwayOverlay.UI.Tests;

public class CaptureLogTests
{
    [Fact(Timeout=60000)]
    public async Task CaptureLogOmitsTokensAndPrivateFieldsFromLoopbackFrames()
    {
        var root = Directory.CreateTempSubdirectory("midway-log-test-");
        try
        {
            var logger = new CaptureLog(root.FullName);
            await using var feed = new LocalHttpGsiStateFeed("test-only-token",0);
            feed.RequestRejected += reason => logger.Write("拒收", reason);
            feed.AuthenticatedFrame += (s, _, _) => logger.Frame(s, "已接收");
            await feed.StartAsync();
            int port = feed.Port;
            using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false });
            async Task Post(string role,string state,string token,HttpStatusCode expected)
            {
                using var body = new StringContent($$"""{"auth":{"token":"{{token}}"},"map":{"matchid":"9124305336","game_state":"{{state}}","customgamename":"dark_carnival"},"player":{"activity":"{{role}}"},"private":"not-for-log"}""",Encoding.UTF8,"application/json");
                using var r=await http.PostAsync($"http://127.0.0.1:{port}/",body);
                Assert.Equal(expected,r.StatusCode);
            }
            const string end="DOTA_GAMERULES_STATE_POST_GAME";
            await Post("playing",end,"incorrect",HttpStatusCode.Forbidden);
            await Post("watching",end,"test-only-token",HttpStatusCode.OK);
            await Post("playing","DOTA_GAMERULES_STATE_GAME_IN_PROGRESS","test-only-token",HttpStatusCode.OK);
            await Post("playing",end,"test-only-token",HttpStatusCode.OK);
            await feed.StopAsync();
            string log=File.ReadAllText(logger.FilePath);
            foreach(var text in new[]{"403","POST_GAME","对局中","观战、菜单或非本人","9124305336"}) Assert.Contains(text,log);
            Assert.DoesNotContain("test-only-token",log); Assert.DoesNotContain("not-for-log",log);
            Assert.False(Directory.Exists(Path.Combine(root.FullName,"matches")));
            Assert.False(Directory.Exists(Path.Combine(root.FullName,"captures")));
        }
        finally {root.Delete(true);}
    }

    [Fact]
    public void RotationExpiryAndDedupTouchOnlyOwnedLogs()
    {
        var root=Directory.CreateTempSubdirectory("midway-log-test-");
        try
        {
            string P(string name)=>Path.Combine(root.FullName,name);
            foreach(var name in new[]{"capture.log.previous","my-note.txt"}) {File.WriteAllText(P(name),"old");File.SetLastWriteTimeUtc(P(name),DateTime.UtcNow.AddDays(-8));}
            File.WriteAllBytes(P("capture.log"),new byte[256*1024]);
            var logger=new CaptureLog(root.FullName);
            Assert.True(logger.Write("接收","已认证",true)); Assert.True(logger.Write("接收","已认证",true));
            Assert.Single(File.ReadAllLines(P("capture.log"))); Assert.True(File.Exists(P("capture.log.previous")));
            File.SetLastWriteTimeUtc(P("capture.log.previous"),DateTime.UtcNow.AddDays(-8));
            Assert.True(new CaptureLog(root.FullName).Write("启动","新会话"));
            Assert.False(File.Exists(P("capture.log.previous"))); Assert.True(File.Exists(P("my-note.txt")));
        }
        finally {root.Delete(true);}
    }
}
