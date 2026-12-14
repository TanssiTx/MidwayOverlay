using System.Net;
using Avalonia.Headless.XUnit;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using Xunit;

namespace MidwayOverlay.UI.Tests;

public sealed class ServiceEndpointsTests
{
    [Fact(Timeout = 60000)]
    public async Task RuntimeAddressesAreUsedForLinksAndPublicationRequests()
    {
        var guide = new Uri(Environment.GetEnvironmentVariable("MWMR_GUIDE_URL") ?? "https://dota2.tydesc.com/");
        var site = new Uri(Environment.GetEnvironmentVariable("MWMR_PUBLIC_URL") ?? "https://mwmr.tydesc.com/");
        var pack = EmbeddedFullPackDataProvider.ReadEmbedded();
        var link = BuildShareCodec.PackBuildLink(pack, pack.Heroes[0], new BuildLoadout(1, []));
        Assert.StartsWith(guide.AbsoluteUri + "#view=builder&b=",link);
        var summary = PortableSettlementCodec.PackSummaryLink(new MatchReport { Players=[new MatchPlayer { Slot=0, HeroId=40 }] },0);
        Assert.StartsWith(guide.AbsoluteUri + "#view=report&r=",summary);
        var requests = new RecordingHandler();
        using var http = new HttpClient(requests);
        var service = new WebsitePublicationService(null, http:http);
        var receipt = new PublicationReceipt("key","title","fp","link","a1B2c3D4e5F6g7H8i9J0kL","",DateTimeOffset.Now);
        Assert.Equal(new Uri(site,"s/" + receipt.Id),service.Link(receipt));
        var sync = new GuideDataSyncService(http,new GuideDataStore(Path.GetTempPath()));
        await sync.CheckAndStageAsync(pack,default);
        Assert.Equal(new Uri(guide,"data/latest.json"),Assert.Single(requests.Urls));
    }

    [Theory(Timeout = 60000)]
    [InlineData("")]
    [InlineData("http://guide.example.org/")]
    [InlineData("https://user@site.example.org/")]
    [InlineData("https://site.example.org/path")]
    [InlineData("https://site.example.org/path/..")]
    [InlineData("https://site.example.org:0/")]
    [InlineData("https://site.example.org/?private")]
    [InlineData("https://site.example.org/#secret")]
    public Task InvalidSettingsNeverUseDefaultSites(string raw)
    {
        Assert.Contains("MWMR_GUIDE_URL", Assert.Throws<InvalidDataException>(() => ServiceEndpoints.Parse(raw,null)).Message);
        Assert.Contains("MWMR_PUBLIC_URL", Assert.Throws<InvalidDataException>(() => ServiceEndpoints.Parse(null,raw)).Message);
        return Task.CompletedTask;
    }

    [AvaloniaFact(Timeout = 60000)]
    public async Task GuideToggleStopsRemoteArtAndSyncButAllowsManualChecksAndRestart()
    {
        var dir = Directory.CreateTempSubdirectory("midway-network-");
        try
        {
            var defaults = ServiceEndpoints.Parse(null,null);
            Assert.Equal(dir.FullName, defaults.GuideWorkspace(dir.FullName));
            var sites = ServiceEndpoints.Parse("https://guide.example.org:8443", "http://127.0.0.1:18732");
            var root = sites.GuideWorkspace(dir.FullName);
            Assert.NotEqual(dir.FullName, root);
            var prefs = new InMemoryPreferencesStore();
            var data = new EmbeddedFullPackDataProvider();
            var pack = data.LoadPack();
            using var windows = new NoOpWindowOverlayService();
            MainOverlayViewModel Open() => new(data, new SkiaIconCatalog(pack.WebpAssets), windows, new NoOpGsiStateFeed(), prefs);
            using var vm = Open();
            var transport = new RecordingHandler();
            using var http = new HttpClient(transport);
            var sync = new GuideDataSyncService(http,new GuideDataStore(root),sites.Guide);
            const string hash = "0123456789abcdef01234567";
            var art = new LocalGameArt(Path.Combine(root,"GameArt"),pack.SourceBuildId,
                new Dictionary<string,AssetSourceEntry> { ["hero:test"] = new("panorama/images/test_png.vtex_c",16,16,"webp",hash) });
            var initial = vm.AutomaticGuideToken;
            var pending = art.DownloadMissingFromWebAsync(http, sites.Guide, _ => {}, initial);
            await transport.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            vm.ToggleGuideAutoSync();
            Assert.True(initial.IsCancellationRequested);
            Assert.False(prefs.Load().GuideAutoSync);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            Assert.Empty(Directory.GetDirectories(Path.Combine(root,"GameArt")));
            using var reopened = Open();
            Assert.False(reopened.Options.GuideAutoSync);
            var disabled = reopened.AutomaticGuideToken;
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sync.CheckAndStageAsync(pack,disabled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => art.DownloadMissingFromWebAsync(http,sites.Guide,_ => {},disabled));
            Assert.Equal(new Uri(sites.Guide,"assets/" + hash + ".webp"), Assert.Single(transport.Urls));
            var manual = await sync.CheckAndStageAsync(pack, CancellationToken.None);
            Assert.False(manual.HasPendingRestart);
            Assert.Equal(new Uri(sites.Guide,"data/latest.json"),transport.Urls[1]);
            reopened.ToggleGuideAutoSync();
            Assert.False(reopened.AutomaticGuideToken.IsCancellationRequested);
            Assert.True(initial.IsCancellationRequested);
            await sync.CheckAndStageAsync(pack,reopened.AutomaticGuideToken);
            Assert.Equal(3,transport.Urls.Count);
        }
        finally { dir.Delete(true); }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        internal readonly List<Uri> Urls = [];
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!);
            if (request.RequestUri!.AbsolutePath.StartsWith("/assets/",StringComparison.Ordinal))
            {
                Started.TrySetResult();
                await Task.Delay(Timeout.Infinite,ct);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
