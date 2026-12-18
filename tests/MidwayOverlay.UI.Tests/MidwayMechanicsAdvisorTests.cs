using Avalonia.Controls;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class MidwayMechanicsAdvisorTests
{
    private static (MainOverlayViewModel Vm, NoOpWindowOverlayService WinSvc, NoOpGsiStateFeed Gsi, OverlayDataPack Pack) CreateSut(TimeProvider? clock = null)
    {
        EmbeddedFullPackDataProvider dataProvider = new();
        OverlayDataPack pack = dataProvider.LoadPack();
        SkiaIconCatalog icons = new(pack.WebpAssets, pack.SvgAssets);
        NoOpWindowOverlayService winSvc = new();
        NoOpGsiStateFeed gsi = new();
        InMemoryPreferencesStore prefs = new();
        MainOverlayViewModel vm = new(dataProvider, icons, winSvc, gsi, prefs, shelfClock: clock);
        return (vm, winSvc, gsi, pack);
    }

    [Fact]
    public void ShopWeightsAndRerollCostMatchBuild27487976Rules()
    {
        // 三幕加速刷新费：Base + 15n + 5n^2
        Assert.Equal(50, MidwayMechanicsCalculator.CalculateNextRerollCost(0, 0));
        Assert.Equal(70, MidwayMechanicsCalculator.CalculateNextRerollCost(0, 1));
        Assert.Equal(100, MidwayMechanicsCalculator.CalculateNextRerollCost(0, 2));
        Assert.Equal(125, MidwayMechanicsCalculator.CalculateNextRerollCost(1, 0));
        Assert.Equal(200, MidwayMechanicsCalculator.CalculateNextRerollCost(2, 0));
        Assert.Equal(290, MidwayMechanicsCalculator.CalculateNextRerollCost(2, 3));

        // 属性书热度：-0.25 起，每次付刷 +0.25
        Assert.Equal(-0.25, MidwayMechanicsCalculator.CalculateTomeHeatDelta(0), 6);
        Assert.Equal(0.0, MidwayMechanicsCalculator.CalculateTomeHeatDelta(1), 6);
        Assert.Equal(0.50, MidwayMechanicsCalculator.CalculateTomeHeatDelta(3), 6);

        // 8 重权重：配件定向 ×12、古董配件 ×9.25、买得起跳过冷宫 ×0.025、买不起不进冷宫
        var candidates = new[]
        {
            new ShopWeightCandidate("item_bkb", "黑皇杖", 4050, ShopCandidateKind.ShopItem, HasOwnedComponent: true, IsAlreadyOwned: false),
            new ShopWeightCandidate("item_antique", "古董A", 5000, ShopCandidateKind.DirectAntique, HasOwnedComponent: true, IsAlreadyOwned: false),
            new ShopWeightCandidate("item_skipped", "跳过装", 2500, ShopCandidateKind.ShopItem, HasOwnedComponent: false, IsAlreadyOwned: false),
            new ShopWeightCandidate("item_expensive", "贵装", 8000, ShopCandidateKind.ShopItem, HasOwnedComponent: false, IsAlreadyOwned: false),
        };

        var eval = MidwayMechanicsCalculator.EvaluateShopWeights(
            candidates,
            currentGold: 5500,
            currentShelfKeys: new HashSet<string>(StringComparer.Ordinal),
            seenUnboughtKeys: new HashSet<string>(StringComparer.Ordinal) { "item_skipped", "item_expensive" },
            skippedAffordableKeys: new HashSet<string>(StringComparer.Ordinal) { "item_skipped" },
            actIndex: 1,
            paidRerollCount: 1,
            isRerollPreview: true);

        Assert.Equal(12.0, eval.ByKey["item_bkb"].Weight, 4);
        Assert.Equal(9.25, eval.ByKey["item_antique"].Weight, 4);
        Assert.Equal(0.025, eval.ByKey["item_skipped"].Weight, 4);   // 1.0 * 0.50 * 0.05
        Assert.Equal(0.10, eval.ByKey["item_expensive"].Weight, 4);  // 1.0 * 0.20 (unaffordable reroll) * 0.50 (seen)
        Assert.Equal(145, eval.NextPaidRerollCost);
    }

    [Fact]
    public void AugmentBucketWeightsRespectRoundCapsAndCarrierChannels()
    {
        var inputs = new[]
        {
            new AugmentBucketInput("q", "技能Q", AugmentBucketKind.RegularSkill, IsUnlocked: true, SocketedCount: 4),
            new AugmentBucketInput("innate", "先天", AugmentBucketKind.InnateSkill, IsUnlocked: true, SocketedCount: 0),
            new AugmentBucketInput("shard", "魔晶", AugmentBucketKind.ShardOrScepterSkill, IsUnlocked: true, SocketedCount: 0, HasFirstUnlockBonus: true),
            new AugmentBucketInput("scepter_locked", "神杖未买", AugmentBucketKind.ShardOrScepterSkill, IsUnlocked: false, SocketedCount: 0),
        };

        // 第 6 关封顶 +0.50（4 条也截断到 +0.50）；独立卷轴 90% 专属 / 10% 通用
        var r6 = MidwayMechanicsCalculator.EvaluateAugmentBuckets(inputs, roundNumber: 6, isComponentCarrier: false);
        Assert.Equal(0.50, r6.SocketBonusCap, 6);
        Assert.Equal(90.0, r6.ExclusiveChannelPct, 6);
        Assert.Equal(1.50, r6.Buckets[0].EffectiveWeight, 6);
        Assert.True(r6.Buckets[0].IsCapped);
        Assert.Equal(0.50, r6.Buckets[1].EffectiveWeight, 6);
        Assert.Equal(1.85, r6.Buckets[2].EffectiveWeight, 6); // 1.25 + 0.60 首次倾斜
        Assert.Equal(0.0, r6.Buckets[3].EffectiveWeight, 6);

        // 第 3 关封顶 0.00；配件孔 100% 专属
        var r3 = MidwayMechanicsCalculator.EvaluateAugmentBuckets(inputs, roundNumber: 3, isComponentCarrier: true);
        Assert.Equal(0.0, r3.SocketBonusCap, 6);
        Assert.Equal(100.0, r3.ExclusiveChannelPct, 6);
        Assert.Equal(1.0, r3.Buckets[0].EffectiveWeight, 6);
        Assert.Equal(r3.Buckets[0].ExclusiveSharePct, r3.Buckets[0].OverallChancePct, 6);
    }

    [Fact]
    public void RolloverAndExtraLifePricesMatchDifficultyCurve()
    {
        Assert.Equal(500, MidwayMechanicsCalculator.GetExtraLifePrice(0));
        Assert.Equal(600, MidwayMechanicsCalculator.GetExtraLifePrice(1));
        Assert.Equal(700, MidwayMechanicsCalculator.GetExtraLifePrice(2));
        Assert.Equal(800, MidwayMechanicsCalculator.GetExtraLifePrice(3));
        Assert.Equal(800, MidwayMechanicsCalculator.GetExtraLifePrice(5)); // 封顶 800

        var asc1 = MidwayMechanicsCalculator.CalculateRollover(ascensionLevel: 0, roundNumber: 3, roundGoldPool: 1500, earnedGold: 1000);
        Assert.Equal(500, asc1.UnearnedGold);
        Assert.Equal(100, asc1.GoldKeepPct);
        Assert.Equal(500, asc1.RecoverableGold);
        Assert.Equal(0, asc1.LostGold);
        Assert.Equal(100, asc1.XpKeepPct);

        var asc6 = MidwayMechanicsCalculator.CalculateRollover(ascensionLevel: 5, roundNumber: 13, roundGoldPool: 4000, earnedGold: 3000);
        Assert.Equal(1000, asc6.UnearnedGold);
        Assert.Equal(75, asc6.GoldKeepPct);
        Assert.Equal(750, asc6.RecoverableGold);
        Assert.Equal(250, asc6.LostGold);
        Assert.Equal(100, asc6.XpKeepPct);
    }

    [AvaloniaFact]
    public void OverlayViewsSyncShopWeightsAugmentBucketsAndRolloverCalculator()
    {
        var (vm, windows, feed, _) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 1040, Height = 760 };
            try
            {
                drawer.Show();
                Dispatcher.UIThread.RunJobs();

                // 1. 商店货架 + 跳过并付费刷新 + 新对局自动重置
                feed.PushSnapshot(Axe(6000));
                vm.ToggleShopShelfPanelCommand.Execute(null);
                vm.SelectShopActCommand.Execute("2");
                var target = vm.FilteredEquipment.Single(c => c.Key == "item_satanic"); // 原价 5,050，本次余额 6,000。
                vm.ToggleShopShelfItemCommand.Execute(target.Key);
                Dispatcher.UIThread.RunJobs();

                Assert.True(target.HasNextRefreshHint);
                Assert.Contains("10–14 关价档 · 已付刷 0 次", vm.ShopMechanicsSummaryText);

                vm.RecordPaidShopRerollCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(1, vm.ShopPaidRerollCount);
                Assert.Contains("下次刷新 220 金", vm.ShopMechanicsSummaryText);
                Assert.Contains("跳过冷宫", target.NextRefreshHint);

                // 新对局 MatchId 变化自动重置刷新计数与冷宫记录
                feed.PushSnapshot(new GameLiveSnapshot(true, "npc_dota_hero_axe", null, 3000, [], 60)
                {
                    MatchId = 1001,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                });
                feed.PushSnapshot(new GameLiveSnapshot(true, "npc_dota_hero_axe", null, 3000, [], 65)
                {
                    MatchId = 1002,
                    IsLocalParticipant = true,
                    HasMidwayEvidence = true,
                });
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(0, vm.ShopPaidRerollCount);

                // 2. 强化分桶权重推算面板
                vm.SwitchSectionCommand.Execute("Augments");
                vm.Augments.ToggleWeightPanelCommand.Execute(null);
                vm.Augments.SetWeightRoundBand("6");
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.Augments.IsWeightPanelOpen);
                Assert.NotEmpty(vm.Augments.BucketWeights);
                var firstSkill = vm.Augments.BucketWeights.First(b => b.IsUnlocked);
                string beforeWeight = firstSkill.WeightText;
                vm.Augments.IncrementBucketSocketCommand.Execute(firstSkill);
                vm.Augments.IncrementBucketSocketCommand.Execute(firstSkill);
                Dispatcher.UIThread.RunJobs();
                Assert.NotEqual(beforeWeight, firstSkill.WeightText);
                Assert.True(firstSkill.IsCapped);

                // 3. 16 关速览难度摘要修正（800 金上限 + 金币/经验分开结转）与结转试算器
                vm.SwitchSectionCommand.Execute("Route");
                vm.Encounters.SelectAscensionCommand.Execute(5);
                vm.Encounters.ToggleRolloverCalcCommand.Execute(null);
                vm.Encounters.UnearnedGoldInput = "1000";
                Dispatcher.UIThread.RunJobs();
                Assert.Contains("额外生命 800 金", vm.Encounters.AscensionMetricsSummary);
                Assert.Contains("金币滚存 75%", vm.Encounters.AscensionMetricsSummary);
                Assert.Contains("经验滚存 100%", vm.Encounters.AscensionMetricsSummary);
                Assert.Contains("下关实际可多拿 750 金", vm.Encounters.RolloverResultText);
            }
            finally
            {
                drawer.Close();
            }
        }
    }

    private static GameLiveSnapshot Axe(int? gold, ulong match = 1001) =>
        new(true, "npc_dota_hero_axe", null, gold, [], 60) { IsLocalParticipant = true, HasMidwayEvidence = true, MatchId = match };

    private static void Offer(BuildWorkspaceViewModel builds, string key, string price)
    {
        builds.NewOfferCommand.Execute(null);
        builds.PickCommand.Execute("offer");
        builds.Search = key;
        builds.AcceptChoiceCommand.Execute(Assert.Single(builds.PickResults, o => o.Key == key));
        builds.OfferPrice = price;
        builds.CommitOfferCommand.Execute(null);
    }

    private sealed class ShelfClock : TimeProvider
    {
        private long _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        public void Advance(int seconds) => _now += TimeSpan.FromSeconds(seconds).Ticks;
    }

    [AvaloniaFact]
    public void ConfirmedQuotesReachHudAndOnlyUnsoldCopiesAffectTheNextRefresh()
    {
        var (vm, windows, feed, _) = CreateSut();
        using (vm) using (windows)
        {
            const string key = "item_black_king_bar";
            feed.PushSnapshot(Axe(3500));
            var card = vm.FilteredEquipment.Single(c => c.Key == key);
            vm.TogglePinEquipment(card);
            vm.ToggleShopShelfItem(key);
            Offer(vm.Builds, key, "3240");
            Assert.Single(vm.Builds.ShelfRows);
            var pinned = Assert.Single(vm.PinnedHud.PinnedRecipes);
            Assert.Equal("可直购", pinned.StatusText);
            Assert.True(pinned.IsPositiveStatus);
            Assert.Contains("可直购", pinned.ShopAlertText);
            Assert.DoesNotContain("差钱降权", card.NextRefreshHint);
            Offer(vm.Builds, key, "3800");
            Assert.Equal(2, vm.ActiveShopShelfCount);
            vm.Builds.ToggleSoldCommand.Execute(vm.Builds.ShelfRows[0]);
            Assert.Equal(1, vm.ActiveShopShelfCount);
            Assert.Contains("还差 300 金", Assert.Single(vm.PinnedShopAlerts).AlertText);
            Assert.Equal("直购差 300 金", pinned.StatusText);
            Assert.False(pinned.IsPositiveStatus);
            vm.Builds.ToggleSoldCommand.Execute(vm.Builds.ShelfRows[0]);
            vm.RecordFreeShopRefresh();
            Assert.Contains("跳过冷宫", card.NextRefreshHint);
            Assert.Contains("差钱降权", card.NextRefreshHint); // 不把上一轮折扣带到下一轮。
            Assert.Equal(0, vm.ShopPaidRerollCount);
            Offer(vm.Builds, key, "3240");
            vm.ToggleShopShelfItem(key);
            Assert.False(vm.HasActiveShopShelf);
            Assert.Empty(vm.PinnedShopAlerts);
            var sold = Assert.Single(vm.Builds.ShelfRows);
            Assert.True(sold.Sold);
            vm.Builds.ToggleSoldCommand.Execute(sold);
            Assert.Contains("可直购", Assert.Single(vm.PinnedShopAlerts).AlertText);
        }
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AddingToAnExpiredShelfKeepsBothTheOldRecordAndThePendingChoice(bool quick, bool sameRound)
    {
        var clock = new ShelfClock();
        var (vm, windows, feed, _) = CreateSut(clock);
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(6000));
            Offer(vm.Builds, "item_satanic", "5050");
            clock.Advance(61);
            if (quick) vm.ToggleShopShelfItem("item_black_king_bar");
            else Offer(vm.Builds, "item_black_king_bar", "3240");

            Assert.Equal("撒旦之邪力", Assert.Single(vm.Builds.ShelfRows).Name);
            Assert.True(vm.Builds.ShelfNeedsConfirmation);
            Assert.False(vm.HasActiveShopShelf);
            vm.RecordPaidShopReroll();
            Assert.Equal(0, vm.ShopPaidRerollCount);
            Assert.True(vm.Builds.HasPendingShelfOffer);
            if (sameRound) vm.Builds.AppendToConfirmedShelfCommand.Execute(null);
            else vm.Builds.StartShelfWithOfferCommand.Execute(null);
            Assert.False(vm.Builds.HasPendingShelfOffer);
            Assert.Equal(sameRound ? 2 : 1, vm.ActiveShopShelfCount);
            var bkb = Assert.Single(vm.Builds.ShelfRows, r => r.Name == "黑皇杖");
            if (!quick) Assert.Contains("3,240", bkb.Availability);
            vm.RecordPaidShopReroll();
            Assert.Equal(1, vm.ShopPaidRerollCount);
            var satanic = vm.FilteredEquipment.Single(c => c.Key == "item_satanic");
            Assert.Contains(sameRound ? "下轮权重 0.025 " : "下轮权重 1 ", satanic.NextRefreshHint);
        }
    }

    [AvaloniaFact]
    public void SoldOutShelfCanRefreshWithoutCountingSoldEquipmentAsSkipped()
    {
        var clock = new ShelfClock();
        var (vm, windows, feed, _) = CreateSut(clock);
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(3500));
            var card = vm.FilteredEquipment.Single(c => c.Key == "item_black_king_bar");
            foreach (bool paid in new[] { false, true })
            {
                Offer(vm.Builds, card.Key, "3240");
                vm.Builds.ToggleSoldCommand.Execute(Assert.Single(vm.Builds.ShelfRows));
                clock.Advance(61);
                if (paid) vm.RecordPaidShopReroll(); else vm.RecordFreeShopRefresh();
                Assert.Equal(paid ? 1 : 0, vm.ShopPaidRerollCount);
                Assert.Empty(vm.Builds.ShelfRows);
                Assert.Contains("下轮权重 0.2 ", card.NextRefreshHint);
                Assert.DoesNotContain("已见", card.NextRefreshHint);
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void SoldOutShelfCannotLendAnExpiredQuoteToANewOffer(bool quick, bool sameRound)
    {
        var clock = new ShelfClock();
        var (vm, windows, feed, _) = CreateSut(clock);
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(3500));
            var bkb = vm.FilteredEquipment.Single(c => c.Key == "item_black_king_bar");
            vm.TogglePinEquipment(bkb);
            var hud = Assert.Single(vm.PinnedHud.PinnedRecipes);
            Offer(vm.Builds, bkb.Key, "3240");
            vm.Builds.ToggleSoldCommand.Execute(Assert.Single(vm.Builds.ShelfRows));
            var old = Assert.Single(vm.Builds.ShelfRows);
            clock.Advance(61);

            void AddNew()
            {
                if (quick) vm.ToggleShopShelfItem("item_satanic");
                else Offer(vm.Builds, "item_satanic", "4567");
            }
            AddNew();
            Assert.True(vm.Builds.HasPendingShelfOffer);
            vm.Builds.CancelPendingOfferCommand.Execute(null);
            Assert.True(Assert.Single(vm.Builds.ShelfRows).Sold);
            Assert.False(vm.HasActiveShopShelf);
            if (!quick) Assert.Equal("4567", vm.Builds.OfferPrice);
            AddNew();
            vm.RecordPaidShopReroll();
            vm.RecordFreeShopRefresh();
            vm.CountPaidRefreshOnlyCommand.Execute(null);
            vm.CountFreeRefreshOnlyCommand.Execute(null);
            vm.Builds.ToggleSoldCommand.Execute(old);
            Assert.True(Assert.Single(vm.Builds.ShelfRows).Sold);
            Assert.True(vm.Builds.HasPendingShelfOffer);
            Assert.Equal(0, vm.ShopPaidRerollCount);

            if (sameRound) vm.Builds.AppendToConfirmedShelfCommand.Execute(null);
            else vm.Builds.StartShelfWithOfferCommand.Execute(null);
            Assert.False(hud.IsWholeInShop);
            Assert.Equal(1, vm.ActiveShopShelfCount);
            vm.Builds.ToggleSoldCommand.Execute(old);
            if (!sameRound)
            {
                Assert.DoesNotContain(vm.Builds.ShelfRows, r => r.Id == old.Id);
                Assert.False(hud.IsWholeInShop);
                vm.ToggleShopShelfItem(bkb.Key);
            }
            Assert.Equal(sameRound ? "可直购" : "直购差 550 金", hud.StatusText);
            Assert.Contains(sameRound ? "报价 3,240" : "参考价 4,050", hud.ShopAlertText);
            vm.RecordPaidShopReroll();
            Assert.Contains(sameRound ? "下轮权重 0.005 " : "下轮权重 0.1 ", bkb.NextRefreshHint);
        }
    }

    [AvaloniaFact]
    public void CancellingAStaleAppendPreservesTheOfferDraftAndDoesNotReviveOldGoods()
    {
        var clock = new ShelfClock();
        var (vm, windows, feed, _) = CreateSut(clock);
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(3500));
            Offer(vm.Builds, "item_black_king_bar", "3240");
            var card = vm.FilteredEquipment.Single(c => c.Key == "item_black_king_bar");
            vm.TogglePinEquipment(card); // 先有报价，再创建挂件条目。
            var hud = Assert.Single(vm.PinnedHud.PinnedRecipes);
            Assert.Equal("可直购", hud.StatusText);
            feed.PushSnapshot(Axe(null));
            Assert.Equal("余额未知", hud.StatusText);
            Assert.False(hud.IsPositiveStatus);
            clock.Advance(61);
            Offer(vm.Builds, "item_satanic", "4567");
            Assert.Equal(card.RemainingGoldText, hud.StatusText);
            vm.Builds.CancelPendingOfferCommand.Execute(null);
            Assert.True(vm.Builds.IsOffer);
            Assert.Equal("4567", vm.Builds.OfferPrice);
            Assert.True(vm.Builds.ShelfNeedsConfirmation);
            Assert.DoesNotContain(vm.Builds.ShelfRows, r => r.Name == "撒旦之邪力");
            vm.ToggleShopShelfItem("item_black_king_bar");
            vm.Builds.AppendToConfirmedShelfCommand.Execute(null);
            var old = Assert.Single(vm.Builds.ShelfRows);
            Assert.False(old.Sold);
            Assert.Contains("3,240", old.Availability);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void NarrowShopAndWorkbenchOfferTheSameTwoShelfDecisions(bool soldOut)
    {
        var clock = new ShelfClock();
        var (vm, windows, feed, _) = CreateSut(clock);
        using (vm) using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 376, Height = 520 };
            var hud = new PinnedHudWindow(vm.PinnedHud, windows) { Width = 292, Height = 165 };
            string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts", soldOut ? "round3" : "round2"));
            void Capture(Window window, string file)
            {
                Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                Directory.CreateDirectory(dir); frame.Save(Path.Combine(dir, file));
            }
            try
            {
                drawer.Show(); hud.Show();
                feed.PushSnapshot(Axe(3500));
                Offer(vm.Builds, "item_black_king_bar", "3240");
                vm.TogglePinEquipment(vm.FilteredEquipment.Single(c => c.Key == "item_black_king_bar"));
                Capture(hud, "hud-confirmed-quote.png");
                Assert.Contains(hud.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "可直购");
                if (soldOut) vm.Builds.ToggleSoldCommand.Execute(Assert.Single(vm.Builds.ShelfRows));
                clock.Advance(61);
                vm.ToggleShopShelfItem("item_satanic");
                Capture(drawer, "stale-quick-offer.png");
                var choice = Assert.Single(drawer.GetVisualDescendants().OfType<PendingShelfOfferView>(), p => p.IsEffectivelyVisible);
                Assert.DoesNotContain(drawer.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible &&
                    (b.Command == vm.RecordPaidShopRerollCommand || b.Command == vm.RecordFreeShopRefreshCommand ||
                     b.Command == vm.CountPaidRefreshOnlyCommand || b.Command == vm.CountFreeRefreshOnlyCommand));
                var viewport = drawer.FindControl<ScrollViewer>("ShopToolsScroll")!;
                Assert.All(choice.GetVisualDescendants().OfType<Button>(), b =>
                {
                    double y = b.TranslatePoint(new Point(), viewport)!.Value.Y;
                    Assert.InRange(y, -1, viewport.Viewport.Height - b.Bounds.Height + 1);
                });
                vm.Builds.CancelPendingOfferCommand.Execute(null);
                vm.SwitchSectionCommand.Execute("Build");
                Offer(vm.Builds, "item_satanic", "4567");
                Capture(drawer, "stale-workshop-offer.png");
                var other = Assert.Single(drawer.GetVisualDescendants().OfType<PendingShelfOfferView>(), p => p.IsEffectivelyVisible);
                var action = other.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "换架，只录新商品");
                action.Command!.Execute(action.CommandParameter);
                Assert.Contains("4,567", Assert.Single(vm.Builds.ShelfRows).Availability);
            }
            finally { hud.Close(); drawer.Close(); }
        }
    }

    [AvaloniaTheory]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(6000, true)]
    public void OnlyKnownAffordableOffersEnterThePenalty(int? balance, bool penalized)
    {
        var (vm, windows, feed, _) = CreateSut();
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(balance));
            var card = vm.FilteredEquipment.Single(c => c.Key == "item_satanic");
            vm.ToggleShopShelfItem(card.Key);
            vm.RecordPaidShopReroll();
            Assert.Contains("已见", card.NextRefreshHint);
            Assert.Equal(penalized, card.NextRefreshHint.Contains("跳过冷宫"));
            Assert.Equal(balance == 0, card.NextRefreshHint.Contains("差钱降权"));
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void StaleShelfRequiresConfirmationOrExplicitCountOnly(bool confirm)
    {
        var clock = new ShelfClock();
        var (vm, windows, feed, _) = CreateSut(clock);
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(6000));
            var card = vm.FilteredEquipment.Single(c => c.Key == "item_satanic");
            if (confirm) Offer(vm.Builds, card.Key, "5050"); else vm.ToggleShopShelfItem(card.Key);
            clock.Advance(59);
            Assert.True(vm.HasActiveShopShelf);
            clock.Advance(1);
            vm.RecordPaidShopReroll(); // 即使 UI 的定时回调尚未执行，也不可丢记录。
            Assert.Equal(0, vm.ShopPaidRerollCount);
            Assert.True(vm.Builds.ShelfNeedsConfirmation);
            Assert.Single(vm.Builds.ShelfRows);
            Assert.Equal("货架待确认", vm.ShopShelfPillLabel);
            Assert.False(card.IsOnShopShelf);
            if (confirm)
            {
                vm.Builds.ConfirmShelfCommand.Execute(null);
                vm.RecordPaidShopReroll();
            }
            else vm.CountPaidRefreshOnlyCommand.Execute(null);
            Assert.Equal(1, vm.ShopPaidRerollCount);
            Assert.Empty(vm.Builds.ShelfRows);
            Assert.Equal(confirm, card.NextRefreshHint.Contains("跳过冷宫"));
            Assert.Equal(confirm, card.NextRefreshHint.Contains("已见"));
        }
    }

    [AvaloniaFact]
    public void NewMatchResetsManualInputsWhileBrowsingAndRoundChangesKeepMatchProgress()
    {
        var (vm, windows, feed, _) = CreateSut();
        using (vm) using (windows)
        {
            feed.PushSnapshot(Axe(6000));
            vm.ToggleShopShelfPanelCommand.Execute(null);
            var relic = vm.FilteredEquipment.First(c => c.SourceKind == EquipmentSourceKind.DirectAntique);
            vm.ToggleCraftedAntique(relic);
            Assert.True(relic.IsCraftedAntique);
            Assert.True(relic.HasNextRefreshHint);
            vm.SelectShopAct("2");
            vm.RecordPaidShopReroll();
            var row = vm.Augments.BucketWeights[0];
            vm.Augments.IncrementBucketSocket(row);
            vm.SelectHero("莉娜"); vm.SelectHero("斧王");
            Assert.Equal(1, vm.ShopPaidRerollCount);
            Assert.Equal(1, vm.Augments.BucketWeights.Single(r => r.Id == row.Id).SocketedCount);
            vm.AdvanceShopNextRound();
            Assert.Equal(2, vm.ShopActIndex);
            Assert.Equal(0, vm.ShopPaidRerollCount);
            Assert.Equal(1, vm.Augments.BucketWeights.Single(r => r.Id == row.Id).SocketedCount);
            feed.PushSnapshot(Axe(6000, 1002)); // 同英雄，时钟不倒退，也要识别新局。
            Assert.Equal(0, vm.ShopActIndex);
            Assert.All(vm.Augments.BucketWeights, r => Assert.Equal(0, r.SocketedCount));
            Assert.True(vm.FilteredEquipment.Single(c => c.Key == relic.Key).IsCraftedAntique);
            Assert.True(vm.FilteredEquipment.Single(c => c.Key == relic.Key).HasNextRefreshHint);
        }
    }

    // 本版资料的 hero_skill 目标清单；另用合成数据验证禁掉与活动专属池不入分母。
    private static ILookup<string, string> PackSkillTargets(OverlayDataPack pack) =>
        (pack.WebAffixes ?? []).Where(a => a.Category == "hero_skill" && !a.DropDisabled && !string.IsNullOrWhiteSpace(a.Target))
            .ToLookup(a => a.Hero ?? "", a => a.Target!.Trim(), StringComparer.Ordinal);

    [AvaloniaFact]
    public void ActualPackInnatesAndIndependentUpgradeAbilitiesUseTheirOwnPool()
    {
        var (vm, windows, _, pack) = CreateSut();
        using (vm) using (windows)
        {
            var aug = vm.Augments;
            var droppableTargetsByHero = PackSkillTargets(pack);
            Assert.Equal(31, pack.Heroes.Count);
            foreach (var hero in pack.Heroes)
            {
                aug.SyncSelectedHero(hero, GameLiveSnapshot.Disconnected);
                var heroTargets = droppableTargetsByHero[hero.Name].ToHashSet(StringComparer.Ordinal);
                Assert.Equal((hero.BaseAbilities ?? []).Where(a => a.Role == "innate" && heroTargets.Contains(a.Name)).Select(a => a.Name),
                    aug.BucketWeights.Where(b => b.Kind == AugmentBucketKind.InnateSkill).Select(b => b.Name));
            }
            foreach (var name in new[] { "莉娜", "森海飞霞", "斧王" })
            foreach (bool shard in new[] { false, true })
            foreach (bool scepter in new[] { false, true })
            {
                var hero = pack.Heroes.Single(h => h.Name == name);
                aug.SyncSelectedHero(hero, Axe(0) with { HeroInternalName = hero.InternalName, HasShard = shard, HasScepter = scepter });
                var buckets = aug.BucketWeights;
                if (name == "莉娜") Assert.Equal(scepter, buckets.Single(b => b.Name == "腾焰斗篷").IsUnlocked);
                else if (name == "森海飞霞")
                {
                    Assert.Equal(shard, buckets.Single(b => b.Name == "猎手旋镖").IsUnlocked);
                    Assert.Equal(scepter, buckets.Single(b => b.Name == "诱敌奇术").IsUnlocked);
                }
                else
                {
                    var shared = Assert.Single(buckets, b => b.Name == "反击螺旋");
                    Assert.True(shared.IsUnlocked);
                    Assert.Equal(AugmentBucketKind.RegularSkill, shared.Kind);
                    Assert.Contains(scepter ? "神杖词条已开" : "神杖词条未开", shared.RoleTag);
                }
            }
            aug.SyncSelectedHero(pack.Heroes.Single(h => h.Name == "森海飞霞"), GameLiveSnapshot.Disconnected);
            aug.ToggleShardCommand.Execute(null);
            Assert.True(aug.BucketWeights.Single(b => b.Name == "猎手旋镖").IsUnlocked);
            Assert.False(aug.BucketWeights.Single(b => b.Name == "诱敌奇术").IsUnlocked);
        }
    }

    [AvaloniaFact]
    public void ActualPackBucketsFollowDroppableTargetGroupsAndExcludeDisplayOnlySkills()
    {
        var (vm, windows, _, pack) = CreateSut();
        using (vm) using (windows)
        {
            var aug = vm.Augments;
            var droppableTargetsByHero = PackSkillTargets(pack);

            // 1. 全部 31 英雄：分桶与可常规掉落的英雄技能词条目标组一一对应，无重复、无空展示技能
            Assert.Equal(31, pack.Heroes.Count);
            int groups = 0, innates = 0, upgrades = 0;
            foreach (var hero in pack.Heroes)
            {
                aug.SyncSelectedHero(hero, GameLiveSnapshot.Disconnected);
                string[] expected = droppableTargetsByHero[hero.Name]
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .ToArray();
                string[] actual = aug.BucketWeights.Select(b => b.Name).ToArray();
                Assert.Equal(actual.Length, actual.Distinct(StringComparer.Ordinal).Count());
                Assert.Equal(expected, actual.OrderBy(x => x, StringComparer.Ordinal).ToArray());
                groups += actual.Length;
                innates += aug.BucketWeights.Count(r => r.Kind == AugmentBucketKind.InnateSkill);
                upgrades += aug.BucketWeights.Count(r => r.Kind == AugmentBucketKind.ShardOrScepterSkill);
            }
            Assert.Equal((186, 29, 12), (groups, innates, upgrades));

            // 2. 6 个仅展示、无词条技能不进入分桶权重，也无法增加已镶
            var displayOnlyCases = new (string Hero, string Skill)[]
            {
                ("祈求者", "元素祈唤"),
                ("工程师", "发射"),
                ("凯", "流派变换"),
                ("贝格至友", "停止尖啸"),
                ("光之守卫", "炎阳之缚"),
                ("破晓辰星", "会合"),
            };
            foreach (var (heroName, skillName) in displayOnlyCases)
            {
                aug.SyncSelectedHero(pack.Heroes.Single(h => h.Name == heroName), GameLiveSnapshot.Disconnected);
                Assert.DoesNotContain(aug.BucketWeights, b => b.Name == skillName);
                Assert.Contains(skillName, aug.WeightSummaryText);
            }

            // 3. 巨魔战将：合并目标 '旋风飞斧（远程） / 旋风飞斧（近战）' 仅占 1 桶，不重复拆分；同局切人保存、新局重置
            var troll = pack.Heroes.Single(h => h.Name == "巨魔战将");
            aug.SyncSelectedHero(troll, GameLiveSnapshot.Disconnected);
            Assert.Equal(5, aug.BucketWeights.Count);
            var trollMerged = Assert.Single(aug.BucketWeights, b => b.Name == "旋风飞斧（远程） / 旋风飞斧（近战）");
            Assert.Equal(AugmentBucketKind.RegularSkill, trollMerged.Kind);
            Assert.True(trollMerged.IsUnlocked);
            Assert.DoesNotContain(aug.BucketWeights, b => b.Name is "旋风飞斧（远程）" or "旋风飞斧（近战）");
            aug.IncrementBucketSocket(trollMerged);
            Assert.Equal(1, trollMerged.SocketedCount);

            // 4. 凯：无目标先天 '流派变换' 不占权重；保留 8 个独立目标 + 4 个 ' / ' 联合目标并显式标明模型假设
            var kez = pack.Heroes.Single(h => h.Name == "凯");
            aug.SyncSelectedHero(kez, GameLiveSnapshot.Disconnected);
            aug.IncrementBucketSocket(trollMerged);
            Assert.Equal(1, trollMerged.SocketedCount); // 旧页面的行已失效。
            Assert.Equal(12, aug.BucketWeights.Count);
            Assert.DoesNotContain(aug.BucketWeights, b => b.Kind == AugmentBucketKind.InnateSkill);
            string[] kezMergedTargets =
            [
                "回音重斩 / 天隼冲击",
                "制敌爪钩 / 利爪飞掷",
                "影武长刀 / 翔影之钗",
                "猛禽之舞 / 渡鸦之纱",
            ];
            foreach (string target in kezMergedTargets)
            {
                var row = Assert.Single(aug.BucketWeights, b => b.Name == target);
                Assert.Contains("模型假设", row.RoleTag);
            }
            Assert.Contains("模型假设", aug.WeightSummaryText);

            // 切回巨魔战将保留已镶，新局重置清零
            aug.SyncSelectedHero(troll, GameLiveSnapshot.Disconnected);
            Assert.Equal(1, aug.BucketWeights.Single(b => b.Id == trollMerged.Id).SocketedCount);
            aug.ResetMatchSimulation();
            Assert.Equal(0, aug.BucketWeights.Single(b => b.Id == trollMerged.Id).SocketedCount);

            // 5. 贝格至友：排除 '停止尖啸' 和无独立词条的 '鲸吞'；同时保留独立 '神嚎之沌'（含魔晶状态）、联合 '神嚎之沌 / 鲸吞'（模型假设）、先天 '疯狂之渊'、独立神杖 '彼端触须'
            var bex = pack.Heroes.Single(h => h.Name == "贝格至友");
            aug.SyncSelectedHero(bex, Axe(0) with { HeroInternalName = bex.InternalName, HasShard = false, HasScepter = false });
            Assert.Equal(7, aug.BucketWeights.Count);
            Assert.DoesNotContain(aug.BucketWeights, b => b.Name is "停止尖啸" or "鲸吞");
            var bexUlt = Assert.Single(aug.BucketWeights, b => b.Name == "神嚎之沌");
            Assert.True(bexUlt.IsUnlocked);
            Assert.Equal(AugmentBucketKind.RegularSkill, bexUlt.Kind);
            Assert.Contains("魔晶词条未开", bexUlt.RoleTag);
            var bexMerged = Assert.Single(aug.BucketWeights, b => b.Name == "神嚎之沌 / 鲸吞");
            Assert.True(bexMerged.IsUnlocked);
            Assert.Contains("模型假设", bexMerged.RoleTag);
            Assert.Single(aug.BucketWeights, b => b.Name == "疯狂之渊" && b.Kind == AugmentBucketKind.InnateSkill);
            var bexScepter = Assert.Single(aug.BucketWeights, b => b.Name == "彼端触须" && b.Kind == AugmentBucketKind.ShardOrScepterSkill);
            Assert.False(bexScepter.IsUnlocked);
            aug.IncrementBucketSocket(bexScepter);
            Assert.Equal(0, bexScepter.SocketedCount);

            aug.SyncSelectedHero(bex, Axe(0) with { HeroInternalName = bex.InternalName, HasShard = true, HasScepter = true });
            Assert.Contains("魔晶词条已开", aug.BucketWeights.Single(b => b.Name == "神嚎之沌").RoleTag);
            Assert.True(aug.BucketWeights.Single(b => b.Name == "彼端触须").IsUnlocked);
        }
    }

    [Fact]
    public void DropDisabledAndNonRegularHeroAffixesDoNotCreateBuckets()
    {
        static HeroBaseAbilityEntry Ability(string key, string name, string role) =>
            new(key, name, "", role, "", "", "", 4, [], [], false, [], [], false, false, false, null, "", [], []);

        var hero = new HeroPoolProfile(
            "测试英雄", "npc_dota_hero_test", "test", "", "力量", "近战", "", "test",
            [], [], [],
            BaseAbilities:
            [
                Ability("test_q", "常规技能", "basic"),
                Ability("test_disabled", "禁掉技能", "basic"),
                Ability("test_event", "奇遇池技能", "basic"),
                Ability("test_innate_empty", "无词条先天", "innate"),
            ]);

        var defs = new ActivityDefinitions(
            "test-build",
            [
                new("af_ok", "正常词条", "affix", 1, ["test_q"], null, "", null),
                new("af_dis", "禁掉词条", "affix", 2, ["test_disabled"], null, "", null),
                new("af_evt", "奇遇词条", "affix", 3, ["test_event"], "EventNPC", "", null),
            ],
            new Dictionary<string, string>());

        var pack = new OverlayDataPack(
            OverlayDataPack.CurrentSchemaVersion, "test", "test-build",
            [hero], [], [], [], [], [], new Dictionary<string, string>(),
            WebAffixes:
            [
                new("h-1", "hero_skill", "伤害", hero.Name, "常规技能", "", "", "h1", [], ["af_ok"]),
                new("h-2", "hero_skill", "禁掉伤害", hero.Name, "禁掉技能", "", "", "h2", [], ["af_dis"], DropDisabled: true),
                new("h-3", "hero_skill", "奇遇伤害", hero.Name, "奇遇池技能", "", "", "h3", [], ["af_evt"]),
            ],
            ActivityDefinitions: defs);

        using var icons = new SkiaIconCatalog(new Dictionary<string, string>());
        var aug = new AugmentsViewModel(pack, new ActivityCatalog(pack), icons);
        aug.SyncSelectedHero(hero, GameLiveSnapshot.Disconnected);

        var only = Assert.Single(aug.BucketWeights);
        Assert.Equal("常规技能", only.Name);
        Assert.Equal(AugmentBucketKind.RegularSkill, only.Kind);
        Assert.Contains("禁掉技能", aug.WeightSummaryText);
        Assert.Contains("奇遇池技能", aug.WeightSummaryText);
        Assert.Contains("无词条先天", aug.WeightSummaryText);
    }

    [Fact]
    public void SmallPositiveWeightsAndStackedReasonsRemainVisible()
    {
        ShopWeightCandidate[] candidates = [new("a", "目标", 3000, ShopCandidateKind.DirectAntique, false, false),
            new("b", "配件目标", 3500, ShopCandidateKind.ShopItem, true, false)];
        var evaluation = MidwayMechanicsCalculator.EvaluateShopWeights(candidates, 4000,
            new HashSet<string>(), new HashSet<string> { "a", "b" }, new HashSet<string> { "a" }, 0, 0);
        Assert.Equal(0.0025, evaluation.ByKey["a"].Weight, 6);
        Assert.Contains("0.0025", evaluation.ByKey["a"].HintText);
        Assert.Contains("<0.1%", evaluation.ByKey["a"].HintText);
        Assert.Contains("裸古董", evaluation.ByKey["a"].ReasonTag);
        Assert.Contains("跳过冷宫", evaluation.ByKey["a"].ReasonTag);
        Assert.Contains("配件定向", evaluation.ByKey["b"].ReasonTag);
        Assert.Contains("已见", evaluation.ByKey["b"].ReasonTag);
    }

    [Fact]
    public void AncientTierExtrapolationAnd38kAffixBudgetFeasibilityMatchClientRules()
    {
        // 1. 常规词条线性跨度外推：V5 = V4 + (V4 - V3)
        Assert.Equal(125.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(75.0, 100.0, isCooldownOrManaReduction: false), 4);
        Assert.Equal(130.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(80.0, 105.0, isCooldownOrManaReduction: false), 4);
        Assert.Equal(45.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(25.0, 35.0, isCooldownOrManaReduction: false), 4);
        Assert.Equal(2.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(0.0, 1.0, isCooldownOrManaReduction: false), 4);
        Assert.Equal(3.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(1.0, 2.0, isCooldownOrManaReduction: false), 4);

        // 2. 冷却/魔耗类按剩余比例等比递减并向上取整（封顶 99%）
        Assert.Equal(24.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(16.0, 20.0, isCooldownOrManaReduction: true), 4);
        Assert.Equal(30.0, MidwayMechanicsCalculator.CalculateAncientAffixValue(20.0, 25.0, isCooldownOrManaReduction: true), 4);

        // 3. 强化双轨价差：散件附带加价仅独立卷轴一半
        Assert.Equal(250, MidwayMechanicsCalculator.GetComponentAffixSurcharge(1));
        Assert.Equal(1200, MidwayMechanicsCalculator.GetComponentAffixSurcharge(4));
        Assert.Equal(1140, MidwayMechanicsCalculator.GetComponentAffixSurcharge(4, hasAugmentCostBlessing: true));
        Assert.Equal(500, MidwayMechanicsCalculator.GetStandaloneScrollCost(1));
        Assert.Equal(2400, MidwayMechanicsCalculator.GetStandaloneScrollCost(4));
        Assert.Equal(2280, MidwayMechanicsCalculator.GetStandaloneScrollCost(4, hasAugmentCostBlessing: true));

        // 4. 38,000 金满强化可行性：4 件核心高孔可行，6 件 34 孔超支
        var fourItem = MidwayMechanicsCalculator.EvaluateFullAugmentFeasibility(bareEquipmentCost: 20500, totalSockets: 24);
        Assert.True(fourItem.IsFeasible);
        Assert.True(fourItem.RemainingGold > 0);

        var sixItem = MidwayMechanicsCalculator.EvaluateFullAugmentFeasibility(bareEquipmentCost: 34500, totalSockets: 34);
        Assert.False(sixItem.IsFeasible);
        Assert.True(sixItem.RemainingGold < -10000);

        // 5. CodexPropertyRow 远古悬浮提示
        CodexPropertyRow statRow = new("属性和被动加成", "25", "50", "75", "100", HasFourTiers: true);
        Assert.Contains("远古（5 档上限）：125", statRow.AncientTooltip);
        CodexPropertyRow cdrRow = new("冷却缩减（%）", "8", "12", "16", "20", HasFourTiers: true);
        Assert.Contains("远古（5 档上限）：24", cdrRow.AncientTooltip);
    }

    [Fact]
    public void WorkshopKeepsSocketPercentagesFractionalAndRoundsEachCharge()
    {
        var items = new EmbeddedFullPackDataProvider().LoadPack().WebAffixes!.ToDictionary(a => a.Id);
        foreach (var (copyTier, expected) in new[] { (4, 375.0), (5, 406.25) })
        {
            var slot = new BuildSlotConfig("item_octarine_core", 4,
                [new("is-1", 5), new("is-1", copyTier), new("is-1", 3), new("is-5", 3)]);
            Assert.Equal(expected, BuildWorkshopCalculator.ComputeSlotCalc(slot, items).TotalStatPct);
        }
        var charges = BuildWorkshopCalculator.ComputeSlotCalc(new("item_dagon_5", 3,
            [new("is-3", 5), new("is-5", 2), null]), items);
        Assert.Equal(2.30, charges.SocketDetails[0].EffVal, 6);
        Assert.Equal(2, charges.ExtraCharges);
    }
}
