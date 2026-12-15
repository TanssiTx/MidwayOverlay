using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class OverlayLayoutAndLiveSyncTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly string ScreenshotDir = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "screenshots"));

    private static (MainOverlayViewModel Vm, NoOpWindowOverlayService WinSvc, NoOpGsiStateFeed Gsi, OverlayDataPack Pack) CreateSut()
    {
        EmbeddedFullPackDataProvider dataProvider = new();
        OverlayDataPack pack = dataProvider.LoadPack();
        SkiaIconCatalog icons = new(pack.WebpAssets, pack.SvgAssets);
        NoOpWindowOverlayService winSvc = new();
        NoOpGsiStateFeed gsi = new();
        InMemoryPreferencesStore prefs = new();
        MainOverlayViewModel vm = new(dataProvider, icons, winSvc, gsi, prefs);
        return (vm, winSvc, gsi, pack);
    }

    private static void RenderAndSave(Window window, string fileName)
    {
        Directory.CreateDirectory(ScreenshotDir);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(count: 2);
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(ScreenshotDir, fileName));
    }

    [AvaloniaFact]
    public void NavigationConsolidationAndCrossCategoryJumpWork()
    {
        var (vm, windows, _, pack) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 424, Height = 740 };
            try
            {
                drawer.Show();
                Dispatcher.UIThread.RunJobs();

                // 窄窗默认停留在「局内」大类，展示装备合成/纪念品/强化词条/本轮货架二级条
                Assert.True(vm.IsInGameGroup);
                Assert.True(vm.IsShopTab);
                Assert.False(vm.IsEncyclopediaGroup);

                // 切到强化词条与纪念品都留在「局内」大类下
                vm.SwitchSectionCommand.Execute("Augments");
                Assert.True(vm.IsAugmentsTab);
                Assert.True(vm.IsInGameGroup);

                vm.SwitchSectionCommand.Execute("Souvenirs");
                Assert.True(vm.IsSouvenirsTab);
                Assert.True(vm.IsInGameGroup);

                // 按 `/` 在纪念品与强化页原地聚焦各自搜索框，不跳回商店
                drawer.KeyPress(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
                drawer.KeyRelease(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.IsSouvenirsTab);

                vm.SwitchSectionCommand.Execute("Augments");
                drawer.KeyPress(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
                drawer.KeyRelease(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.IsAugmentsTab);

                // 百科与关卡合并在同一「百科」大类下
                vm.SwitchSectionCommand.Execute("Route");
                Assert.True(vm.IsRouteTab);
                Assert.True(vm.IsEncounterGroup);
                Assert.True(vm.IsEncyclopediaGroup);

                vm.SwitchSectionCommand.Execute("Codex");
                Assert.True(vm.IsCodexTab);
                Assert.True(vm.IsEncyclopediaGroup);

                // 跨类搜索直达：从商店搜纪念品名与奇遇强化名，可直接带词跳过去
                vm.SwitchSectionCommand.Execute("Shop");
                var sampleSouvenir = pack.Souvenirs!.First(s => !string.IsNullOrWhiteSpace(s.Name));
                vm.EquipmentQuery = sampleSouvenir.Name;
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.HasCrossSouvenirMatches);
                vm.JumpSearchToSouvenirsCommand.Execute(null);
                Assert.True(vm.IsSouvenirsTab);
                Assert.Equal(sampleSouvenir.Name, vm.Souvenirs.Query);
                Assert.Contains(vm.Souvenirs.FilteredSouvenirs, s => s.Name == sampleSouvenir.Name);

                vm.SwitchSectionCommand.Execute("Shop");
                var sampleAffix = pack.WebAffixes!.First(a => a.Category == "event" && !string.IsNullOrWhiteSpace(a.Name));
                vm.EquipmentQuery = sampleAffix.Name;
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.HasCrossAugmentMatches);
                vm.JumpSearchToAugmentsCommand.Execute(null);
                Assert.True(vm.IsAugmentsTab);
                Assert.Equal(sampleAffix.Name, vm.Augments.Query);
                Assert.Contains(vm.Augments.FilteredAugments, a => a.Name == sampleAffix.Name);
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void LiveHeroFollowSyncsShopSouvenirsAugmentsCodexAndOwnedUpgrades()
    {
        var (vm, windows, feed, _) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 424, Height = 740 };
            try
            {
                drawer.Show();

                // 模拟 GSI 推送：森海飞霞（含神杖池与魔晶池强化）+ 2600 金 + 背包有食人魔之斧 + 已解锁神杖与魔晶
                feed.PushSnapshot(new GameLiveSnapshot(
                    IsConnected: true,
                    HeroInternalName: "npc_dota_hero_hoodwink",
                    HeroDisplayName: null,
                    CurrentGold: 2600,
                    OwnedItemKeys: ["item_ogre_axe"],
                    GameTimeSeconds: 320)
                {
                    MatchId = 88001,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                    HasScepter = true,
                    HasShard = true,
                });
                Dispatcher.UIThread.RunJobs();

                // 全局英雄同步：商店、纪念品、强化词条、百科英雄页全部跟随森海飞霞
                Assert.Equal("森海飞霞", vm.SelectedHero?.Name);
                Assert.Equal("森海飞霞", vm.Souvenirs.ActiveHeroName);
                Assert.Equal("森海飞霞", vm.Augments.ActiveHeroName);
                Assert.Equal("森海飞霞", vm.Codex.SelectedHero?.Name);

                // 强化页同步神杖/魔晶解锁状态与英雄技能快捷过滤，并覆盖全部词条分类
                Assert.NotEmpty(vm.Augments.SkillFilterChips);
                Assert.NotEmpty(vm.Augments.FilteredAugments);
                Assert.Contains(vm.Augments.FilteredAugments, a => a.PoolBadge == "神杖池 · 已解锁 ✓");
                Assert.Contains(vm.Augments.FilteredAugments, a => a.PoolBadge == "魔晶池 · 已解锁 ✓");

                vm.SwitchSectionCommand.Execute("Augments");
                RenderAndSave(drawer, "layout-narrow-augments.png");

                vm.Augments.SetScopeCommand.Execute("EventEldritch");
                Assert.NotEmpty(vm.Augments.FilteredAugments);
                vm.Augments.SetScopeCommand.Execute("ItemSocket");
                Assert.NotEmpty(vm.Augments.FilteredAugments);
                vm.Augments.SetScopeCommand.Execute("SouvenirAffix");
                Assert.NotEmpty(vm.Augments.FilteredAugments);
                vm.Augments.SetScopeCommand.Execute("HeroSkill");
                Assert.NotEmpty(vm.Augments.FilteredAugments);
                vm.Augments.SetScopeCommand.Execute("HeroAvailable");

                // 商店页「身上材料可推进」与「身上可合」池过滤立即反映食人魔之斧可合成路线
                vm.SwitchSectionCommand.Execute("Shop");
                Assert.True(vm.HasOwnedUpgrades);
                Assert.Contains(vm.OwnedUpgradeChips, c => c.Key is "item_black_king_bar" or "item_ultimate_scepter");
                vm.SetPoolFilterCommand.Execute("OwnedProgress");
                Assert.True(vm.IsFilterOwnedProgress);
                Assert.NotEmpty(vm.FilteredEquipment);
                Assert.All(vm.FilteredEquipment, c => Assert.True(c.OwnedComponentCount > 0));
                vm.SetPoolFilterCommand.Execute("All");

                // 宽屏百科英雄页：基础技能下方内联对应强化词条，可强化参数带「可强化」角标
                vm.ToggleWideMode();
                drawer.Width = 1160;
                drawer.Height = 760;
                vm.SwitchSectionCommand.Execute("Codex");
                vm.Codex.ActiveTab = CodexTabKind.Heroes;
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(vm.Codex.SelectedHero);
                Assert.NotEmpty(vm.Codex.SelectedHero!.BaseAbilities);
                Assert.Contains(vm.Codex.SelectedHero!.BaseAbilities, a => a.HasInlineAugments);
                Assert.Contains(vm.Codex.SelectedHero!.BaseAbilities.SelectMany(a => a.Params), p => p.IsAugmentable);
                RenderAndSave(drawer, "layout-wide-codex-inline-augments.png");
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void PinnedEquipmentShopShelfAndBackpackDeductionWorkEndToEnd()
    {
        var (vm, windows, feed, _) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 424, Height = 760 };
            var hud = new PinnedHudWindow(vm.PinnedHud, windows) { Width = 310, Height = 520 };
            try
            {
                drawer.Show();
                hud.Show();

                feed.PushSnapshot(new GameLiveSnapshot(
                    IsConnected: true,
                    HeroInternalName: "npc_dota_hero_dawnbreaker",
                    HeroDisplayName: null,
                    CurrentGold: 4500,
                    OwnedItemKeys: [],
                    GameTimeSeconds: 120)
                {
                    MatchId = 99001,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                });
                Dispatcher.UIThread.RunJobs();

                // 钉住三类典型装备：单层合成（黑皇杖）、多层嵌套合成（散夜对剑）、双份同名秘银锤古董（守卫之眼）
                var bkb = vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar");
                var sny = vm.FilteredEquipment.Single(e => e.Key == "item_sange_and_yasha");
                var watchersGaze = vm.FilteredEquipment.Single(e => e.Key == "item_watchers_gaze");
                vm.TogglePinEquipmentCommand.Execute(bkb);
                vm.TogglePinEquipmentCommand.Execute(sny);
                vm.TogglePinEquipmentCommand.Execute(watchersGaze);
                Assert.True(sny.HasLeafBreakdown);
                Assert.True(sny.LeafComponentCount >= 4);

                // 1. 商店货架刷出整装黑皇杖 -> 商店横幅 + 详情卡片 + 钉住挂件同时给出直购提示
                vm.ToggleShopShelfItemCommand.Execute("item_black_king_bar");
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.HasActiveShopShelf);
                Assert.Contains(vm.PinnedShopAlerts, a => a.Key == "item_black_king_bar" && a.AlertText.Contains("商店刷出整装") && a.AlertText.Contains("可直购"));
                Assert.Contains("本轮在售", bkb.PinnedTargetHint);
                var bkbHud = vm.PinnedHud.PinnedRecipes.Single(r => r.Key == "item_black_king_bar");
                Assert.True(bkbHud.IsWholeInShop);
                Assert.True(bkbHud.HasShopAlert);
                Assert.Contains("商店刷出整装", bkbHud.ShopAlertText);

                // 2. 商店货架刷出直接散件（秘银锤）与递归前置散件（欢欣之刃 -> 夜叉 -> 散夜对剑）
                vm.ClearShopShelfCommand.Execute(null);
                vm.ToggleShopShelfItemCommand.Execute("item_mithril_hammer");
                vm.ToggleShopShelfItemCommand.Execute("item_blade_of_alacrity");
                vm.ToggleShopShelfPanelCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();

                Assert.Contains(vm.PinnedShopAlerts, a => a.Key == "item_black_king_bar" && a.AlertText.Contains("商店有散件"));
                Assert.Contains(vm.PinnedShopAlerts, a => a.Key == "item_watchers_gaze" && a.AlertText.Contains("商店有前置散件") && a.AlertText.Contains("秘银锤"));
                Assert.Contains(vm.PinnedShopAlerts, a => a.Key == "item_sange_and_yasha" && a.AlertText.Contains("商店有前置散件"));
                Assert.Contains(bkb.Components, c => c.Key == "item_mithril_hammer" && c.IsInShopShelf && c.ShowShelfHighlight);

                RenderAndSave(drawer, "layout-narrow-ingame-alerts.png");
                RenderAndSave(hud, "layout-hud-shelf-alerts.png");

                // 3. 背包抵扣：身上持有 1 把秘银锤时，仅需 1 把的黑皇杖不再重复提醒秘银锤；需要 2 把的黯灭仍应提醒第 2 把
                feed.PushSnapshot(new GameLiveSnapshot(
                    IsConnected: true,
                    HeroInternalName: "npc_dota_hero_dawnbreaker",
                    HeroDisplayName: null,
                    CurrentGold: 4500,
                    OwnedItemKeys: ["item_mithril_hammer"],
                    GameTimeSeconds: 180)
                {
                    MatchId = 99001,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                });
                Dispatcher.UIThread.RunJobs();

                Assert.DoesNotContain(vm.PinnedShopAlerts, a => a.Key == "item_black_king_bar" && a.AlertText.Contains("秘银锤"));
                Assert.Contains(vm.PinnedShopAlerts, a => a.Key == "item_watchers_gaze" && a.AlertText.Contains("秘银锤"));
                Assert.Contains(bkb.Components, c => c.Key == "item_mithril_hammer" && c.IsOwned && !c.ShowShelfHighlight);

                // 4. 背包已持有整件黑皇杖 -> 提示「背包已持有成装 ✓」，挂件显示「已持有 ✓」
                feed.PushSnapshot(new GameLiveSnapshot(
                    IsConnected: true,
                    HeroInternalName: "npc_dota_hero_dawnbreaker",
                    HeroDisplayName: null,
                    CurrentGold: 4500,
                    OwnedItemKeys: ["item_black_king_bar"],
                    GameTimeSeconds: 240)
                {
                    MatchId = 99001,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                });
                Dispatcher.UIThread.RunJobs();

                bkbHud = vm.PinnedHud.PinnedRecipes.Single(r => r.Key == "item_black_king_bar");
                Assert.True(bkbHud.IsOwnedComplete);
                Assert.Equal("已持有 ✓", bkbHud.StatusText);
                Assert.DoesNotContain(vm.PinnedShopAlerts, a => a.Key == "item_black_king_bar" && a.AlertText.Contains("商店有散件"));

                // 5. 新对局 MatchId 变化时自动清空旧轮货架
                feed.PushSnapshot(new GameLiveSnapshot(
                    IsConnected: true,
                    HeroInternalName: "npc_dota_hero_dawnbreaker",
                    HeroDisplayName: null,
                    CurrentGold: 500,
                    OwnedItemKeys: [],
                    GameTimeSeconds: 5)
                {
                    MatchId = 99002,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                });
                Dispatcher.UIThread.RunJobs();
                Assert.False(vm.HasActiveShopShelf);
                Assert.Equal(0, vm.ActiveShopShelfCount);
            }
            finally
            {
                hud.Close();
                drawer.Close();
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(424, 810, 2)]
    [InlineData(376, 520, 1)]
    public void ExpandedShelfLeavesAReadableInventoryViewport(int width, int height, int pins)
    {
        var (vm, windows, _, _) = CreateSut();
        using (vm) using (windows)
        {
            vm.SelectHero("斧王");
            vm.CurrentGold = 6000;
            foreach (string key in new[] { "item_satanic", "item_black_king_bar" }.Take(pins))
            {
                vm.TogglePinEquipment(vm.FilteredEquipment.Single(c => c.Key == key));
                vm.ToggleShopShelfItem(key);
            }
            vm.ToggleShopShelfPanelCommand.Execute(null);
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = width, Height = height };
            try
            {
                drawer.Show();
                RenderAndSave(drawer, $"shop-shelf-{width}x{height}.png");
                var list = drawer.FindControl<ScrollViewer>("ShopEquipmentScroll")!;
                var tools = drawer.FindControl<ScrollViewer>("ShopToolsScroll")!;
                output.WriteLine($"{width}×{height}, {vm.PinnedShopAlerts.Count} 条提醒：装备视口 {list.Viewport.Height}，操作区视口 {tools.Viewport.Height}。");
                Assert.Equal(pins, vm.PinnedShopAlerts.Count);
                Assert.True(list.Viewport.Height >= 120, $"装备视口仅 {list.Viewport.Height}");
                Assert.True(tools.Viewport.Height > 0 && tools.Extent.Height > tools.Viewport.Height);
                tools.ScrollToEnd();
                drawer.UpdateLayout();
                Assert.True(tools.Offset.Y > 0);
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void NarrowDrawerCanReachAnUnlockedUpgradeBucket()
    {
        var (vm, windows, _, _) = CreateSut();
        using (vm) using (windows)
        {
            vm.SelectHero("莉娜");
            vm.SwitchSectionCommand.Execute("Augments");
            vm.Augments.ToggleWeightPanelCommand.Execute(null);
            vm.Augments.ToggleScepterCommand.Execute(null);
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 376, Height = 520 };
            try
            {
                drawer.Show();
                Dispatcher.UIThread.RunJobs();
                var row = vm.Augments.BucketWeights.Single(r => r.Name == "腾焰斗篷");
                var text = drawer.GetVisualDescendants()
                    .OfType<TextBlock>().Single(t => t.Text == row.Name && t.DataContext == row);
                var box = text.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("dt-box"));
                box.BringIntoView();
                RenderAndSave(drawer, "augments-scepter-narrow.png");
                var point = box.TranslatePoint(new Point(0, 0), drawer)!.Value;
                Assert.InRange(point.Y, 0, drawer.ClientSize.Height - box.Bounds.Height);
                Assert.True(row.IsUnlocked);
                drawer.FindControl<AugmentsView>("AugmentsViewControl")!.FocusSearchBox();
                Assert.False(vm.Augments.IsWeightPanelOpen);
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void RouteOverviewDifficultyConfigAndStageRoundFilterWork()
    {
        var (vm, windows, _, _) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 1160, Height = 760 };
            try
            {
                vm.ToggleWideMode();
                drawer.Show();

                // 打开 16 关速览，校验 3 幕 16 格客观路线
                vm.SwitchSectionCommand.Execute("Route");
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.IsRouteTab);
                Assert.True(vm.Encounters.IsRouteMode);
                Assert.Equal(3, vm.Encounters.RouteActColumns.Count);
                Assert.Equal(16, vm.Encounters.RouteActColumns.Sum(a => a.Rounds.Count));

                // 切换难度 1 (0) -> 难度 5 (4) -> 难度 6+ (5)，核实客观客户端规则联动
                vm.Encounters.SelectAscensionCommand.Execute(0);
                string diff1Metrics = vm.Encounters.AscensionMetricsSummary;

                vm.Encounters.SelectAscensionCommand.Execute(4);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(4, vm.Encounters.SelectedAscension);
                Assert.NotEqual(diff1Metrics, vm.Encounters.AscensionMetricsSummary);
                Assert.NotEmpty(vm.Encounters.AscensionMilestones);
                RenderAndSave(drawer, "layout-wide-route-overview.png");

                vm.Encounters.SelectAscensionCommand.Execute(5);
                Assert.Equal(5, vm.Encounters.SelectedAscension);
                Assert.Contains(vm.Encounters.AscensionMilestones, m => m.Contains("无尽"));

                // 从 16 关速览点击关卡胶囊，直接跳到对应普通关/首领关详情
                var jumpChip = vm.Encounters.RouteActColumns
                    .SelectMany(a => a.Rounds)
                    .SelectMany(r => r.Encounters)
                    .First();
                vm.Encounters.JumpFromRouteChipCommand.Execute(jumpChip);
                Dispatcher.UIThread.RunJobs();
                Assert.False(vm.Encounters.IsRouteMode);

                // 普通关按单关关次速筛（例如第 7 关）
                vm.SwitchSectionCommand.Execute("Stages");
                vm.Encounters.ClearStageQueryCommand.Execute(null);
                int allStageCount = vm.Encounters.StageGroups.Sum(g => g.Stages.Count);
                Assert.True(allStageCount > 10);
                vm.Encounters.SelectStageRoundCommand.Execute(7);
                Dispatcher.UIThread.RunJobs();
                var round7Stages = vm.Encounters.StageGroups.SelectMany(g => g.Stages).ToArray();
                Assert.NotEmpty(round7Stages);
                Assert.True(round7Stages.Length < allStageCount);
                Assert.All(round7Stages, s => Assert.Equal(7, s.Entry.Round));

                vm.Encounters.SelectStageRoundCommand.Execute(0);
                Assert.Equal(allStageCount, vm.Encounters.StageGroups.Sum(g => g.Stages.Count));
            }
            finally { drawer.Close(); }
        }
    }
}
