using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.Views;
using MidwayOverlay.ViewModels;
using SkiaSharp;

namespace MidwayOverlay.UI.Tests;

public sealed class LocalGameArtTests
{
    private const string Source="panorama/images/test_png.vtex_c";
    private static byte[] Map(string key="hero:invoker")=>Encoding.UTF8.GetBytes($"27273056\n{key}\t{Source}\t2\t2\n");
    private static string Install(string root)
    {
        var dir=Path.Combine(root,"steamapps","common","dota 2 beta");
        var game=Path.Combine(dir,"game","dota");Directory.CreateDirectory(game);
        using(var f=new BinaryWriter(File.Create(Path.Combine(game,"pak01_dir.vpk"))))
        {f.Write(0x55aa1234u);f.Write(2);f.Write(1);f.Write(new byte[17]);}
        File.WriteAllText(Path.Combine(root,"steamapps","appmanifest_570.acf"),"\"buildid\" \"27273056\"");
        string file=Path.Combine(dir,"game","dota_addons","dark_carnival",Source);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var w=new BinaryWriter(File.Create(file));
        w.Write(0);w.Write(0);w.Write(8);w.Write(1);w.Write("DATA"u8);w.Write(8);w.Write(28);
        w.Write(new byte[20]);w.Write((ushort)2);w.Write((ushort)2);w.Write((ushort)1);w.Write((byte)4);w.Write((byte)1);
        for(int i=0;i<4;i++)w.Write(new byte[]{255,26,13,255});
        return dir;
    }

    [Fact]
    public void CacheSurvivesMissingInstallationInterruptedRebuildAndPartialGameUpdate()
    {
        var tmp=Directory.CreateTempSubdirectory("midway-art-");
        try
        {
            var service=new LocalGameArt(Path.Combine(tmp.FullName,"cache"),Map());
            Assert.Null(service.Prepare(null,false,_=>{},default).Snapshot);
            string install=Install(tmp.FullName);
            service.Remember(install);Assert.Equal(install,service.FindInstall());
            var ready=service.Prepare(install,false,_=>{},default).Snapshot!;
            Assert.Equal(1,ready.Available);
            Assert.Equal(ready,service.Prepare(null,false,_=>{},default).Snapshot);
            Assert.Equal(ready,service.Prepare(install,false,_=>{},default).Snapshot);
            Assert.Throws<OperationCanceledException>(()=>service.Prepare(install,true,_=>{},new(true)));
            Assert.Equal(ready,service.Restore());
            var newer=service.Prepare(install,true,_=>{},default).Snapshot!;
            ready=service.Prepare(install,true,_=>{},default).Snapshot!;
            Assert.Equal(2,Directory.GetDirectories(Path.Combine(tmp.FullName,"cache")).Length);
            Assert.True(Directory.Exists(newer.Directory));
            File.Delete(Path.Combine(install,"game","dota_addons","dark_carnival",Source));
            var missing=service.Prepare(install,true,_=>{},default);
            Assert.Equal(ready,missing.Snapshot);Assert.Contains("0/1",missing.Status);
            service.Activate(ready);
            Assert.NotNull(service.FileFor(service.Entries["hero:invoker"]));
            Assert.Throws<InvalidDataException>(()=>service.Remember(tmp.FullName));
        }
        finally{tmp.Delete(true);}
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void FindsArtThroughSteamLibraryAndManifestWithoutDeveloperPaths(bool secondary,bool legacy)
    {
        var tmp=Directory.CreateTempSubdirectory("midway-library-");
        try
        {
            string steam=Path.Combine(tmp.FullName,"Steam 主目录");
            string library=secondary?Path.Combine(tmp.FullName,"其他 游戏库"):steam;
            string standard=Install(library);
            string moved=Path.Combine(Path.GetDirectoryName(standard)!,"Dota 2 自定义目录");
            Directory.Move(standard,moved);
            File.WriteAllText(Path.Combine(library,"steamapps","appmanifest_570.acf"),
                "\"AppState\"\n{\n\"appid\" \"570\"\n\"installdir\" \"Dota 2 自定义目录\"\n\"buildid\" \"27273056\"\n}");
            Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
            if(secondary)
            {
                var stale=Path.Combine(steam,"steamapps","common","dota 2 beta","game","dota");
                Directory.CreateDirectory(stale);File.WriteAllText(Path.Combine(stale,"gameinfo.gi"),"");
                var path=library.Replace("\\","\\\\");
                var entry=legacy?$"\"1\" \"{path}\"":$"\"1\"\n{{\n\"path\" \"{path}\"\n}}";
                File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),"\"libraryfolders\"\n{\n"+entry+"\n}");
            }
            var art=new LocalGameArt(Path.Combine(tmp.FullName,"cache"),Map());
            Assert.Equal(moved,art.FindInstall(steam));
            Assert.Equal(1,art.Prepare(art.FindInstall(steam),false,_=>{},default).Snapshot?.Available);
        }
        finally{tmp.Delete(true);}
    }

    [AvaloniaFact]
    public void ExistingDrawerAndShareImagesReceiveArtWithoutResettingSelection()
    {
        var dir=Directory.CreateTempSubdirectory("midway-art-ui-");
        try
        {
            var repo=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../"));
            var realCache=Environment.GetEnvironmentVariable("MIDWAY_VERIFY_ART_CACHE");
            var pack = new EmbeddedFullPackDataProvider().LoadPack();
            var art=realCache is null ? new LocalGameArt(dir.FullName,Map()) :
                new LocalGameArt(realCache, pack.SourceBuildId, pack.AssetManifest!);
            var snapshot=realCache is null ? art.Prepare(Install(dir.FullName),false,_=>{},default).Snapshot : art.Restore();
            Assert.NotNull(snapshot);
            using var icons=new LocalIconCatalog(art);
            using var windows=new NoOpWindowOverlayService();
            using var vm=new MainOverlayViewModel(new EmbeddedFullPackDataProvider(),icons,windows,new NoOpGsiStateFeed(),new InMemoryPreferencesStore());
            vm.Options.GameArt=art;
            var drawer=new OverlayDrawerWindow(vm,windows){Width=424,Height=740};
            try
            {
                drawer.Show();vm.SelectHero("祈求者");
                var before=icons.GetIcon("hero:invoker");
                Assert.Null(LocalIconCatalog.BitmapOf(before));
                var bound=new Window{Width=128,Height=72,Content=new Image{Source=before}};
                bound.Show();
                byte[] Frame()
                {
                    Dispatcher.UIThread.RunJobs();bound.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                    using var frame=bound.CaptureRenderedFrame();Assert.NotNull(frame);
                    using var b=new MemoryStream();frame.Save(b);return b.ToArray();
                }
                try
                {
                    byte[] blank=Frame();
                    art.Activate(snapshot);icons.Refresh([bound,drawer]);
                    Assert.False(blank.SequenceEqual(Frame()),"已绑定的图片没有在载入后重绘。");
                }
                finally {bound.Close();}
                Assert.Same(before,icons.GetIcon("hero:invoker"));Assert.NotNull(LocalIconCatalog.BitmapOf(before));
                Assert.Equal("祈求者",vm.SelectedHero?.Name);
                if(realCache!=null)
                {
                    Assert.Equal(art.Entries.Count,snapshot.Available);
                    Assert.NotNull(LocalIconCatalog.BitmapOf(icons.GetIcon("skill:muerta_spectral_blast")));
                    vm.SwitchSectionCommand.Execute("Build");vm.Builds.OpenWorkshopCommand.Execute(null);
                    vm.Builds.Workshop.OpenShare();
                    File.WriteAllBytes(Path.Combine(repo,"artifacts/local-assets-review/share.png"),vm.Builds.Workshop.CurrentPreviewPng!);
                    vm.Builds.Workshop.CloseShare();vm.SwitchSectionCommand.Execute("Shop");vm.ToggleHeroPickerCommand.Execute(null);
                    Capture("heroes");vm.ToggleHeroPickerCommand.Execute(null);
                    vm.SwitchSectionCommand.Execute("Options");vm.Options.SelectSectionCommand.Execute("Updates");
                    vm.Options.ArtStatus=$"本机素材已就绪 · {snapshot.Available}/{art.Entries.Count} 项。";
                    Capture("local-art-options");
                }
                void Capture(string name)
                {
                    Dispatcher.UIThread.RunJobs();drawer.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                    using var frame=drawer.CaptureRenderedFrame();Assert.NotNull(frame);
                    frame.Save(Path.Combine(repo,"artifacts/local-assets-review/"+name+".png"));
                }
            }
            finally{drawer.Close();}
        }
        finally{dir.Delete(true);}
    }

    [Fact]
    public async Task WebFallbackDownloadsVerifiesHashesAndRasterizesSvgWithoutClipRectFill()
    {
        var tmp = Directory.CreateTempSubdirectory("midway-web-art-");
        try
        {
            byte[] webpBytes;
            using (var bmp = new SKBitmap(16, 16, SKColorType.Rgba8888, SKAlphaType.Premul))
            {
                bmp.Erase(new SKColor(40, 120, 220, 255));
                using var img = SKImage.FromBitmap(bmp);
                using var encoded = img.Encode(SKEncodedImageFormat.Webp, 90);
                webpBytes = encoded.ToArray();
            }

            // 模拟 Dota 2 .vsvg_c 结构：带 <defs><clipPath><rect/></clipPath></defs> 和居中菱形 <path>
            const string svgText = """
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24">
                  <defs><clipPath id="c0"><rect width="24" height="24" fill="white" transform="translate(0 0)"/></clipPath></defs>
                  <g clip-path="url(#c0)"><path d="M12 4 L20 12 L12 20 L4 12 Z" fill="currentColor"/></g>
                </svg>
                """;
            byte[] svgBytes = Encoding.UTF8.GetBytes(svgText);
            string webpHash = Convert.ToHexString(SHA256.HashData(webpBytes))[..24].ToLowerInvariant();
            string svgHash = Convert.ToHexString(SHA256.HashData(svgBytes))[..24].ToLowerInvariant();
            string badHash = "0123456789abcdef01234567";

            Dictionary<string, byte[]> routes = new(StringComparer.Ordinal)
            {
                [$"/assets/{webpHash}.webp"] = webpBytes,
                [$"/assets/{svgHash}.svg"] = svgBytes,
                [$"/assets/{badHash}.webp"] = Encoding.UTF8.GetBytes("tampered"),
            };

            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var cts = new CancellationTokenSource();
            Task server = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(cts.Token); }
                    catch (OperationCanceledException) { break; }
                    catch (ObjectDisposedException) { break; }
                    _ = Task.Run(async () =>
                    {
                        using (client)
                        {
                            using var stream = client.GetStream();
                            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                            string? line = await reader.ReadLineAsync();
                            while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                            string path = line?.Split(' ') is { Length: >= 2 } parts ? parts[1] : "/";
                            if (routes.TryGetValue(path, out byte[]? payload))
                            {
                                string head = $"HTTP/1.1 200 OK\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
                                await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
                                await stream.WriteAsync(payload);
                            }
                            else
                            {
                                await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                            }
                        }
                    });
                }
            });

            try
            {
                var manifest = new Dictionary<string, AssetSourceEntry>(StringComparer.Ordinal)
                {
                    ["hero:test"] = new("panorama/images/test_png.vtex_c", 16, 16, "webp", webpHash),
                    ["blessing:test"] = new("panorama/images/events/dark_carnival/test_svg.vsvg_c", 24, 24, "svg", svgHash),
                    ["hero:tampered"] = new("panorama/images/bad_png.vtex_c", 16, 16, "webp", badHash),
                };
                var art = new LocalGameArt(Path.Combine(tmp.FullName, "cache"), "27273056", manifest);
                using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
                var (snap, _, downloaded) = await art.DownloadMissingFromWebAsync(http, new Uri($"http://127.0.0.1:{port}/"), _ => { }, default);

                Assert.NotNull(snap);
                Assert.Equal(2, downloaded);
                Assert.Equal(2, snap!.Available);
                art.Activate(snap);
                Assert.True(File.Exists(art.FileFor(art.Entries["hero:test"])!));
                Assert.False(File.Exists(art.FileFor(art.Entries["hero:tampered"])!));

                // 确认光栅化后的 SVG 角落为透明（未被 <defs><clipPath><rect> 涂白），中心为非透明
                string svgCached = art.FileFor(art.Entries["blessing:test"])!;
                Assert.True(File.Exists(svgCached));
                using var decoded = SKBitmap.Decode(svgCached);
                Assert.NotNull(decoded);
                Assert.Equal(0, decoded!.GetPixel(0, 0).Alpha);
                Assert.True(decoded.GetPixel(decoded.Width / 2, decoded.Height / 2).Alpha > 200);
            }
            finally
            {
                cts.Cancel();
                listener.Stop();
                await server;
            }
        }
        finally { tmp.Delete(true); }
    }
}
