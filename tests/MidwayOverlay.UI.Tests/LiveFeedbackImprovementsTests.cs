using System.IO.Compression;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class LiveFeedbackImprovementsTests
{
    private static readonly string Screens = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "screenshots"));

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window window, Control control)
    {
        control.BringIntoView();
        Layout(window);
        var p = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(p, MouseButton.Left);
        window.MouseUp(p, MouseButton.Left);
        Layout(window);
    }

    private static void Capture(Window window, string fileName)
    {
        Directory.CreateDirectory(Screens);
        Layout(window);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Screens, fileName));
    }

    [AvaloniaFact]
    public async Task CustomScale50To250AndCopyableGsiLaunchFlagWorkInOptionsAndFooter()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
        using var windows = new NoOpWindowOverlayService();
        var prefs = new InMemoryPreferencesStore();
        using var vm = new MainOverlayViewModel(data, icons, windows, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm, windows);
        var drawer = session.Drawer;
        drawer.Show();
        try
        {
            Assert.Equal(50, (OverlayStyleSettings.Default with { ScalePercent = 10 }).Normalize().ScalePercent);
            Assert.Equal(250, (OverlayStyleSettings.Default with { ScalePercent = 300 }).Normalize().ScalePercent);
            Assert.Equal(135, (OverlayStyleSettings.Default with { ScalePercent = 135 }).Normalize().ScalePercent);

            vm.SwitchSectionCommand.Execute("Options");
            var options = vm.Options;
            var page = drawer.FindControl<OverlayOptionsView>("OptionsPane")!;

            // 1. 窗口选项卡中的 -gamestateintegration 按钮点击即可复制到剪贴板。
            options.SelectSectionCommand.Execute("Windows");
            Layout(drawer);
            var copyOptionBtn = page.FindControl<Button>("OptionsCopyGsiArgButton")!;
            Assert.True(copyOptionBtn.IsEffectivelyVisible);
            Capture(drawer, "24-options-gsi-copy.png");
            Click(drawer, copyOptionBtn);
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(GsiConfigInstaller.LaunchOption, await drawer.Clipboard!.TryGetTextAsync());
            Assert.Contains(GsiConfigInstaller.LaunchOption, vm.OperationNotice);
            Assert.True(vm.ShowCopyGsiArgButton);

            // 底部提示条中出现一键复制按钮同样可用。
            var footerCopyBtn = drawer.FindControl<Button>("CopyGsiArgFooterButton")!;
            Assert.True(footerCopyBtn.IsEffectivelyVisible);
            await drawer.Clipboard!.SetTextAsync("cleared");
            Click(drawer, footerCopyBtn);
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(GsiConfigInstaller.LaunchOption, await drawer.Clipboard!.TryGetTextAsync());

            // 2. 外观选项卡中的 50%-250% 自由整数缩放校验与持久化。
            options.SelectSectionCommand.Execute("Appearance");
            Layout(drawer);

            options.ScalePercentText = "49";
            Assert.False(options.CanSave);
            Assert.True(options.IsError);
            Assert.Contains("50–250", options.Feedback);

            options.ScalePercentText = "251";
            Assert.False(options.CanSave);

            options.ScalePercentText = "abc";
            Assert.False(options.CanSave);

            options.SetScalePresetCommand.Execute("125");
            Assert.Equal(125, options.ScalePercent);
            Assert.Equal("125", options.ScalePercentText);
            Assert.True(options.CanSave);

            options.ScalePercentText = "135";
            Assert.Equal(135, options.ScalePercent);
            Assert.True(options.CanSave);
            options.SaveCommand.Execute(null);
            Assert.False(options.IsError);
            Assert.Equal(135, vm.Appearance.ScalePercent);
            Assert.Equal(135, prefs.Load().Style?.ScalePercent);
            page.FindControl<TextBox>("ScaleBox")!.BringIntoView();
            Layout(drawer);
            Capture(drawer, "25-options-custom-scale-135.png");

            options.ScalePercentText = "50";
            options.SaveCommand.Execute(null);
            Assert.Equal(50, vm.Appearance.ScalePercent);

            options.ScalePercentText = "250";
            options.SaveCommand.Execute(null);
            Assert.Equal(250, vm.Appearance.ScalePercent);
        }
        finally
        {
            session.Hud.Close();
            drawer.Close();
        }
    }

    [AvaloniaFact]
    public async Task GsiInstallerUpgradesOwnConfigAndFeedReports403AndSplitGold()
    {
        string tempDir = Directory.CreateTempSubdirectory("midway-gsi-upgrade-").FullName;
        try
        {
            var dota = Path.Combine(tempDir, "game", "dota");
            Directory.CreateDirectory(dota);
            File.WriteAllText(Path.Combine(dota, "gameinfo.gi"), "fixture");
            string token = GsiConfigInstaller.GetOrCreateToken(tempDir);
            string cfgDir = Path.Combine(dota, "cfg", "gamestate_integration");
            Directory.CreateDirectory(cfgDir);
            string cfgPath = Path.Combine(cfgDir, "gamestate_integration_midway.cfg");

            // 模拟旧版 MidwayOverlay 配置（缺少 provider 字段）可被一键无损升级。
            File.WriteAllText(cfgPath, """
                "MidwayOverlay"
                {
                    "uri" "http://127.0.0.1:41955/"
                    "auth" { "token" "0000000000000000000000000000000000000000000000000000000000000000" }
                }
                """);
            GsiConfigInstaller.Install(dota, token);
            string upgraded = File.ReadAllText(cfgPath);
            Assert.Contains("\"provider\" \"1\"", upgraded);
            Assert.Contains($"\"token\" \"{token}\"", upgraded);

            // 本地 GSI 接收器对 403 令牌不匹配触发诊断，收到有效推送后清除，并支持可靠/不可靠金币求和回退。
            await using var feed = new LocalHttpGsiStateFeed(token, 0);
            using var windows = new NoOpWindowOverlayService();
            var data = new EmbeddedFullPackDataProvider();
            using var icons = new SkiaIconCatalog(data.LoadPack().WebpAssets);
            using var vm = new MainOverlayViewModel(data, icons, windows, feed, new InMemoryPreferencesStore());
            feed.DiagnosticNotice += (_, msg) => vm.UpdateGsiDiagnostic(msg);
            await feed.StartAsync();

            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{feed.Port}/") };
            using (var bad = await http.PostAsync("/", new StringContent("""{"auth":{"token":"wrong"}}""", Encoding.UTF8, "application/json")))
                Assert.Equal(HttpStatusCode.Forbidden, bad.StatusCode);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("403", vm.OperationNotice);
            Assert.Contains("403", vm.GsiStatusHint);

            string splitGoldPayload =
                "{\"auth\":{\"token\":\"" + token + "\"}," +
                "\"hero\":{\"name\":\"npc_dota_hero_invoker\"}," +
                "\"player\":{\"gold_reliable\":700,\"gold_unreliable\":550}," +
                "\"items\":{\"slot0\":{\"name\":\"item_boots\"}}}";
            using (var good = await http.PostAsync("/", new StringContent(splitGoldPayload, Encoding.UTF8, "application/json")))
                Assert.Equal(HttpStatusCode.OK, good.StatusCode);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.IsGsiConnected);
            Assert.True(vm.IsGsiSynchronized);
            Assert.Equal("数据已同步", vm.GsiStatusText);
            Assert.Equal("祈求者", vm.SelectedHero?.Name);
            Assert.Equal(1250, vm.CurrentGold);
            Assert.Equal("", vm.OperationNotice);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [AvaloniaFact]
    public void FullScreenHotkeyIsIndependentOfMaximizeAndRespectsRecordingState()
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
            // 紧凑模式不占用全屏键。
            Assert.False(vm.IsWideMode);
            windows.RaiseToggleFullScreenForTest();
            Assert.False(vm.IsFullScreen);

            // 普通宽屏窗口按全屏键，不会同时设置最大化。
            vm.ToggleWideMode();
            Assert.True(vm.IsWideMode);
            windows.RaiseToggleFullScreenForTest();
            Assert.True(vm.IsFullScreen);
            Assert.False(vm.IsWideMaximized);
            Assert.False(drawer.CanResize);

            // 录制快捷键期间 F11 不应干扰窗口状态。
            vm.SwitchSectionCommand.Execute("Options");
            vm.Options.RecordCommand.Execute("Drawer");
            Assert.True(vm.Options.IsRecording);
            windows.RaiseToggleFullScreenForTest();
            Assert.True(vm.IsFullScreen);
            vm.Options.CancelRecording();

            // 再次 F11 还原窗口。
            windows.RaiseToggleFullScreenForTest();
            Assert.False(vm.IsFullScreen);
            Assert.False(vm.IsWideMaximized);
            Assert.True(drawer.CanResize);
        }
        finally
        {
            session.Hud.Close();
            drawer.Close();
        }
    }

    [AvaloniaFact]
    public async Task ReportsAutoPollsOnlyConfirmedValidMidwayMatchesAndShowsBrowsableHistory()
    {
        var asm = typeof(LiveFeedbackImprovementsTests).Assembly;
        string detailedJson;
        using (var gz = new GZipStream(
            asm.GetManifestResourceStream(asm.GetManifestResourceNames().Single(n => n.EndsWith("9124305336.json.gz", StringComparison.Ordinal)))!,
            CompressionMode.Decompress))
        using (var reader = new StreamReader(gz, Encoding.UTF8))
            detailedJson = await reader.ReadToEndAsync();

        var handler = new SwitchingOpenDotaHandler(detailedJson);
        using var http = new HttpClient(handler);
        var data = new EmbeddedFullPackDataProvider();
        var pack = data.LoadPack();
        var catalog = new ActivityCatalog(pack);
        using var icons = new SkiaIconCatalog(pack.WebpAssets);
        var journal = new MatchJournal(new MatchSettlementSource(http), null, catalog.Build);
        using var vm = new ReportsViewModel(journal, catalog, icons, (_, _) => { }, TimeSpan.FromMilliseconds(120));

        // 1. 先查询一场“未确认活动身份”的基础对局（无 item_neutral=12422，无 Won）：绝不自动轮询。
        vm.MatchNumber = "9124305399";
        await vm.QueryCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, handler.Count(9124305399));
        Assert.True(vm.NeedsDetail);
        Assert.False(ReportsViewModel.IsEligibleForAutoPoll(vm.Current!.Run));
        Assert.Contains("不启用自动刷新", vm.AutoPollStatusText);

        await Task.Delay(380);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, handler.Count(9124305399));

        // 2. 再查询一场已确认有效迷乱奇境对局（初次返回 Basic 等待更新，第二次返回 Detailed）：自动轮询并在取得详情后停止。
        vm.MatchNumber = "9124305336";
        await vm.QueryCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, handler.Count(9124305336));
        Assert.True(vm.NeedsDetail);
        Assert.True(ReportsViewModel.IsEligibleForAutoPoll(vm.Current!.Run));
        Assert.Contains("等待 OpenDota", vm.PendingStatusTitle);
        Assert.Contains("自动刷新", vm.AutoPollStatusText);
        Assert.Equal("历史 2", vm.HistoryButton);
        Assert.Equal(2, vm.History.Length);

        // 渲染并截图：展示等待数据更新状态卡 + 刷新/历史/采集按钮（历史整合进历史面板，不再固定占用首屏）。
        var view = new ReportsView { DataContext = vm };
        var window = new Window { Width = 980, Height = 680, Background = Avalonia.Media.Brush.Parse("#080e18"), Content = view };
        vm.IsWideLayout = true;
        try
        {
            window.Show();
            // 等到真实轮询请求已发出，再检查等待状态。窗口渲染速度不应决定详情何时返回。
            await handler.DetailRequested.WaitAsync(TimeSpan.FromSeconds(5));
            Layout(window);
            Assert.True(view.FindControl<Button>("HistoryButton")!.IsEffectivelyVisible);
            Assert.Null(view.FindControl<Control>("RecentHistoryBar"));
            Assert.True(view.FindControl<Button>("ReportCaptureButton")!.IsEffectivelyVisible);
            Assert.False(vm.IsCaptureExpanded);
            Assert.True(view.FindControl<Border>("PendingStatusCard")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<Button>("TopRefreshButton")!.IsEffectivelyVisible);
            Capture(window, "26-reports-pending-and-history.png");

            // 等待自动轮询拉取到 Detailed 完整详情。
            handler.ReturnDetail();
            var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(4);
            while (vm.NeedsDetail && DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(50);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.False(vm.NeedsDetail);
            Assert.True(vm.Current!.Detailed);
            int pollsAtCompletion = handler.Count(9124305336);
            Assert.True(pollsAtCompletion >= 2);

            // 取得完整详情后停止轮询，且无效对局全程保持 1 次。
            await Task.Delay(360);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(pollsAtCompletion, handler.Count(9124305336));
            Assert.Equal(1, handler.Count(9124305399));

            // 3. 通过历史面板在两场已保存对局间重复切换浏览。
            vm.OpenHistoryCommand.Execute(null);
            Layout(window);
            Assert.True(vm.ShowHistory);
            var otherRow = vm.History.Single(h => h.Meta.Contains("9124305399"));
            vm.SelectHistoryCommand.Execute(otherRow);
            Layout(window);
            Assert.True(vm.ShowDetail);
            Assert.Equal(9124305399UL, vm.Current!.Run.MatchId);
            Assert.True(vm.History.Single(h => h.Id == otherRow.Id).IsSelected);

            vm.OpenHistoryCommand.Execute(null);
            Layout(window);
            var detailedRow = vm.History.Single(h => h.Meta.Contains("9124305336"));
            vm.SelectHistoryCommand.Execute(detailedRow);
            Layout(window);
            Assert.True(vm.ShowDetail);
            Assert.Equal(9124305336UL, vm.Current!.Run.MatchId);
            Assert.True(vm.Current.Detailed);
            Assert.True(vm.History.Single(h => h.Id == detailedRow.Id).IsSelected);
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class SwitchingOpenDotaHandler(string detailedJson) : HttpMessageHandler
    {
        private readonly Dictionary<ulong, int> _counts = [];
        private readonly object _gate = new();
        private readonly TaskCompletionSource _requested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _respond = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task DetailRequested => _requested.Task;
        public void ReturnDetail() => _respond.TrySetResult();

        public int Count(ulong matchId)
        {
            lock (_gate) return _counts.GetValueOrDefault(matchId);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string segment = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
            ulong matchId = ulong.Parse(segment);
            int call;
            lock (_gate)
            {
                call = _counts.GetValueOrDefault(matchId) + 1;
                _counts[matchId] = call;
            }

            if (matchId == 9124305399UL)
            {
                // 无 item_neutral=12422，未确认迷乱奇境活动身份的基础战绩。
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"match_id":9124305399,"game_mode":19,"lobby_type":12,"duration":980,
                         "players":[{"player_slot":0,"hero_id":2,"item_0":1}],
                         "metadata":{"data":null,"error":"no gcdata"}}
                        """, Encoding.UTF8, "application/json"),
                });
            }

            if (matchId == 9124305336UL && call == 1)
            {
                // 初次查询：已确认迷乱奇境（含 item_neutral=12422），但 OpenDota 尚无活动详细表。
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"match_id":9124305336,"game_mode":19,"lobby_type":12,"duration":2244,
                         "players":[{"player_slot":1,"hero_id":40,"item_neutral":12422,"item_0":1955,
                             "custom_game":{"team":2,"winner":true}}],
                         "metadata":{"data":null,"error":"no gcdata"}}
                        """, Encoding.UTF8, "application/json"),
                });
            }

            return WaitForDetailAsync(ct);
        }

        private async Task<HttpResponseMessage> WaitForDetailAsync(CancellationToken ct)
        {
            _requested.TrySetResult();
            await _respond.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(detailedJson, Encoding.UTF8, "application/json"),
            };
        }
    }
}
