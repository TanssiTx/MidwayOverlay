using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class ReportsLayoutTests
{
    private static readonly string Screens = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "screenshots"));

    private static SkiaIconCatalog CreateIcons(OverlayDataPack pack) => pack.WebpAssets.Count > 0
        ? new(pack.WebpAssets, pack.SvgAssets)
        : new(new Dictionary<string, string>(), (pack.AssetManifest ?? new Dictionary<string, AssetSourceEntry>())
            .Keys.ToDictionary(k => k, _ => "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M12 2L22 12L12 22L2 12Z\"/></svg>", StringComparer.Ordinal));

    private static async Task<MatchReport> LoadSanitizedSampleAsync()
    {
        var asm = typeof(ReportsLayoutTests).Assembly;
        using var input = asm.GetManifestResourceStream(
            asm.GetManifestResourceNames().Single(n => n.EndsWith("9124305336.json.gz", StringComparison.Ordinal)))!;
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var http = new HttpClient();
        return await new MatchSettlementSource(http).ImportAsync(gzip, "sample.json", default);
    }

    private sealed class MultiRunJournal : IMatchJournal
    {
        private readonly List<MatchRun> _runs = [];
        public IReadOnlyList<MatchRun> Runs => _runs;
        public event Action? Changed;

        public MatchRun Add(MatchReport report, DateTimeOffset updatedAt, RunPhase phase = RunPhase.Reference)
        {
            var run = new MatchRun
            {
                Id = Guid.NewGuid(),
                MatchId = report.MatchId,
                Report = report,
                Phase = phase,
                StartedAt = updatedAt,
                UpdatedAt = updatedAt,
            };
            _runs.Add(run);
            Changed?.Invoke();
            return run;
        }

        public Task<MatchRun> RefreshAsync(ulong matchId, CancellationToken ct) =>
            Task.FromResult(_runs.First(r => r.MatchId == matchId));

        public Task<MatchRun> ImportAsync(Stream s, string n, CancellationToken ct) =>
            Task.FromResult(_runs[0]);

        public Task<MatchRun> ImportForMatchAsync(ulong expectedId, Stream s, string n, CancellationToken ct) =>
            Task.FromResult(_runs.First(r => r.MatchId == expectedId));
    }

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
        var pos = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(pos, MouseButton.Left);
        window.MouseUp(pos, MouseButton.Left);
        Layout(window);
    }

    private static void Capture(Window window, string fileName)
    {
        Layout(window);
        Directory.CreateDirectory(Screens);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Screens, fileName));
    }

    private static void AssertNaturalPortraits(Visual root, int expectedCount)
    {
        var portraits = root.GetVisualDescendants().OfType<Image>()
            .Where(i => i.Classes.Contains("roster-portrait") && i.IsEffectivelyVisible)
            .ToArray();
        Assert.Equal(expectedCount, portraits.Length);
        foreach (var image in portraits)
        {
            Assert.Equal(Stretch.Uniform, image.Stretch);
            Assert.Equal(36, image.Bounds.Height, 1);
            var src = image.Source!.Size;
            Assert.Equal(src.Width / src.Height, image.Bounds.Width / image.Bounds.Height, 3);
        }
    }

    [AvaloniaFact]
    public async Task CaptureToggleWideSideBySideCarrierJumpAndScrollResetWork()
    {
        var sample = await LoadSanitizedSampleAsync();
        var second = sample with { MatchId = 9124305999, Won = false, DurationSeconds = 1145 };
        var journal = new MultiRunJournal();
        journal.Add(second, DateTimeOffset.UnixEpoch.AddHours(1));
        journal.Add(sample, DateTimeOffset.UnixEpoch.AddHours(2));

        var pack = new EmbeddedFullPackDataProvider().LoadPack();
        using var icons = CreateIcons(pack);
        using var vm = new ReportsViewModel(journal, new ActivityCatalog(pack), icons, (_, _) => { }, TimeSpan.Zero);
        vm.IsWideLayout = true;

        var view = new ReportsView { DataContext = vm };
        var window = new Window { Width = 1100, Height = 800, Background = Brush.Parse("#080e18"), Content = view };
        try
        {
            window.Show();
            Layout(window);

            // 1. 采集按钮接口契约：默认收起，点击切换。
            Assert.False(vm.IsCaptureExpanded);
            var captureBtn = view.FindControl<Button>("ReportCaptureButton");
            Assert.NotNull(captureBtn);
            Assert.True(captureBtn!.IsEffectivelyVisible);
            Click(window, captureBtn);
            Assert.True(vm.IsCaptureExpanded);
            Click(window, captureBtn);
            Assert.False(vm.IsCaptureExpanded);

            // 2. 宽窗装备载体与强化总览左右并排，不再有分组二选一按钮。
            Assert.True(vm.UseSideBySideLoadout);
            Assert.True(vm.ShowCarrierPane);
            Assert.True(vm.ShowOverviewPane);
            Assert.False(vm.ShowGroupingToggle);
            Assert.Equal(4, vm.RosterColumns);
            Assert.Equal(6, vm.KpiColumns);

            var carrierPane = view.FindControl<StackPanel>("CarrierPane")!;
            var overviewPane = view.FindControl<StackPanel>("OverviewPane")!;
            Assert.True(carrierPane.IsEffectivelyVisible);
            Assert.True(overviewPane.IsEffectivelyVisible);
            var carrierOrigin = carrierPane.TranslatePoint(default, window)!.Value;
            var overviewOrigin = overviewPane.TranslatePoint(default, window)!.Value;
            Assert.True(carrierOrigin.X + carrierPane.Bounds.Width < overviewOrigin.X + 1,
                $"宽窗载体栏与总览栏应左右并排：leftRight={carrierOrigin.X + carrierPane.Bounds.Width}, rightLeft={overviewOrigin.X}");
            AssertNaturalPortraits(view, 4);

            // 3. 切到剧毒术士并从右栏载体芯片跳转到左栏装备：同时保持两栏可见并高亮左栏展开卡。
            var venom = vm.Current!.Players.Single(p => p.Player.HeroId == 40);
            vm.PickPlayerCommand.Execute(venom);
            Layout(window);
            var locket = venom.SouvenirOverview.Single(g => g.Name == "毒蛇挂坠");
            vm.JumpToCarrierCommand.Execute(locket.CarrierLinks.First().ItemRecordIndex);
            Layout(window);
            Assert.True(carrierPane.IsEffectivelyVisible && overviewPane.IsEffectivelyVisible);
            Assert.Contains(venom.MainItems, i => i.Expanded && i.Highlighted);
            var highlightedCard = view.FindControl<ItemsControl>("CarrierItemsList")!
                .GetVisualDescendants().OfType<Border>()
                .Single(b => b.IsEffectivelyVisible && b.Classes.Contains("highlighted"));
            Assert.NotNull(highlightedCard);
            Capture(window, "reports-v1-wide-1100x800.png");

            // 4. 滚动到底部后切换队员与切换比赛，均从顶部开始。
            var scroll = view.FindControl<ScrollViewer>("DetailScroll")!;
            scroll.Offset = new Vector(0, 260);
            Layout(window);
            Assert.True(scroll.Offset.Y > 0);

            var otherPlayer = vm.Current.Players.First(p => !ReferenceEquals(p, venom));
            vm.PickPlayerCommand.Execute(otherPlayer);
            Layout(window);
            Assert.Equal(0, scroll.Offset.Y, 1);

            scroll.Offset = new Vector(0, 240);
            Layout(window);
            Assert.True(scroll.Offset.Y > 0);
            vm.OpenHistoryCommand.Execute(null);
            Layout(window);
            Assert.True(vm.ShowHistory);
            var secondRow = vm.History.Single(h => h.Meta.Contains("9124305999"));
            vm.SelectHistoryCommand.Execute(secondRow);
            Layout(window);
            Assert.True(vm.ShowDetail);
            Assert.True(vm.Current.IsLost);
            Assert.Equal("未通关", vm.Current.Title);
            Assert.Equal(0, scroll.Offset.Y, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task NarrowShortHighScaleAndEdgeRostersAvoidClipping()
    {
        var sample = await LoadSanitizedSampleAsync();
        var journal = new MultiRunJournal();
        journal.Add(sample, DateTimeOffset.UnixEpoch.AddHours(2));

        var pack = new EmbeddedFullPackDataProvider().LoadPack();
        using var icons = CreateIcons(pack);
        using var vm = new ReportsViewModel(journal, new ActivityCatalog(pack), icons, (_, _) => { }, TimeSpan.Zero);

        var view = new ReportsView { DataContext = vm };
        var window = new Window { Width = 376, Height = 520, Background = Brush.Parse("#080e18"), Content = view };
        try
        {
            window.Show();
            Layout(window);
            var venom = vm.Current!.Players.Single(p => p.Player.HeroId == 40);
            vm.PickPlayerCommand.Execute(venom);
            Layout(window);

            // 1. 376×520 短窗：2×2 四人卡，胜负、时长、全部 4 队员在首屏内无溢出，荣誉标签拆成可换行胶囊不裁切。
            Assert.False(vm.UseSideBySideLoadout);
            Assert.True(vm.ShowGroupingToggle);
            Assert.Equal(2, vm.RosterColumns);
            Assert.Equal(3, vm.KpiColumns);
            AssertNaturalPortraits(view, 4);

            var roster = view.FindControl<ItemsControl>("RosterItemsControl")!;
            var rosterBottom = roster.TranslatePoint(new Point(0, roster.Bounds.Height), window)!.Value.Y;
            Assert.True(rosterBottom <= window.Bounds.Height,
                $"376×520 首屏应完整展示胜负与 2×2 四人卡：rosterBottom={rosterBottom}, winHeight={window.Bounds.Height}");
            foreach (var btn in new[] { "HistoryButton", "ImportButton", "ReportCaptureButton", "ShareButton" })
            {
                var ctrl = view.FindControl<Button>(btn)!;
                Assert.True(ctrl.IsEffectivelyVisible);
                var right = ctrl.TranslatePoint(new Point(ctrl.Bounds.Width, 0), window)!.Value.X;
                Assert.True(right <= window.Bounds.Width + 0.5, $"顶栏按钮 {btn} 右边缘溢出：{right} > {window.Bounds.Width}");
            }
            Assert.True(venom.AccoladeList.Length >= 4);
            Capture(window, "reports-v1-narrow-376x520.png");

            // 输出与治疗分段使用自适应进度条，窄窗不溢出。
            vm.PickSectionCommand.Execute("Stats");
            Layout(window);
            var statsScroll = view.FindControl<ScrollViewer>("DetailScroll")!;
            statsScroll.Offset = new Vector(0, 420);
            Layout(window);
            Capture(window, "reports-v1-narrow-stats-376x520.png");
            vm.PickSectionCommand.Execute("Items");
            statsScroll.Offset = Vector.Zero;
            Layout(window);

            // 2. 424×740 标准窄窗。
            window.Width = 424;
            window.Height = 740;
            Layout(window);
            Assert.Equal(2, vm.RosterColumns);
            AssertNaturalPortraits(view, 4);
            Capture(window, "reports-v1-narrow-424x740.png");

            // 3. 376×520 @ 135% 高缩放（与主抽屉 LayoutTransformControl 等效）。
            window.Content = null;
            var scaledHost = new LayoutTransformControl
            {
                LayoutTransform = new ScaleTransform(1.35, 1.35),
                Child = view,
            };
            window.Width = 376;
            window.Height = 520;
            window.Content = scaledHost;
            Layout(window);
            Assert.True(vm.IsCompactNarrow);
            Assert.Equal(2, vm.KpiColumns);
            Assert.Equal(2, vm.EquipmentColumns);
            Assert.Equal(2, vm.RosterColumns);
            foreach (var btn in new[] { "HistoryButton", "ImportButton", "ReportCaptureButton", "ShareButton" })
            {
                var ctrl = view.FindControl<Button>(btn)!;
                var right = ctrl.TranslatePoint(new Point(ctrl.Bounds.Width, 0), window)!.Value.X;
                Assert.True(right <= window.Bounds.Width + 1, $"135% 缩放下顶栏按钮 {btn} 溢出：{right} > {window.Bounds.Width}");
            }
            Capture(window, "reports-v1-narrow-376x520-scale135.png");
        }
        finally { window.Close(); }

        // 4. 非满员（1 人、3 人）与空队员/错误态边界校验。
        var onePlayer = sample with { MatchId = 9124305001, Players = sample.Players[..1] };
        var threePlayers = sample with { MatchId = 9124305003, Players = sample.Players[..3] };
        var zeroPlayers = sample with { MatchId = 9124305000, Players = [], Won = null };
        var edgeJournal = new MultiRunJournal();
        edgeJournal.Add(onePlayer, DateTimeOffset.UnixEpoch.AddMinutes(1));
        using var edgeVm = new ReportsViewModel(edgeJournal, new ActivityCatalog(pack), icons, (_, _) => { }, TimeSpan.Zero);
        Assert.Equal(1, edgeVm.RosterColumns);

        edgeJournal.Add(threePlayers, DateTimeOffset.UnixEpoch.AddMinutes(2));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, edgeVm.RosterColumns);
        edgeVm.IsWideLayout = true;
        Assert.Equal(3, edgeVm.RosterColumns);

        edgeJournal.Add(zeroPlayers, DateTimeOffset.UnixEpoch.AddMinutes(3));
        Dispatcher.UIThread.RunJobs();
        Assert.False(edgeVm.HasPlayer);
        Assert.True(edgeVm.ShowTimeline);
        edgeVm.SetFeedback("模拟错误提示", error: true);
        Assert.True(edgeVm.HasFeedback && edgeVm.FeedbackIsError);
    }
}
