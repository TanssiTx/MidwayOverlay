using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public class ReleaseUpdateTests
{
    private const string Tag = "v2026.12.10.10", Old = "v2026.12.10.9";
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => Task.FromResult(respond(r));
    }
    private static HttpClient Client(Func<HttpRequestMessage,HttpResponseMessage> f) => new(new Handler(f));
    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) {Content = new StringContent(body)};
    private static string Feed(string digest, long size) => $$"""
        {"tag_name":"{{Tag}}","draft":false,"prerelease":false,"body":"本地更新演练。","assets":[{"name":"{{ReleaseOffer.AssetName(Tag)}}","size":{{size}},"digest":"sha256:{{digest}}"}]}
        """;
    private static byte[] Package(bool extra)
    {
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data,ZipArchiveMode.Create,true))
            foreach (string n in extra ? new[]{ReleaseOffer.Exe,ReleaseOffer.Notices,"other.txt"} : [ReleaseOffer.Exe,ReleaseOffer.Notices])
            { using var s = zip.CreateEntry(n).Open(); s.Write("new"u8); }
        return data.ToArray();
    }

    [Theory]
    [InlineData("v2026.02.29.0")][InlineData("v2026.2.09.0")][InlineData("v2026.12.10.01")][InlineData("v2026.12.10.-1")]
    [InlineData("0.3.0-dev.1")][InlineData("v2026.12.10.65535")]
    public void RejectsInvalidTag(string tag) => Assert.Null(ReleaseOffer.Number(tag));

    [Fact]
    public void OnlyDebugHasDeveloperIdentity()
    {
        var current = ReleaseIdentity.Current;
        using var stream = typeof(ReleaseIdentity).Assembly.GetManifestResourceStream("Release:Notes");
#if DEBUG
        Assert.Equal("开发版", current.Tag);
        Assert.Null(stream);
#else
        Assert.NotNull(stream);
        var embedded = ReleaseIdentity.ReadMetadata(stream);
        Assert.Equal(current.Tag, embedded.Tag);
        Assert.Equal(current.Notes, embedded.Notes);
        Assert.Equal(typeof(ReleaseIdentity).Assembly.GetName().Version, ReleaseOffer.Number(current.Tag));
#endif
        // 单元测试引用普通 build 的 DLL，不可直接移动 apphost 替换安装目录。
        Assert.False(current.CanUpdate);
    }

    [Theory]
    [InlineData("")] [InlineData("v2026.12.14.1\n \t\n")]
    [InlineData("v2026.02.29.0\n修正版本检查。")] [InlineData("正式版\n没有日期。")]
    public void MissingOrInvalidNotesAreNotARelease(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        Assert.Throws<InvalidDataException>(() => ReleaseIdentity.ReadMetadata(stream));
    }

    [Fact]
    public void PortableMetadataEnablesUpdatesAndKeepsTheCompleteBody()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"{Tag}\r\n第一条。\r\n\r\n第二条。\r\n"));
        var release = ReleaseIdentity.ReadMetadata(stream);
        Assert.Equal(Tag, release.Tag);
        Assert.Equal("第一条。\n\n第二条。\n", release.Notes);
        Assert.True(release.CanUpdate);
        using var oversized = new MemoryStream(Encoding.UTF8.GetBytes(Tag + "\n" + new string('文', 24001)));
        Assert.Throws<InvalidDataException>(() => ReleaseIdentity.ReadMetadata(oversized));
    }

    [Fact]
    public async Task ChecksNumericVersionsAndRejectsIncompleteMetadata()
    {
        string valid = Feed(new string('0',64),9);
        using var http = Client(r =>
        {
            Assert.Equal("https://api.github.com/repos/TanssiTx/MidwayOverlay/releases/latest", r.RequestUri!.AbsoluteUri);
            Assert.Null(r.Headers.Authorization);
            return Json(valid);
        });
        var source = new GithubUpdates(http);
        Assert.Equal(Tag,(await source.CheckAsync(Old,default)).Offer!.Tag);
        Assert.Null((await source.CheckAsync(Tag,default)).Offer);
        Assert.Null((await source.CheckAsync("v2026.12.11.0",default)).Offer);
        valid = valid.Replace("\"prerelease\":false","\"prerelease\":true");
        Assert.Null((await source.CheckAsync(Old,default)).Offer);
        valid = Feed("bad",1);
        await Assert.ThrowsAsync<InvalidDataException>(() => source.CheckAsync(Old,default));
    }
    [Theory]
    [InlineData(404,"暂未")][InlineData(429,"限制")]
    public async Task UnavailableIsNotUpToDate(int code,string message)
    {
        using var http = Client(_ => new((HttpStatusCode)code));
        Assert.Contains(message,(await new GithubUpdates(http).CheckAsync(Old,default)).Status);
    }

    [Theory]
    [InlineData(false,false,false)][InlineData(true,false,false)][InlineData(false,true,false)][InlineData(false,false,true)]
    public async Task OnlyCompleteVerifiedPackageTouchesInstall(bool corrupt,bool unexpected,bool rollback)
    {
        string root = Directory.CreateTempSubdirectory("midway-portable-").FullName;
        try
        {
            var zip = Package(unexpected);
            using var http = Client(r =>
            {
                if (r.RequestUri!.Host == "api.github.com")
                    return Json(Feed(corrupt ? new string('0',64) : Convert.ToHexString(SHA256.HashData(zip)),zip.Length));
                Assert.Equal($"https://github.com/TanssiTx/MidwayOverlay/releases/download/{Tag}/MidwayOverlay-{Tag}-win-x64.zip",
                    r.RequestUri.AbsoluteUri);
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(zip)};
            });
            var service = new GithubUpdates(http);
            var offer = (await service.CheckAsync(Old,default)).Offer!;
            var stage = PortableUpdate.NewStage(root);
            foreach (string n in new[]{ReleaseOffer.Exe, ReleaseOffer.Notices,"user_prefs.json"}) File.WriteAllText(Path.Combine(root,n),"old");
            if (corrupt || unexpected)
                await Assert.ThrowsAsync<InvalidDataException>(()=>service.DownloadAsync(offer,stage,default));
            else
            {
                await service.DownloadAsync(offer,stage,default);
                if (rollback) Assert.Throws<IOException>(()=>PortableUpdate.Install(stage,root,_=>throw new IOException("启动失败")));
                else PortableUpdate.Install(stage,root,exe=>Assert.Equal("new",File.ReadAllText(exe)));
            }
            foreach (string n in new[]{ReleaseOffer.Exe, ReleaseOffer.Notices})
                Assert.Equal(corrupt || unexpected || rollback ? "old" : "new",File.ReadAllText(Path.Combine(root,n)));
            Assert.Equal("old",File.ReadAllText(Path.Combine(root,"user_prefs.json")));
            PortableUpdate.Clean(stage);
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void LockedExecutableRestoresAlreadyReplacedNotices()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dir = Directory.CreateTempSubdirectory("midway-locked-");
        try
        {
            string stage = PortableUpdate.NewStage(dir.FullName);
            foreach (string n in new[]{ ReleaseOffer.Exe,ReleaseOffer.Notices })
            { File.WriteAllText(Path.Combine(dir.FullName,n),"old"); File.WriteAllText(Path.Combine(stage,n),"new"); }
            using var locked = File.OpenRead(Path.Combine(dir.FullName,ReleaseOffer.Exe));
            Assert.ThrowsAny<IOException>(()=>PortableUpdate.Install(stage,dir.FullName,_=>Assert.Fail("不应启动新版")));
            Assert.Equal("old",File.ReadAllText(Path.Combine(dir.FullName,ReleaseOffer.Notices)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task RedirectOutsideAssetHostCannotInstall()
    {
        int calls = 0;
        using var http = Client(_ => { calls++; var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new("https://example.org/file"); return response; });
        var dir = Directory.CreateTempSubdirectory("midway-redirect-");
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(()=>new GithubUpdates(http).DownloadAsync(new(Tag,"文本",new string('0',64),3),dir.FullName,default));
            Assert.Equal(1,calls); Assert.Empty(dir.GetFiles());
        }
        finally { dir.Delete(); }
    }

    [AvaloniaTheory]
    [InlineData(false)][InlineData(true)]
    public async Task DrawerShowsFirstRunOfflineNotesAndReviewedUpdate(bool wide)
    {
        var folder = Directory.CreateTempSubdirectory("midway-notes-");
        using var http = Client(_ => Json(Feed(new string('0',64),42)));
        var service = new GithubUpdates(http);
        var data = new EmbeddedFullPackDataProvider();
        using var windows = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(data,new SkiaIconCatalog(data.LoadPack().WebpAssets),windows,new NoOpGsiStateFeed(),new InMemoryPreferencesStore());
        var drawer = new OverlayDrawerWindow(vm,windows) {Width = wide ? 1100 : 376,Height=680};
        var updates = vm.Options.Updates;
        void Click(string content)
        {
            Dispatcher.UIThread.RunJobs(); drawer.UpdateLayout();
            var b = drawer.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,content) && b.IsEffectivelyVisible && b.IsEffectivelyEnabled);
            var pt = b.TranslatePoint(new Point(b.Bounds.Width/2,b.Bounds.Height/2), drawer)!.Value;
            drawer.MouseDown(pt, MouseButton.Left); drawer.MouseUp(pt, MouseButton.Left); Dispatcher.UIThread.RunJobs();
        }
        void Render(string file)
        {
            Dispatcher.UIThread.RunJobs(); drawer.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            using var bmp = drawer.CaptureRenderedFrame(); Assert.NotNull(bmp);
            var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../artifacts/closed-release-v2-review"));
            Directory.CreateDirectory(dir); bmp.Save(Path.Combine(dir,file));
        }
        try
        {
            var installed = new ReleaseIdentity(Old,"打开选项即可检查更新。\n\n下载前可以先查看本版变化，原有设置和战报会保留。");
            updates.Connect(service,folder.FullName,()=>throw new Exception("unexpected shutdown"),installed);
            if (wide) vm.ToggleWideMode();
            drawer.Show(); await updates.OnFirstOpenAsync();
            Assert.True(updates.DialogOpen); Assert.False(updates.ShowingOffer);
            Assert.Equal(installed.Notes,updates.Notes); Assert.True(updates.HasUpdate);
            Click("知道了");
            vm.SwitchSectionCommand.Execute("Options"); Click("更新");
            if (!wide) Render("settings-compact.png");
            Click("检查更新");
            if (updates.CheckCommand.ExecutionTask is { } checking) await checking;
            Assert.True(updates.DialogOpen && updates.ShowingOffer);
            Assert.Contains(drawer.GetVisualDescendants().OfType<Button>(),b=>Equals(b.Content,"下载并重启") && b.IsEffectivelyVisible && b.IsEffectivelyEnabled);
            Render(wide ? "notes-wide.png" : "notes-compact.png");
            Click("稍后"); updates.ToggleAutoCommand.Execute(null);
            using var again = new UpdatesViewModel();
            again.Connect(service,folder.FullName,()=>{},installed);
            await again.OnFirstOpenAsync();
            Assert.False(again.AutoCheck || again.DialogOpen || again.HasUpdate);
            again.ShowCurrentCommand.Execute(null); Assert.Equal(installed.Notes,again.Notes);
        }
        finally { drawer.Close(); folder.Delete(true); }
    }
}
