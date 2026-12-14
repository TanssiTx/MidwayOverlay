using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class PostGameCollectorTests
{
    private const ulong Id = 9124305336;
    private static byte[] Cache(ulong uriId = Id, string host = "replay413.dota2.com.cn", string compression = "zst", byte[]? body = null)
    {
        using Stream resource = body is null ? typeof(PostGameCollectorTests).Assembly.GetManifestResourceStream(
            $"MidwayOverlay.UI.Tests.Fixtures.Settlement.9124305336.meta.{compression}")! : new MemoryStream(body);
        using var memory = new MemoryStream();
        using var w = new BinaryWriter(memory, Encoding.ASCII, true);
        void CString(string value) => w.Write(Encoding.ASCII.GetBytes(value + "\0"));
        w.Write(2); w.Write(new byte[16]); CString(host); CString($"/570/{uriId}_123.meta.bz2");
        w.Write(1); CString("Host"); CString(host); w.Write(0); w.Write(200);
        w.Write(1); CString("Content-Length"); CString(resource.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        w.Write((int)resource.Length); resource.CopyTo(memory);
        return memory.ToArray();
    }

    [Theory(Timeout = 60000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BackfillOrLiveRenameCreatesOneReferenceAndReopensOffline(bool beforeStartup)
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var root = temp.CreateSubdirectory("httpcache");
            var bucket = root.CreateSubdirectory("be");
            string path = Path.Combine(bucket.FullName,"opaque");
            var bytes = Cache(compression: beforeStartup ? "bz2" : "zst");
            if (beforeStartup) File.WriteAllBytes(path, bytes);
            using var http = new HttpClient();
            var decoder = new MatchSettlementSource(http);
            await using (var journal = new MatchJournal(decoder, temp.FullName))
            {
                var collector = new PostGameCollector(journal, () => root.FullName);
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var imported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                journal.Changed += () => { if (journal.Runs.Any(r => r.MatchId == Id)) imported.TrySetResult(); };
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var worker = Task.Run(() => collector.RunAsync(_ => {}, stop.Token, () => ready.TrySetResult()));
                try
                {
                    await ready.Task.WaitAsync(stop.Token);
                    if (!beforeStartup)
                    {
                        Assert.Empty(journal.Runs);
                        var staged = Path.Combine(temp.FullName, "stage");
                        await File.WriteAllBytesAsync(staged, bytes, stop.Token);
                        File.Move(staged,path);
                    }
                    await imported.Task.WaitAsync(stop.Token);
                    var run = Assert.Single(journal.Runs);
                    Assert.Equal(RunPhase.Reference, run.Phase);
                    Assert.Equal(71, run.Report!.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
                    Assert.False(await journal.ImportPostGameCacheAsync(SteamPostGameCache.Read(path, default)!, default));
                    Assert.Same(run, Assert.Single(journal.Runs));
                }
                finally
                {
                    stop.Cancel();
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>worker);
                }
            }
            await using var offline = new MatchJournal(decoder, temp.FullName);
            await offline.Ready;
            Assert.Equal(ReportCoverage.Detailed, Assert.Single(offline.Runs).Report!.Coverage);
        }
        finally { temp.Delete(true); }
    }

    [Fact(Timeout = 60000)]
    public async Task IncompleteWriteCanFinishAndDisabledCollectorIgnoresNewFiles()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var root = temp.CreateSubdirectory("cache");
            var path = Path.Combine(root.CreateSubdirectory("be").FullName, "pending");
            var bytes = Cache();
            await File.WriteAllBytesAsync(path, bytes[..^30]);
            using var http = new HttpClient();
            await using var journal = new MatchJournal(new MatchSettlementSource(http), temp.FullName);
            var scanned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var imported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            journal.Changed += () => { if (journal.Runs.Count == 1) imported.TrySetResult(); };
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var collector = new PostGameCollector(journal, () => root.FullName);
            var worker = Task.Run(()=>collector.RunAsync(_=>{},stop.Token,()=>scanned.TrySetResult()));
            try
            {
                await scanned.Task.WaitAsync(stop.Token);
                Assert.Empty(journal.Runs);
                await File.WriteAllBytesAsync(path, bytes, stop.Token);
                await imported.Task.WaitAsync(stop.Token);
            }
            finally
            {
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>worker);
            }
            await journal.DeleteAsync(Assert.Single(journal.Runs).Id);
            await File.WriteAllBytesAsync(path,bytes);
            Assert.Empty(journal.Runs);
        }
        finally { temp.Delete(true); }
    }

    [Fact(Timeout = 60000)]
    public async Task RejectsWrongMatchAndPartialBodyAndIgnoresForeignHost()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(path, Cache(Id+1));
            Assert.Throws<InvalidDataException>(()=>SteamPostGameCache.Read(path, default));
            File.WriteAllBytes(path, Cache()[..^10]);
            Assert.Throws<InvalidDataException>(()=>SteamPostGameCache.Read(path, default));
            File.WriteAllBytes(path, Cache(host:"replay413.dota2.com.cn.invalid"));
            Assert.Null(SteamPostGameCache.Read(path, default));
            // BZip2 压缩的 protobuf 08 03 10 01 1A 02 30 01：比赛 1，活动 1，无迷乱奇境结算。
            File.WriteAllBytes(path, Cache(1, body:Convert.FromBase64String("QlpoOTFBWSZTWemk+O0AAAJoADhAQBBAACAAMQwBAH6o41TxdyRThQkOmk+O0A==")));
            Assert.Null(SteamPostGameCache.Read(path, default));
        }
        finally { File.Delete(path); }
    }

    [Theory(Timeout = 60000)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task BackfillCompletesLocalRunWithoutReplacingRecording(int gsiSlot)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path,Cache());
            using var http = new HttpClient();
            await using var journal = new MatchJournal(new MatchSettlementSource(http), null);
            var frame = new GameLiveSnapshot(true, "npc_dota_hero_venomancer",null,100,[],1)
                { MatchId = Id, PlayerSlot = gsiSlot, HeroId = 40, IsLocalParticipant = true, HasMidwayEvidence = true,
                  GameState = "DOTA_GAMERULES_STATE_POST_GAME" };
            await journal.ObserveAsync(frame,null,false);
            var draft = Assert.Single(journal.Runs);
            Assert.True(await journal.ImportPostGameCacheAsync(SteamPostGameCache.Read(path, default)!, default));
            var saved = Assert.Single(journal.Runs);
            Assert.Equal(new[] { (0,128), (1,40), (2,126), (3,25) },
                saved.Report!.Players.OrderBy(p => p.Slot).Select(p => (p.Slot, p.HeroId)));
            Assert.Equal((draft.Id, 1, RunPhase.Ended), (saved.Id,saved.LocalPlayerSlot,saved.Phase));
            Assert.Equal(draft.Timeline,saved.Timeline);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public void PostgameCheckboxPersistsIndependently()
    {
        var pack = new EmbeddedFullPackDataProvider();
        var prefs = new InMemoryPreferencesStore();
        using var windows = new NoOpWindowOverlayService();
        using var icons = new SkiaIconCatalog(pack.LoadPack().WebpAssets);
        using var vm = new MainOverlayViewModel(pack, icons, windows, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm,windows);
        var drawer = session.Drawer;
        try
        {
            drawer.Show(); vm.SwitchSectionCommand.Execute("Reports");
            drawer.UpdateLayout();
            var box = drawer.FindControl<CheckBox>("ReportsPostGameCapture")!;
            Assert.False(drawer.FindControl<ScrollViewer>("ReportCapturePanel")!.IsEffectivelyVisible);
            HudGroupsAndWindowControlsTests.Click(drawer, drawer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReportCaptureButton"));
            Assert.True(box.IsEffectivelyVisible && box.IsEnabled);
            HudGroupsAndWindowControlsTests.Click(drawer,box);
            Assert.True(box.IsChecked == true && prefs.Load().AutoCollectPostGame);
            Assert.True(vm.Reports.ShowCaptureIndicator);
            vm.PostGameStatus = "已检查已有缓存，本次导入 1 场。等待新的赛后详情。";
            OverlayUiVisualTests.RenderAndSave(drawer, Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
                "../../../../../artifacts/screenshots/postgame-collector.png")));
            Assert.False(prefs.Load().VerifyReplaySettlement || prefs.Load().AutoCaptureGameCache || prefs.Load().AutoLookupReports);
            HudGroupsAndWindowControlsTests.Click(drawer,box);
            Assert.False(prefs.Load().AutoCollectPostGame);
            Assert.False(vm.Reports.ShowCaptureIndicator);
        }
        finally { drawer.Close(); }
    }
}
