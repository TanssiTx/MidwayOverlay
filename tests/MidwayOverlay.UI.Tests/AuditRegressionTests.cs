using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class AuditRegressionTests
{
    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class ConflictWindowService : IWindowOverlayService
    {
        public bool IsSupported => false;
        public int TrySetCalls;
        public event EventHandler? ToggleDrawerRequested { add { } remove { } }
        public event EventHandler? TogglePassThroughRequested { add { } remove { } }
        public event EventHandler? ToggleWideModeRequested { add { } remove { } }
        public event EventHandler? ToggleFullScreenRequested { add { } remove { } }
        public event EventHandler? ToggleTopmostRequested { add { } remove { } }
        public event EventHandler? ToggleHudVisibilityRequested { add { } remove { } }
        public event EventHandler? ScanShopShelfRequested { add { } remove { } }
        public event EventHandler<GameWindowBoundsEventArgs>? GameWindowStateChanged { add { } remove { } }
        public void AttachDrawer(nint hwnd) { }
        public void ConnectHud(Window window, Action<PixelPoint> moved) { }
        public void DisconnectHud(Window window) { }
        public bool IsMovingHud(nint hwnd) => false;
        public bool BeginHudDrag(nint hwnd) => true;
        public void EndHudDrag(nint hwnd) { }
        public void SetClickThrough(nint hwnd, bool enabled) { }
        public void SetNoActivate(nint hwnd, bool enabled) { }
        public void SetAnchorSide(OverlayAnchorSide side) { }
        public void SetWideMode(bool enabled) { }
        public void SetNativeBounds(nint hwnd, PixelRect bounds) { }
        public bool TryDockDrawer(OverlayAnchorSide side) => false;
        public string? TrySetShortcuts(OverlayShortcuts shortcuts, Action? save = null)
        {
            TrySetCalls++;
            return "F11 已被占用。 原设置未更改。";
        }
        public void SetSlashSearchEnabled(bool enabled) { }
        public void Dispose() { }
    }

    [AvaloniaFact]
    public void PinnedHudExternalCloseCancelsAndNeverCrashesSubsequentShow()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(data, icons, windows, new NoOpGsiStateFeed(), new InMemoryPreferencesStore());
        var session = new OverlayWindowSession(vm, windows);
        session.Drawer.Show();
        try
        {
            vm.SelectHero("祈求者");
            var bkb = vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar");
            vm.TogglePinEquipment(bkb);
            Layout(session.Drawer);
            Assert.True(session.Hud.IsVisible);

            // 解锁后模拟 Alt+F4 外部关闭挂件窗口：应取消关闭并清理分组，而不是留下已销毁窗口导致后续 Show 崩溃。
            vm.TogglePassThrough();
            var hud = session.Hud;
            hud.Close();
            Layout(session.Drawer);
            Assert.False(vm.HasPinnedContent);
            Assert.False(hud.IsVisible);

            // 再次钉住装备应正常弹出挂件且无异常。
            vm.TogglePinEquipment(bkb);
            Layout(session.Drawer);
            Assert.True(vm.HasPinnedContent);
            Assert.True(session.Hud.IsVisible);
        }
        finally
        {
            session.Drawer.Close();
        }
    }

    [AvaloniaFact]
    public void MaximizedTitleBarSingleClickStaysMaximizedAndDoubleClickRestores()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(data, icons, windows, new NoOpGsiStateFeed(), new InMemoryPreferencesStore());
        var session = new OverlayWindowSession(vm, windows);
        var drawer = session.Drawer;
        drawer.Show();
        try
        {
            vm.ToggleWideMode();
            vm.ToggleWideMaximize();
            Layout(drawer);
            Assert.True(vm.IsWideMaximized);

            var titleBar = drawer.FindControl<Border>("TitleBarDragArea")!;
            var pt = titleBar.TranslatePoint(new Point(titleBar.Bounds.Width / 2, titleBar.Bounds.Height / 2), drawer)!.Value;
            drawer.MouseDown(pt, MouseButton.Left);
            drawer.MouseUp(pt, MouseButton.Left);
            Layout(drawer);
            Assert.True(vm.IsWideMaximized);

            vm.ToggleWideMaximizeCommand.Execute(null);
            Layout(drawer);
            Assert.False(vm.IsWideMaximized);
        }
        finally
        {
            drawer.Close();
        }
    }

    [AvaloniaFact]
    public void UnchangedShortcutsAllowSavingOtherOptionsDespitePreExistingHotkeyConflict()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
        using var windows = new ConflictWindowService();
        var prefs = new InMemoryPreferencesStore();
        using var vm = new MainOverlayViewModel(data, icons, windows, new NoOpGsiStateFeed(), prefs);

        Assert.Equal(1, windows.TrySetCalls);
        vm.SwitchSectionCommand.Execute("Options");
        vm.Options.ThemeName = "石板蓝";
        vm.Options.ScalePercentText = "120";
        vm.Options.SaveCommand.Execute(null);

        Assert.False(vm.Options.IsError);
        Assert.Equal(1, windows.TrySetCalls);
        Assert.Equal(OverlayThemePreset.DotaSlate, prefs.Load().Style?.Theme);
        Assert.Equal(120, prefs.Load().Style?.ScalePercent);

        // 修改快捷键时仍必须走 TrySetShortcuts 并拦截冲突。
        vm.Options.DrawerKey = "F8";
        vm.Options.SaveCommand.Execute(null);
        Assert.True(vm.Options.IsError);
        Assert.Equal(2, windows.TrySetCalls);
    }

    [Fact]
    public void LegacyShortcutsMigrateWideModeWhenDrawerUsedAltBackslash()
    {
        var legacy = new OverlayShortcuts(new("Alt", "\\"), new("Alt", "]"));
        var migrated = legacy.CompleteLegacyBindings();
        Assert.Null(migrated.ValidationError);
        Assert.Equal(new OverlayHotkey("Alt", "\\"), migrated.Drawer);
        Assert.NotEqual(migrated.Drawer, migrated.EffectiveWideMode);
    }

    [AvaloniaFact]
    public void SyncPinnedHudUpdatesGoldInPlaceWithoutRecreatingEntries()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        var feed = new NoOpGsiStateFeed();
        using var vm = new MainOverlayViewModel(data, icons, windows, feed, new InMemoryPreferencesStore());

        vm.SelectHero("祈求者");
        var bkb = vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar");
        vm.TogglePinEquipment(bkb);
        vm.TogglePinBonusRound(vm.BonusRounds[0]);
        var recipeBefore = Assert.Single(vm.PinnedHud.PinnedRecipes);
        var bonusBefore = vm.PinnedHud.PinnedBonus;
        Assert.NotNull(bonusBefore);

        feed.PushSnapshot(new(true, "npc_dota_hero_invoker", null, 5000, ["item_ogre_axe"], 10)
        {
            HasInventoryData = true,
            InventorySlots = [new("slot0", "item_ogre_axe")],
        });
        Dispatcher.UIThread.RunJobs();

        var recipeAfter = Assert.Single(vm.PinnedHud.PinnedRecipes);
        Assert.Same(recipeBefore, recipeAfter);
        Assert.Same(bonusBefore, vm.PinnedHud.PinnedBonus);
        Assert.True(recipeAfter.CanAffordNow);
    }

    [AvaloniaFact]
    public void OptionsScalePresetRecoversInvalidTextAndExplicitDefaultHotkeysNotDirty()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        var prefs = new InMemoryPreferencesStore();
        prefs.Save(UserOverlayPrefs.Default with
        {
            Shortcuts = OverlayShortcuts.Default with { WideMode = OverlayShortcuts.DefaultWideMode },
        });
        using var vm = new MainOverlayViewModel(data, icons, windows, new NoOpGsiStateFeed(), prefs);

        vm.SwitchSectionCommand.Execute("Options");
        Assert.Equal("", vm.Options.Feedback);

        vm.Options.ScalePercentText = "999";
        Assert.False(vm.Options.CanSave);
        vm.Options.SetScalePresetCommand.Execute("100");
        Assert.Equal("100", vm.Options.ScalePercentText);
        Assert.True(vm.Options.CanSave);
    }

    [AvaloniaTheory(Timeout = 60000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReportsAutoPollRespectsOptOutAndManualRefresh(bool imported)
    {
        int calls = 0;
        var journal = new RecordingJournal(() => Interlocked.Increment(ref calls));
        var localRun = new MatchRun
        {
            MatchId = 9124305336,
            Phase = imported ? RunPhase.Reference : RunPhase.Ended,
            Report = imported ? new MatchReport
            {
                MatchId = 9124305336, IsConfirmedMidway = true, Source = ReportSource.SavedJson,
                Coverage = ReportCoverage.Basic, Players = [new MatchPlayer { Slot=0, HeroId=40 }]
            } : null,
            Timeline = [new(DateTimeOffset.UtcNow, 100, "end")],
        };
        journal.Seed(localRun);
        var pack = new EmbeddedFullPackDataProvider().LoadPack();
        using var icons = new SkiaIconCatalog(pack.WebpAssets);
        bool autoLookup = false;
        using var vm = new ReportsViewModel(journal, new ActivityCatalog(pack), icons, (_, _) => { }, TimeSpan.FromMilliseconds(80))
        {
            AutoLookupEnabled = () => autoLookup,
        };
        vm.CaptureChanged();

        Assert.Contains("未开启自动查询", vm.AutoPollStatusText);
        await Task.Delay(260);
        Assert.Equal(0, Volatile.Read(ref calls));
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, Volatile.Read(ref calls));
        await Task.Delay(220);
        Assert.Equal(1, Volatile.Read(ref calls));

        autoLookup = true;
        vm.CaptureChanged();
        var enabledToken = vm.AutoLookupToken;
        Assert.False(enabledToken.IsCancellationRequested);
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(3);
        while (Volatile.Read(ref calls) == 1 && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(30);
        Assert.True(Volatile.Read(ref calls) >= 2);
        autoLookup = false;
        vm.CaptureChanged();
        Assert.True(enabledToken.IsCancellationRequested);
        int stopped = Volatile.Read(ref calls);
        await Task.Delay(200);
        Assert.Equal(stopped, Volatile.Read(ref calls));
        Assert.Contains("未开启自动查询",vm.AutoPollStatusText);
    }

    [Fact(Timeout = 60000)]
    public async Task LiveCaptureRedactsPlayerNameClearsLastMatchReleasesLockOnErrorAndRetriesCleanly()
    {
        string temp = Directory.CreateTempSubdirectory("midway-audit-capture-").FullName;
        try
        {
            // 1. CaptureFiles.Frame 必须脱敏 player.name 与 previously.player.name，同时保留 hero.name 与 items.slot0.name。
            using (var doc = JsonDocument.Parse("""
                {"auth":{"token":"secret"},"player":{"name":"SecretNick","steamid":"76561198000000001","activity":"playing"},
                 "previously":{"player":{"name":"OldSecretNick"}},"hero":{"name":"npc_dota_hero_invoker"},
                 "items":{"slot0":{"name":"item_boots"}}}
                """))
            {
                string sanitized = Encoding.UTF8.GetString(CaptureFiles.Frame(doc.RootElement, DateTimeOffset.UtcNow));
                Assert.DoesNotContain("SecretNick", sanitized);
                Assert.DoesNotContain("OldSecretNick", sanitized);
                Assert.DoesNotContain("secret", sanitized);
                Assert.Contains("npc_dota_hero_invoker", sanitized);
                Assert.Contains("item_boots", sanitized);
            }

            // 2. 启动配置无效时必须立即释放 writer.lock，不得泄露独占锁。
            string badApp = Directory.CreateDirectory(Path.Combine(temp, "bad-cfg")).FullName;
            File.WriteAllText(Path.Combine(badApp, "live-capture.json"), """{"maxAttempts":9999}""");
            var catalog = new ActivityCatalog(new EmbeddedFullPackDataProvider().LoadPack());
            using (var httpBad = new HttpClient())
            await using (var journalBad = new MatchJournal(new MatchSettlementSource(httpBad), badApp, catalog.Build))
            using (var capBad = new LiveMatchCapture(badApp, journalBad, httpBad, catalog, new StubLocator(null), () => null, "fixture"))
            {
                capBad.Enable(true);
                Assert.Contains("采集未启动", capBad.Status);
                // writer.lock 应可再次独占打开（说明没有泄露）。
                using var probeLock = new FileStream(Path.Combine(badApp, "captures", "writer.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }

            // 3. 赛后清空 _lastMatch：菜单无号心跳不再写入已结束对局，且直接以 POST_GAME 到达的下一局不会被丢弃；
            //    且关闭采集后 MatchStatus 必须返回 null，不再劫持战报页状态。
            string runApp = Directory.CreateDirectory(Path.Combine(temp, "run-flow")).FullName;
            string inbox = Directory.CreateDirectory(Path.Combine(temp, "inbox")).FullName;
            CaptureFiles.Write(Path.Combine(runApp, "live-capture.json"),
                new CaptureSettings { InputDirectory = inbox, RetrySeconds = 1, MaxAttempts = 5 },
                OverlayJsonContext.Default.CaptureSettings);
            int cdnCalls = 0;
            using var http = new HttpClient(new NonMidwayMetaHandler(() => Interlocked.Increment(ref cdnCalls)));
            await using var journal = new MatchJournal(new MatchSettlementSource(http), runApp, catalog.Build);
            var locator = new StubLocator(id => new ReplayLocation(id, 151, 7, []));
            using var capture = new LiveMatchCapture(runApp, journal, http, catalog, locator, () => null, "fixture");
            capture.Enable(true);

            using (var p1 = JsonDocument.Parse("""{"map":{"matchid":"1001","game_state":"DOTA_GAMERULES_STATE_POST_GAME"},"player":{"activity":"playing"}}"""))
                capture.Observe(new(true, "npc_dota_hero_invoker", null, 0, [], 100)
                { MatchId = 1001, IsLocalParticipant = true, GameState = "DOTA_GAMERULES_STATE_POST_GAME" }, p1.RootElement, DateTimeOffset.UtcNow);

            // 等待非迷乱奇境 CDN 元数据被一次性判定终止（不得重复下载多次）。
            var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(10);
            while (capture.Find(1001)?.Stage != CaptureStage.Expired && DateTimeOffset.UtcNow < deadline)
                await Task.Delay(30);
            Assert.Equal(CaptureStage.Expired, capture.Find(1001)?.Stage);
            Assert.Equal(1, Volatile.Read(ref cdnCalls));

            // 赛后返回菜单发送无 matchid 心跳：不应追加到 captures\1001\gsi.ndjson。
            string match1Log = Path.Combine(runApp, "captures", "1001", "gsi.ndjson");
            long lenBeforeMenu = new FileInfo(match1Log).Length;
            using (var menu = JsonDocument.Parse("""{"map":{"game_state":"DOTA_GAMERULES_STATE_INIT"},"player":{"activity":"menu"}}"""))
                capture.Observe(new(true, null, null, null, [], 0)
                { MatchId = null, IsLocalParticipant = false, GameState = "DOTA_GAMERULES_STATE_INIT" }, menu.RootElement, DateTimeOffset.UtcNow);
            Assert.Equal(lenBeforeMenu, new FileInfo(match1Log).Length);

            // 下一局 1002 直接以 POST_GAME 到达，应正常建档而非被旧 _lastMatch 过滤。
            using (var p2 = JsonDocument.Parse("""{"map":{"matchid":"1002","game_state":"DOTA_GAMERULES_STATE_POST_GAME"},"player":{"activity":"playing"}}"""))
                capture.Observe(new(true, "npc_dota_hero_invoker", null, 0, [], 200)
                { MatchId = 1002, IsLocalParticipant = true, GameState = "DOTA_GAMERULES_STATE_POST_GAME" }, p2.RootElement, DateTimeOffset.UtcNow);
            Assert.NotNull(capture.Find(1002));

            // 4. 损坏的 incoming.json 不得永久卡死 Retry()。
            string match1Dir = Path.Combine(runApp, "captures", "1001");
            File.WriteAllText(Path.Combine(match1Dir, "incoming.json"), """{"file":"bad.raw","sha256":"not-hex","bytes":10}""");
            capture.Retry();
            var retryDeadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(10);
            while (capture.Find(1001)?.Stage is not (CaptureStage.Expired or CaptureStage.Error) && DateTimeOffset.UtcNow < retryDeadline)
                await Task.Delay(30);
            Assert.False(File.Exists(Path.Combine(match1Dir, "incoming.json")));
            Assert.Equal(CaptureStage.Expired, capture.Find(1001)?.Stage);

            // 关闭采集后 MatchStatus 必须返回 null。
            capture.Enable(false);
            Assert.Null(capture.MatchStatus(1001));
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch { }
        }
    }

    [Fact]
    public void CompactDefaultDrawerHeightUsesThreeQuartersOfWorkingAreaAndMigratesLegacyPrefs()
    {
        // 1080p@100% (workArea=1040): 780 DIP
        Assert.Equal(780d, OverlayWindowSizes.ResolveDrawerHeight(0, 1040, 1.0));
        // 1080p@125% (workArea=1040, 832 DIP): 624 DIP
        Assert.Equal(624d, OverlayWindowSizes.ResolveDrawerHeight(0, 1040, 1.25));
        // 1440p@100% (workArea=1400): 1050 DIP
        Assert.Equal(1050d, OverlayWindowSizes.ResolveDrawerHeight(0, 1400, 1.0));
        // 4K@175% (workArea=2076, 1186.29 DIP): 890 DIP
        Assert.Equal(890d, OverlayWindowSizes.ResolveDrawerHeight(0, 2076, 1.75));
        // 极小屏幕不抛异常且夹紧在工作区高度内
        Assert.Equal(480d, OverlayWindowSizes.ResolveDrawerHeight(0, 600, 1.25));
        // 显式高度保留不变（受屏幕上限夹紧）
        Assert.Equal(650d, OverlayWindowSizes.ResolveDrawerHeight(650, 1400, 1.0));
        // 无屏幕信息回退 740
        Assert.Equal(740d, OverlayWindowSizes.ResolveDrawerHeight(0, 0, 1.0));

        string temp = Directory.CreateTempSubdirectory("midway-prefs-mig-").FullName;
        try
        {
            // 旧版本未主动修改的 740 高度自动升级为 0（屏幕工作区 3/4）
            string legacyPath = Path.Combine(temp, "legacy.json");
            File.WriteAllText(legacyPath, """
                {"selectedHeroName":null,"anchorSide":2,"isClickThroughLocked":true,
                 "craftedAntiqueKeys":[],"pinnedEquipmentKeys":[],
                 "windowSizes":{"drawerWidth":424,"drawerHeight":740,"hudWidth":292,"hudHeight":0}}
                """);
            var legacyLoaded = new FileUserPreferencesStore(legacyPath).Load();
            Assert.Equal(0, legacyLoaded.WindowSizes!.DrawerHeight);

            // 旧版本用户自定义的 640 高度保留
            string customLegacyPath = Path.Combine(temp, "custom-legacy.json");
            File.WriteAllText(customLegacyPath, """
                {"selectedHeroName":null,"anchorSide":2,"isClickThroughLocked":true,
                 "craftedAntiqueKeys":[],"pinnedEquipmentKeys":[],
                 "windowSizes":{"drawerWidth":424,"drawerHeight":640,"hudWidth":292,"hudHeight":0}}
                """);
            Assert.Equal(640, new FileUserPreferencesStore(customLegacyPath).Load().WindowSizes!.DrawerHeight);

            // 新版本（PrefsVersion=2）显式保存的 740 必须原样保留
            string explicitPath = Path.Combine(temp, "explicit-v2.json");
            var store = new FileUserPreferencesStore(explicitPath);
            store.Save(UserOverlayPrefs.Default with { WindowSizes = new(424, 740, 292, 0), PrefsVersion = UserOverlayPrefs.CurrentVersion });
            Assert.Equal(740, store.Load().WindowSizes!.DrawerHeight);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch { }
        }
    }

    private sealed class RecordingJournal(Action onRefresh) : IMatchJournal
    {
        public IReadOnlyList<MatchRun> Runs { get; private set; } = [];
        public event Action? Changed;
        public void Seed(MatchRun run) { Runs = [run]; Changed?.Invoke(); }
        public Task<MatchRun> RefreshAsync(ulong matchId, CancellationToken ct)
        {
            onRefresh();
            return Task.FromResult(Runs.Single(r => r.MatchId == matchId));
        }
        public Task<MatchRun> ImportAsync(Stream input, string fileName, CancellationToken ct) => throw new NotSupportedException();
        public Task<MatchRun> ImportForMatchAsync(ulong expectedMatchId, Stream input, string fileName, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StubLocator(Func<ulong, ReplayLocation>? factory) : IMatchLocator
    {
        public bool Configured => factory is not null;
        public string Source => "test-gc";
        public Task<ReplayLocation> LocateAsync(ulong matchId, ulong? playingAccount, CancellationToken ct) =>
            factory is not null ? Task.FromResult(factory(matchId)) : throw new CaptureConfigurationException("not configured");
    }

    private sealed class NonMidwayMetaHandler(Action onCall) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            onCall();
            // 最小合法 CDOTAMatchMetadataFile protobuf：version=3(08 03), match_id=varint, metadata={}（无活动结算表）
            ulong id = ulong.Parse(Path.GetFileName(request.RequestUri!.AbsolutePath).Split('_')[0]);
            using var ms = new MemoryStream();
            ms.WriteByte(0x08); ms.WriteByte(0x03); // version = 3
            ms.WriteByte(0x10); WriteVarint(ms, id); // match_id
            ms.WriteByte(0x1A); ms.WriteByte(0x00); // empty metadata
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(ms.ToArray()),
            });
        }

        private static void WriteVarint(Stream s, ulong v)
        {
            while (v >= 0x80) { s.WriteByte((byte)((v & 0x7F) | 0x80)); v >>= 7; }
            s.WriteByte((byte)v);
        }
    }
}
