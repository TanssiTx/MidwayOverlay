using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class WideDesktopAndOverviewTests
{
    private static readonly string ScreenshotDir = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "screenshots"));

    private static void RenderAndSave(Window window, string filename)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(count: 2);
        Dispatcher.UIThread.RunJobs();

        using WriteableBitmap? frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Directory.CreateDirectory(ScreenshotDir);
        frame!.Save(Path.Combine(ScreenshotDir, filename));
    }

    private static async Task<MatchReport> LoadSample9124305336()
    {
        var asm = typeof(WideDesktopAndOverviewTests).Assembly;
        using var input = asm.GetManifestResourceStream(
            asm.GetManifestResourceNames().Single(n => n.EndsWith("9124305336.json.gz", StringComparison.Ordinal)))!;
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var http = new HttpClient();
        return await new MatchSettlementSource(http).ImportAsync(gzip, "9124305336.json", default);
    }

    [AvaloniaFact]
    public void ShopFiltersAreBalancedWithoutLtoPageAndHeroCatalogDeduplicatesBootsOfBearing()
    {
        var data = new EmbeddedFullPackDataProvider();
        using var windows = new NoOpWindowOverlayService();
        var feed = new NoOpGsiStateFeed();
        var pack = data.LoadPack();
        using var vm = new MainOverlayViewModel(data, new SkiaIconCatalog(pack.WebpAssets, pack.SvgAssets), windows, feed, new InMemoryPreferencesStore());

        // 未选英雄时按「全部装备 / 普通装备 / 古董 / 合成配件」筛选，无异常「限时特惠」单独分栏
        Assert.Equal(209, vm.FilteredEquipment.Count);
        vm.SetPoolFilterCommand.Execute("ShopPool");
        Assert.All(vm.FilteredEquipment, e => Assert.Equal("shop", e.Entry.Kind));
        vm.SetPoolFilterCommand.Execute("DirectAntique");
        Assert.All(vm.FilteredEquipment, e => Assert.True(e.IsAntique));
        vm.SetPoolFilterCommand.Execute("ComponentsOnly");
        Assert.All(vm.FilteredEquipment, e => Assert.Equal("component", e.Entry.Kind));
        vm.SetPoolFilterCommand.Execute("AllCraftable");

        // 选中剧毒术士时，商店池与原版同名「宽容之靴」去重，只保留一张卡
        vm.SelectHero("剧毒术士");
        vm.EquipmentQuery = "宽容之靴";
        var boots = Assert.Single(vm.FilteredEquipment, e => e.Name == "宽容之靴");
        Assert.Equal("item_dc_boots_of_bearing", boots.Key);
    }

    [AvaloniaFact]
    public async Task WideDesktopModeSupportsCodexRichReportOverviewAndIconBuildLibrary()
    {
        string dir = Directory.CreateTempSubdirectory("midway-wide-").FullName;
        try
        {
            var data = new EmbeddedFullPackDataProvider();
            using var windows = new NoOpWindowOverlayService();
            var feed = new NoOpGsiStateFeed();
            var prefs = new FileUserPreferencesStore(Path.Combine(dir, "prefs.json"));
            using var http = new HttpClient();
            var journal = new MatchJournal(new MatchSettlementSource(http), dir);
            var pack = data.LoadPack();
            var icons = pack.WebpAssets.Count > 0
                ? new SkiaIconCatalog(pack.WebpAssets, pack.SvgAssets)
                : new SkiaIconCatalog(new Dictionary<string, string>(), (pack.AssetManifest ?? new Dictionary<string, AssetSourceEntry>())
                    .Keys.ToDictionary(k => k, _ => "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M12 2L22 12L12 22L2 12Z\"/></svg>", StringComparer.Ordinal));
            using var vm = new MainOverlayViewModel(data, icons, windows, feed, prefs, dir, journal);
            var session = new OverlayWindowSession(vm, windows);
            var drawer = session.Drawer;

            try
            {
                drawer.Show();
                Assert.False(vm.IsWideMode);
                Assert.Equal(424, drawer.Width);

                // 1. 切换宽版桌面模式并校验尺寸持久化与左轨渲染
                vm.ToggleWideModeCommand.Execute(null);
                Assert.True(vm.IsWideMode);
                Assert.True(vm.IsWideLayout);
                Assert.True(vm.Reports.IsWideLayout);
                Assert.True(drawer.Width >= 1000);
                Assert.True(prefs.Load().IsWideMode);

                vm.SelectHero("祈求者");
                vm.SelectEquipment(vm.FilteredEquipment.First(e => e.Key == "item_dc_trident"));
                RenderAndSave(drawer, "wide-01-shop-split.png");

                // 2. 宽版「纪念品」+「图鉴百科」（英雄总览/永久升级/成就/机制/更新，无强化分类）+「关卡与事件」
                vm.SwitchSectionCommand.Execute("Codex");
                Assert.True(vm.IsCodexTab);
                Assert.Equal(31, vm.Codex.FilteredHeroes.Count);
                Assert.Equal(184, vm.Souvenirs.TotalCount);
                Assert.Equal(64, vm.Codex.TotalBlessingCount);
                Assert.Equal(28, vm.Codex.TotalAchievementCount);
                Assert.Equal(20, vm.Codex.FilteredElites.Count);
                Assert.Contains(vm.Codex.UpdateEntries, u => u.Build == "27273056");
                var bex = vm.Codex.FilteredHeroes.Single(h => h.Name == "贝格至友");
                vm.Codex.SelectHeroCommand.Execute(bex);
                Assert.Equal(20, bex.SkillAugments.Length);
                Assert.Contains(bex.SkillAugments, a => a.TargetName.Contains("寰宇魔物"));
                Assert.Equal(17, vm.Codex.FilteredHeroes.Single(h => h.Name == "破晓辰星").SkillAugments.Length);
                RenderAndSave(drawer, "wide-02-codex-heroes.png");

                vm.SwitchSectionCommand.Execute("Souvenirs");
                Assert.True(vm.IsSouvenirsTab);
                RenderAndSave(drawer, "wide-03-codex-souvenirs.png");

                vm.Codex.JumpToEquipmentCommand.Execute("item_black_king_bar");
                Assert.True(vm.IsShopTab);
                Assert.Equal("item_black_king_bar", vm.SelectedEquipment?.Key);

                // 3. 宽屏战报：校验强化、载体跳转和分享入口。
                var sample = await LoadSample9124305336();
                var asm = typeof(WideDesktopAndOverviewTests).Assembly;
                await using (var raw = asm.GetManifestResourceStream(
                    asm.GetManifestResourceNames().Single(n => n.EndsWith("9124305336-sanitized.dem", StringComparison.Ordinal)))!)
                {
                    await vm.Reports.ImportFileAsync(raw, "9124305336.dem");
                }
                vm.SwitchSectionCommand.Execute("Reports");
                Dispatcher.UIThread.RunJobs();
                drawer.UpdateLayout();
                var venom = vm.Reports.Current!.Players.Single(p => p.Player.HeroId == 40);
                vm.Reports.PickPlayerCommand.Execute(venom);

                Assert.NotEmpty(venom.Souvenirs);
                Assert.NotEmpty(venom.SouvenirOverview);
                Assert.NotEmpty(venom.SkillOverview);
                Assert.NotEmpty(venom.EldritchItems);
                Assert.Contains("法术棱镜 20%", venom.EquipmentCdrSummary);
                var locket = venom.SouvenirOverview.Single(g => g.Name == "毒蛇挂坠");
                Assert.NotEmpty(locket.AggregatedTotals);
                Assert.NotEmpty(locket.CarrierLinks);

                var shareBtn = drawer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ShareButton");
                Assert.True(shareBtn.IsEffectivelyVisible && shareBtn.IsEffectivelyEnabled);

                // 切换队员后，六格装备不仅要占据布局空间，还必须能直接点击、展开。
                RenderAndSave(drawer, "wide-04-report-roster.png");
                var tiles = drawer.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("r-tile")).ToArray();
                Assert.Equal(6, tiles.Length);
                var second = Assert.IsType<ReportItemCard>(tiles[1].DataContext);
                bool expanded = second.Expanded;
                HudGroupsAndWindowControlsTests.Click(drawer, tiles[1]);
                Assert.All(tiles, t => Assert.True(t.Bounds.Width > 0 && t.Bounds.Height > 0));
                Assert.Equal(!expanded, second.Expanded);

                // 点击载体跳转芯片展开对应装备
                vm.Reports.JumpToCarrierCommand.Execute(locket.CarrierLinks.First().ItemRecordIndex);
                Assert.Contains(venom.MainItems, i => i.Expanded && i.Highlighted);
                RenderAndSave(drawer, "wide-04-report-overview.png");
                var portraits = drawer.GetVisualDescendants().OfType<Image>().Where(i => i.Classes.Contains("roster-portrait")).ToArray();
                Assert.Equal(4, portraits.Length);
                static void AssertNaturalPortrait(Image image)
                {
                    Assert.Equal(Avalonia.Media.Stretch.Uniform, image.Stretch);
                    Assert.Equal(36, image.Bounds.Height);
                    var source = image.Source!.Size;
                    Assert.Equal(source.Width / source.Height, image.Bounds.Width / image.Bounds.Height, 4);
                }
                Assert.All(portraits, AssertNaturalPortrait);

                // 4. 宽版「Build 方案」：从战报另存为 Build，检查带图标与 6 格预览条
                vm.Reports.SaveAsBuildCommand.Execute(null);
                vm.Builds.DraftName = "剧毒 · 毒蛇挂坠流";
                vm.Builds.SavePlanCommand.Execute(null);
                vm.Builds.UsePlanCommand.Execute(Assert.Single(vm.Builds.Plans));
                Assert.True(vm.Builds.VisiblePlans[0].HasPortrait);
                Assert.True(vm.Builds.VisiblePlans[0].HasPreviewIcons);
                RenderAndSave(drawer, "wide-05-builds-library.png");

                // 5. 宽版最大化与还原（并确认切回窄版自动重置）
                Assert.True(vm.ShowMaximizeButton);
                Assert.False(vm.IsWideMaximized);
                vm.ToggleWideMaximizeCommand.Execute(null);
                Assert.True(vm.IsWideMaximized);
                RenderAndSave(drawer, "wide-06-maximized.png");
                vm.ToggleWideMaximizeCommand.Execute(null);
                Assert.False(vm.IsWideMaximized);


                // 6. 通过全局快捷键事件切回窄版，确认窄版顶部直接显示「战报」主标签且可一键切换
                windows.RaiseToggleWideModeForTest();
                Dispatcher.UIThread.RunJobs();
                Assert.False(vm.IsWideMode);
                Assert.False(vm.IsWideMaximized);
                Assert.Equal(424, drawer.Width);
                vm.SwitchSectionCommand.Execute("Shop");
                var reportsTab = drawer.FindControl<Button>("OpenReportsButton")!;
                Assert.True(reportsTab.IsEffectivelyVisible);
                RenderAndSave(drawer, "narrow-01-titlebar-and-tabs.png");

                vm.SwitchSectionCommand.Execute("Reports");
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.IsReportsTab);
                Assert.True(reportsTab.IsEffectivelyVisible);
                RenderAndSave(drawer, "narrow-02-reports-tab.png");
                drawer.Width = 376; drawer.Height = 520;
                RenderAndSave(drawer, "report-short-376x520.png");
                Assert.All(portraits, AssertNaturalPortrait);

                // 7. 选项页配置宽版快捷键与冲突校验
                vm.SwitchSectionCommand.Execute("Options");
                Assert.Equal("Alt", vm.Options.WideModifier);
                Assert.Equal("\\", vm.Options.WideKey);
                vm.Options.WideModifier = "Ctrl";
                vm.Options.WideKey = "F9";
                vm.Options.SaveCommand.Execute(null);
                Assert.False(vm.Options.IsError);
                Assert.Equal("Ctrl+F9", vm.Shortcuts.EffectiveWideMode.ToString());
                Assert.Contains("Ctrl+F9", vm.WideModeTooltip);
                Assert.Contains("Ctrl+F9", vm.WideShortcutHint);
            }
            finally
            {
                session.Hud.Close();
                drawer.Close();
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
