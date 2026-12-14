using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class OverlayUiVisualTests
{
    private static readonly string ScreenshotDir = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "screenshots"));

    private static (MainOverlayViewModel Vm, NoOpWindowOverlayService WinSvc, NoOpGsiStateFeed Gsi) CreateSut()
    {
        EmbeddedFullPackDataProvider dataProvider = new();
        OverlayDataPack pack = dataProvider.LoadPack();
        SkiaIconCatalog icons = pack.WebpAssets.Count > 0
            ? new(pack.WebpAssets, pack.SvgAssets)
            : new(new Dictionary<string, string>(), (pack.AssetManifest ?? new Dictionary<string, AssetSourceEntry>())
                .Keys.ToDictionary(k => k, _ => "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M12 2L22 12L12 22L2 12Z\"/></svg>", StringComparer.Ordinal));
        NoOpWindowOverlayService winSvc = new();
        NoOpGsiStateFeed gsi = new();
        InMemoryPreferencesStore prefs = new();
        MainOverlayViewModel vm = new(dataProvider, icons, winSvc, gsi, prefs);
        return (vm, winSvc, gsi);
    }

    [AvaloniaTheory]
    [InlineData("item_dc_vermillion_robe", 4, "650", "35")]
    [InlineData("item_dc_arcanists_armor", 3, "425", "120")]
    [InlineData("item_dc_devils_will", 2, "900", "100")]
    public void EquipmentDetailShowsLocalizedSkillText(string key, int sections, string firstValue, string secondValue)
    {
        var (vm, windows, _) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 420, Height = 800 };
            try
            {
                drawer.Show();
                var card = vm.FilteredEquipment.Single(e => e.Key == key);
                vm.EquipmentQuery = card.Name;
                vm.SelectEquipment(card);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(sections, card.Abilities.Count);
                var texts = drawer.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
                foreach (var ability in card.Abilities)
                {
                    Assert.Contains(texts, t => t.Text == ability.Heading);
                    Assert.Contains(texts, t => t.Text == ability.Body);
                    Assert.DoesNotMatch(@"%[a-zA-Z_]|\{\{", ability.Body);
                }
                var bodies = string.Join(" ", card.Abilities.Select(a => a.Body));
                Assert.Contains(firstValue, bodies);
                Assert.Contains(secondValue, bodies);
                Directory.CreateDirectory(ScreenshotDir);
                var scroll = drawer.FindControl<ScrollViewer>("ShopDetailScroll")!;
                foreach (var ability in card.Abilities)
                {
                    var body = texts.Single(t => t.Text == ability.Body);
                    body.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    var top = body.TranslatePoint(default, scroll)!.Value.Y;
                    Assert.InRange(top, -1, scroll.Viewport.Height - 1);
                    if (ability == card.Abilities[0])
                        RenderAndSave(drawer, Path.Combine(ScreenshotDir, key + ".png"));
                }
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void InputsAndOpenTooltipsUseTheApplicationFontSizes()
    {
        var input = new TextBox();
        var tip = new ToolTip { Content = "搜索装备" };
        ToolTip.SetTip(input, tip);
        var window = new Window { Content = input };
        try
        {
            window.Show();
            ToolTip.SetIsOpen(input, true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(15d, input.FontSize);
            Assert.Equal(13d, tip.FontSize);
        }
        finally { ToolTip.SetIsOpen(input, false); window.Close(); }
    }

    [AvaloniaFact]
    public void ShopSearch_ReverseLookup_And_GsiSnapshot_WorkAsExpected()
    {
        (MainOverlayViewModel vm, _, NoOpGsiStateFeed gsi) = CreateSut();
        using (vm)
        {
            Assert.Null(vm.SelectedHero);
            Assert.Null(vm.SelectedEquipment);
            Assert.Equal(209, vm.FilteredEquipment.Count);
            vm.SelectHero("祈求者");
            Assert.Null(vm.SelectedEquipment);
            Assert.True(vm.FilteredEquipment.Count >= 20);

            // 1. 拼音缩写检索
            vm.EquipmentQuery = "hhz";
            Assert.Contains(vm.FilteredEquipment, e => e.Key == "item_black_king_bar");

            vm.EquipmentQuery = "yttj";
            Assert.Contains(vm.FilteredEquipment, e => e.Key == "item_aether_lens");
            vm.EquipmentQuery = string.Empty;

            // 2. 散件向上反查：以太透镜 -> 原力靴、望远镜
            vm.ToggleReverseLookupComponent("item_aether_lens");
            Assert.True(vm.HasReverseLookup);
            Assert.Contains(vm.FilteredEquipment, e => e.Key == "item_dc_force_boots");
            Assert.Contains(vm.FilteredEquipment, e => e.Key == "item_dc_telescope");
            vm.ClearReverseLookup();

            // 3. 推送 GSI 实时状态：自动切换水晶室女、同步金钱并勾选黑皇杖配件秘银锤（1600 金）
            gsi.PushSnapshot(new GameLiveSnapshot(
                IsConnected: true,
                HeroInternalName: "npc_dota_hero_crystal_maiden",
                HeroDisplayName: "水晶室女",
                CurrentGold: 2600,
                OwnedItemKeys: ["item_mithril_hammer"],
                GameTimeSeconds: 420));
            Dispatcher.UIThread.RunJobs();

            Assert.True(vm.IsGsiConnected);
            Assert.Equal("水晶室女", vm.SelectedHero?.Name);
            Assert.Null(vm.SelectedEquipment);
            Assert.Equal("2,600 金", vm.CurrentGoldText);

            EquipmentCardViewModel bkb = Assert.Single(vm.FilteredEquipment, e => e.Key == "item_black_king_bar");
            Assert.Equal(1, bkb.OwnedComponentCount);
            Assert.Equal(2450, bkb.RemainingGold);
            Assert.True(bkb.CanAffordNow);

            // 4. 钉住配方与奖励关口诀同步到 PinnedHudViewModel
            vm.TogglePinEquipment(bkb);
            vm.TogglePinBonusRound(vm.BonusRounds.First(b => b.Key == "bonus_mystery_box"));
            Assert.Single(vm.PinnedHud.PinnedRecipes);
            Assert.NotNull(vm.PinnedHud.PinnedBonus);
            Assert.Equal("神秘洗牌", vm.PinnedHud.PinnedBonus!.Name);
        }
    }

    [AvaloniaFact]
    public void GsiBadgeAndRecipeButtonReflectTheInventorySource()
    {
        Directory.CreateDirectory(ScreenshotDir);
        var (vm, windows, feed) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = 376 };
            try
            {
                vm.SelectHero("水晶室女");
                vm.EquipmentQuery = "hhz";
                drawer.Show();
                var receipt = new GameLiveSnapshot(true, null, null, null, [], 0) { HasInventoryData = false };
                feed.PushSnapshot(receipt);
                RenderAndSave(drawer, Path.Combine(ScreenshotDir, "16-gsi-received.png"));
                void AssertBadge(string label) => Assert.Contains(drawer.GetVisualDescendants().OfType<TextBlock>(),
                    t => t.IsEffectivelyVisible && t.Text == label);
                AssertBadge("已收到推送");
                const string hammer = "item_mithril_hammer";
                var chip = drawer.GetVisualDescendants().OfType<Button>().Single(b =>
                    b.DataContext is RecipeComponentViewModel { Key: hammer } && b.Classes.Contains("recipe-comp-pill"));
                Assert.True(chip.IsEffectivelyEnabled);
                var at = chip.TranslatePoint(new Point(chip.Bounds.Width / 2, chip.Bounds.Height / 2), drawer)!.Value;
                drawer.MouseDown(at, MouseButton.Left);
                drawer.MouseUp(at, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.Contains("owned", chip.Classes);

                feed.PushSnapshot(new GameLiveSnapshot(true, "npc_dota_hero_crystal_maiden", null, 0, ["item_ogre_axe"], 0));
                RenderAndSave(drawer, Path.Combine(ScreenshotDir, "17-gsi-synced.png"));
                AssertBadge("数据已同步");
                Assert.False(chip.IsEffectivelyEnabled);
                Assert.DoesNotContain("owned", chip.Classes);
                Assert.Contains(drawer.GetVisualDescendants().OfType<Button>(), b =>
                    b.DataContext is RecipeComponentViewModel { Key: "item_ogre_axe" } && b.Classes.Contains("owned"));
                feed.PushSnapshot(GameLiveSnapshot.Disconnected);
                Dispatcher.UIThread.RunJobs();
                AssertBadge("手动模式");
                Assert.True(chip.IsEffectivelyEnabled);
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClickingEquipmentShowsItsRecipeInTheDetailPane(bool wide)
    {
        var (vm, windows, _) = CreateSut();
        using (vm)
        using (windows)
        {
            var drawer = new OverlayDrawerWindow(vm, windows) { Width = wide ? 1180 : 376 };
            try
            {
                if (wide) vm.ToggleWideMode();
                drawer.Show();
                var detail = drawer.FindControl<Grid>("ShopDetailHost")!;
                var list = drawer.FindControl<Grid>("ShopListColumn")!;
                void Click(Control control)
                {
                    var p = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), drawer)!.Value;
                    drawer.MouseDown(p, MouseButton.Left);
                    drawer.MouseUp(p, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    drawer.UpdateLayout();
                }
                void Open(string query, string name)
                {
                    vm.EquipmentQuery = query;
                    Dispatcher.UIThread.RunJobs();
                    drawer.UpdateLayout();
                    Click(list.GetVisualDescendants().OfType<TextBlock>()
                        .Single(t => t.DataContext is EquipmentCardViewModel && t.Text == name && t.IsEffectivelyVisible));
                    Assert.Equal(name, vm.SelectedEquipment?.Name);
                }
                bool Shows(string text) => detail.GetVisualDescendants().OfType<TextBlock>()
                    .Any(t => t.IsEffectivelyVisible && t.Text == text);
                Button[] RecipePills() => detail.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("recipe-comp-pill") && b.DataContext is RecipeComponentViewModel)
                    .ToArray();
                void AssertRecipePills(params string[] expectedNames)
                {
                    var pills = RecipePills();
                    var actual = pills.Select(b => ((RecipeComponentViewModel)b.DataContext!).Name).ToArray();
                    Assert.Equal(expectedNames, actual);
                    foreach (var pill in pills)
                    {
                        var comp = (RecipeComponentViewModel)pill.DataContext!;
                        var img = pill.GetVisualDescendants().OfType<Image>().Single();
                        if (comp.IsScroll)
                        {
                            Assert.False(img.IsEffectivelyVisible);
                        }
                        else
                        {
                            Assert.True(img.IsEffectivelyVisible, $"详情页配件「{comp.Name}」未显示图标。");
                            Assert.NotNull(img.Source);
                        }
                    }
                }
                IEnumerable<Button> RouteButtons() => detail.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.Command == vm.CycleRecipeCommand);

                Open("bkb", "黑皇杖");
                Assert.Equal(wide, vm.IsWideLayout);
                Directory.CreateDirectory(ScreenshotDir);
                RenderAndSave(drawer, Path.Combine(ScreenshotDir, wide ? "shop-recipe-wide.png" : "shop-recipe-compact.png"));
                Assert.True(Shows("合成配方"), "黑皇杖详情缺少合成配方标题。");
                AssertRecipePills("秘银锤", "食人魔之斧", "卷轴");
                Assert.Empty(RouteButtons());

                // 详情页配件胶囊点击后应与列表同步切换已拥有状态。
                var detailHammer = RecipePills().First(b => ((RecipeComponentViewModel)b.DataContext!).Key == "item_mithril_hammer");
                Click(detailHammer);
                Assert.Contains("owned", detailHammer.Classes);
                Click(detailHammer);
                Assert.DoesNotContain("owned", detailHammer.Classes);

                var scroll = drawer.FindControl<ScrollViewer>("ShopDetailScroll")!;
                scroll.ScrollToEnd();
                drawer.UpdateLayout();
                if (!wide) Assert.True(scroll.Offset.Y > 0);
                Open("秘银锤", "黯灭");
                AssertRecipePills("秘银锤", "秘银锤", "枯萎之珠");
                Assert.Equal(0d, scroll.Offset.Y);

                Open("scj", "三叉戟");
                AssertRecipePills("慧光", "散华", "夜叉", "卷轴");
                Click(Assert.Single(RouteButtons()));
                AssertRecipePills("散慧对剑", "夜叉", "卷轴");

                Open("ssbs", "闪烁匕首");
                Assert.False(Shows("合成配方"));
                Assert.Empty(RecipePills());
                Assert.Empty(RouteButtons());
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void RenderAllOverlayStates_AndCaptureSkiaScreenshots()
    {
        Directory.CreateDirectory(ScreenshotDir);
        (MainOverlayViewModel vm, NoOpWindowOverlayService winSvc, NoOpGsiStateFeed gsi) = CreateSut();
        using (vm)
        {
            var session = new OverlayWindowSession(vm, winSvc);
            var drawer = session.Drawer;
            drawer.Show();
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "01-shop-craft-default.png"));
            vm.ToggleHeroPickerCommand.Execute(null);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "10-hero-picker.png"));
            gsi.PushSnapshot(new GameLiveSnapshot(true, "npc_dota_hero_invoker", "祈求者", 2600,
                ["item_mithril_hammer", "item_void_stone"], 360));

            // 场景 2：以太透镜散件反查 + 选中望远镜查看 Dota 2 Tooltip
            vm.ToggleReverseLookupComponent("item_aether_lens");
            vm.SelectEquipment(vm.FilteredEquipment.FirstOrDefault(e => e.Key == "item_dc_telescope") ?? vm.FilteredEquipment[0]);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "02-shop-reverse-lookup.png"));
            vm.ClearReverseLookup();
            vm.EquipmentQuery = "三叉戟";
            vm.SelectEquipment(Assert.Single(vm.FilteredEquipment));
            vm.CycleRecipeCommand.Execute(vm.SelectedEquipment);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "07-alternative-recipe.png"));
            vm.EquipmentQuery = string.Empty;

            // 场景 3：奖励关一屏口诀卡（平衡表演）
            vm.SwitchSectionCommand.Execute("Bonus");
            vm.Encounters.SelectBonusCommand.Execute(vm.Encounters.FilteredBonuses.First(b => b.Key == "bonus_tight_rope"));
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "03-bonus-round-cheatsheet.png"));
            var title = drawer.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "迷乱奇境");
            Assert.True(title.IsEffectivelyVisible);
            Assert.DoesNotContain(title.TextLayout.TextLines, line => line.HasCollapsed);

            // 场景 4：普通关卡、首领安可与关底事件
            vm.SwitchSectionCommand.Execute("Stages");
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "04-stages-timeline-npc.png"));
            vm.SwitchSectionCommand.Execute("Bosses");
            var encoreBoss = vm.Encounters.FilteredBosses.First(b => b.Key == "combat_16_cogliacci_transformed");
            vm.Encounters.SelectBossCommand.Execute(encoreBoss);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "difficulty-encore.png"));
            var encoreCard = drawer.GetVisualDescendants().OfType<Border>().Single(b =>
                b.Classes.Contains("dota-tooltip") && ReferenceEquals(b.DataContext, vm.Encounters.SelectedBoss));
            Assert.Contains(encoreCard.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "难度 4（花衣小丑）及以上触发");

            vm.SwitchSectionCommand.Execute("Intermission");
            vm.Encounters.SetIntermissionTabCommand.Execute("vips");
            Dispatcher.UIThread.RunJobs(); drawer.UpdateLayout();
            var discount = drawer.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "代价：最大魔法值降低 15%");
            discount.BringIntoView();
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "06-event-deals.png"));

            // 场景 5：穿透微挂件（钉住黑皇杖 + 神秘洗牌口诀）
            vm.SwitchSectionCommand.Execute("Shop");
            EquipmentCardViewModel? bkb = vm.FilteredEquipment.FirstOrDefault(e => e.Key == "item_black_king_bar");
            if (bkb is not null)
            {
                vm.TogglePinEquipment(bkb);
            }

            BonusRoundItemViewModel? shuffle = vm.BonusRounds.FirstOrDefault(b => b.Key == "bonus_mystery_box");
            if (shuffle is not null)
            {
                vm.TogglePinBonusRound(shuffle);
            }

            var hud = session.Hud;
            Assert.True(hud.IsVisible);
            RenderAndSave(hud, Path.Combine(ScreenshotDir, "05-pinned-hud-widget.png"));

            hud.Close();
            drawer.Close();
        }

        string[] expectedFiles =
        [
            "01-shop-craft-default.png",
            "02-shop-reverse-lookup.png",
            "03-bonus-round-cheatsheet.png",
            "04-stages-timeline-npc.png",
            "05-pinned-hud-widget.png",
            "06-event-deals.png",
            "07-alternative-recipe.png",
        ];

        foreach (string file in expectedFiles)
        {
            string fullPath = Path.Combine(ScreenshotDir, file);
            Assert.True(File.Exists(fullPath), $"未生成截图：{fullPath}");
            Assert.True(new FileInfo(fullPath).Length > 4096, $"截图文件异常偏小：{fullPath}");
        }
    }

    [AvaloniaFact]
    public void CaptureSwitchIsOffUntilSavedAndRestoresAcrossLaunches()
    {
        Directory.CreateDirectory(ScreenshotDir);
        var dir = Directory.CreateTempSubdirectory("midway-capture-ui-").FullName;
        try
        {
            var data = new EmbeddedFullPackDataProvider();
            var catalog = new ActivityCatalog(data.LoadPack());
            var store = new FileUserPreferencesStore(Path.Combine(dir,"prefs.json"));
            using var http = new HttpClient();
            for (int launch = 0; launch < 2; launch++)
            {
                var journal = new MatchJournal(new MatchSettlementSource(http),dir);
                using var windows = new NoOpWindowOverlayService();
                var capture = new LiveMatchCapture(dir,journal,http,catalog,replayDirectory:()=>null,context:"fixture");
                using var vm = new MainOverlayViewModel(data,new SkiaIconCatalog(data.LoadPack().WebpAssets),windows,new NoOpGsiStateFeed(),
                    store,dir,journal,capture,catalog);
                var drawer = new OverlayDrawerWindow(vm,windows) { Width = 376, Height = 700 };
                vm.RefreshGsiReadiness(GsiConfigState.Installed, true);
                try
                {
                    drawer.Show();
                    vm.SwitchSectionCommand.Execute("Options");
                    var page = drawer.FindControl<OverlayOptionsView>("OptionsPane")!;
                    void Click(Control c)
                    {
                        c.BringIntoView(); Dispatcher.UIThread.RunJobs(); drawer.UpdateLayout();
                        var p = c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),drawer)!.Value;
                        drawer.MouseDown(p,MouseButton.Left); drawer.MouseUp(p,MouseButton.Left); Dispatcher.UIThread.RunJobs();
                    }
                    Click(page.FindControl<Button>("CaptureOptionsButton")!);
                    var toggle = page.FindControl<ToggleSwitch>("AutoCaptureSwitch")!;
                    Assert.True(toggle.IsEffectivelyVisible); Assert.Equal(launch==1,toggle.IsChecked);
                    if (launch==0) RenderAndSave(drawer,Path.Combine(ScreenshotDir,"capture-options-default.png"));
                    Click(toggle);
                    var replay = page.FindControl<ToggleSwitch>("ReplayVerifySwitch")!;
                    Assert.Equal(launch==1,replay.IsChecked);
                    Click(replay);
                    Assert.Equal(launch==1,store.Load().VerifyReplaySettlement);
                    Assert.Equal(launch==0,vm.Options.AutoCaptureGameCache);
                    Assert.Equal(launch==1,store.Load().AutoCaptureGameCache);
                    Assert.Equal(launch==1,Directory.Exists(capture.DirectoryPath));
                    Click(page.FindControl<Button>("SaveButton")!);
                    Assert.Equal(launch==0,store.Load().AutoCaptureGameCache);
                    Assert.Equal(launch==0,store.Load().VerifyReplaySettlement);
                    Assert.False(store.Load().AutoLookupReports);
                    if (launch==0)
                    {
                        Assert.Contains("等待比赛",capture.Status);
                        RenderAndSave(drawer,Path.Combine(ScreenshotDir,"capture-options-waiting.png"));
                    }
                    else Assert.Contains("已关闭",capture.Status);
                }
                finally { drawer.Close(); }
            }
        }
        finally { Directory.Delete(dir,true); }
    }

    internal static void RenderAndSave(Avalonia.Controls.Window window, string outputPath)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(count: 2);
        Dispatcher.UIThread.RunJobs();

        using WriteableBitmap? frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(outputPath);
    }

    [AvaloniaFact]
    public void HeroPickerWrapsAtDifferentWidthsWithoutChangingTheReferenceOrder()
    {
        Directory.CreateDirectory(ScreenshotDir);
        var (vm, service, _) = CreateSut();
        using (vm)
        {
            var drawer = new OverlayDrawerWindow(vm, service);
            drawer.Show();
            vm.ToggleHeroPickerCommand.Execute(null);
            int Measure(int width, string file)
            {
                drawer.Width = width;
                RenderAndSave(drawer, Path.Combine(ScreenshotDir, file));
                var list = drawer.FindControl<ItemsControl>("HeroChoices")!;
                var cards = list.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.DataContext is HeroOptionViewModel)
                    .Select(b => (Hero: (HeroOptionViewModel)b.DataContext!, At: b.TranslatePoint(default, list)!.Value))
                    .OrderBy(c => c.At.Y).ThenBy(c => c.At.X).ToArray();
                Assert.Equal(31, cards.Length);
                Assert.Equal(vm.FilteredHeroes, cards.Select(c => c.Hero));
                var names = list.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.DataContext is HeroOptionViewModel hero && t.Text == hero.Name).ToArray();
                Assert.Equal(cards.Length, names.Length);
                Assert.All(names, t => Assert.False(t.TextLayout.TextLines.Any(line => line.HasCollapsed),
                    $"{width} DIP 宽度下英雄名被截断：{t.Text}"));
                return cards.Count(c => Math.Abs(c.At.Y - cards[0].At.Y) < 1);
            }
            try
            {
                int narrow = Measure(376, "14-hero-picker-narrow.png");
                int wide = Measure(620, "15-hero-picker-wide.png");
                Assert.True(wide > narrow, $"不同窗口宽度未换行：窄窗 {narrow} 名，宽窗 {wide} 名。");
            }
            finally { drawer.Close(); }
        }
    }

    [AvaloniaFact]
    public void OptionsPageEditsLiveHintsRejectsDuplicatesAndSupportsKeyboardAndMouse()
    {
        Directory.CreateDirectory(ScreenshotDir);
        var (vm, winSvc, _) = CreateSut();
        using (vm)
        {
            var session = new OverlayWindowSession(vm, winSvc);
            var drawer = session.Drawer;
            drawer.Show();
            void Click(Control c)
            {
                c.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                drawer.UpdateLayout();
                var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), drawer)!.Value;
                drawer.MouseDown(p, MouseButton.Left);
                drawer.MouseUp(p, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }
            vm.SwitchSectionCommand.Execute("Bonus");
            Click(drawer.FindControl<Button>("OptionsTabButton")!);
            Assert.True(vm.IsOptionsTab);
            var page = drawer.FindControl<OverlayOptionsView>("OptionsPane")!;
            T Editor<T>(string id, string name) where T : Control => page.GetVisualDescendants().OfType<T>()
                .Single(c => c.Name == name && c.DataContext is ShortcutBindingViewModel binding && binding.Id == id);
            var drawerKey = Editor<ComboBox>("Drawer", "KeyBox");
            var hudKey = Editor<ComboBox>("Hud", "KeyBox");
            var save = page.FindControl<Button>("SaveButton")!;
            Assert.Equal("[", drawerKey.SelectedItem);
            Assert.Equal("]", hudKey.SelectedItem);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "08-options-default.png"));

            var record = Editor<Button>("Drawer", "RecordButton");
            Click(record);
            Assert.True(vm.Options.IsRecording);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "13-shortcut-recording.png"));
            Assert.Contains(drawer.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Esc 取消录制" && t.IsEffectivelyVisible);
            drawer.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
            Assert.True(vm.Options.IsRecording);
            drawer.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Assert.True(vm.Options.IsRecording);
            Assert.Contains("请使用", vm.Options.Feedback);
            drawer.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            drawer.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(vm.Options.IsRecording);
            Assert.True(vm.IsOptionsTab);
            Click(record);
            Assert.True(drawer.CaptureRegisteredShortcut(vm.Shortcuts.Hud, drawerIsForeground: true));
            Assert.Equal("]", vm.Options.DrawerKey);
            Assert.True(vm.IsClickThroughLocked);
            Assert.True(drawer.IsVisible);
            vm.Options.RestoreDefaultsCommand.Execute(null);
            Click(record);
            drawer.KeyPress(Key.OemOpenBrackets, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.BracketLeft, null);
            drawer.KeyRelease(Key.OemOpenBrackets, RawInputModifiers.None, PhysicalKey.BracketLeft, null);
            Assert.Equal(("Ctrl+Shift", "["), (vm.Options.DrawerModifier, vm.Options.DrawerKey));
            Assert.Equal(OverlayShortcuts.Default, vm.Shortcuts);
            vm.Options.RestoreDefaultsCommand.Execute(null);
            Click(record);
            hudKey.Focus();
            Assert.False(vm.Options.IsRecording);

            Click(hudKey);
            Assert.True(hudKey.IsDropDownOpen);
            drawer.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            drawer.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(hudKey.IsDropDownOpen);
            Assert.True(vm.IsOptionsTab);
            hudKey.Focus();
            drawer.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            drawer.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Assert.Equal("[", vm.Options.HudKey);
            Assert.False(vm.Options.SaveCommand.CanExecute(null));
            Assert.False(save.IsEffectivelyEnabled);
            Assert.Contains("不能使用同一组", vm.Options.Feedback);
            hudKey.SelectedItem = "PageDown";
            Editor<ComboBox>("Hud", "ModifierBox").SelectedItem = "Ctrl+Alt+Shift";
            Editor<ComboBox>("Drawer", "ModifierBox").SelectedItem = "Ctrl";
            drawerKey.SelectedItem = "F8";
            Click(page.FindControl<CheckBox>("SlashSearchBox")!);
            Click(page.FindControl<Button>("WindowSettingsButton")!);
            Assert.True(vm.Options.IsWindows);
            vm.RefreshGsiReadiness(GsiConfigState.Installed, true);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "11-window-options.png"));
            Click(page.FindControl<Button>("DockLeftButton")!);
            Click(save);
            Assert.Equal(new OverlayShortcuts(new("Ctrl", "F8"), new("Ctrl+Alt+Shift", "PageDown"), false), vm.Shortcuts);
            Assert.Equal(OverlayAnchorSide.TopLeft, vm.AnchorSide);
            Assert.Contains("Ctrl+F8", vm.DrawerTooltip);
            Assert.Contains("Ctrl+Alt+Shift+PageDown", vm.HudTooltip);
            Assert.Contains("Ctrl+Alt+Shift+PageDown", vm.PinnedHud.LockStatusText);
            Assert.Contains(drawer.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Ctrl+F8 抽屉" && t.IsEffectivelyVisible);
            Assert.DoesNotContain(drawer.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "/ 搜索" && t.IsEffectivelyVisible);

            drawer.Width = 376; drawer.Height = 520;
            vm.Options.SelectSectionCommand.Execute("Keys");
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "09-options-compact.png"));
            drawerKey.Focus();
            drawer.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            drawer.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.True(vm.IsBonusTab);
            drawer.KeyPress(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
            drawer.KeyRelease(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
            Assert.True(vm.IsBonusTab);
            vm.SwitchSectionCommand.Execute("Options");
            Assert.Equal("F8", drawerKey.SelectedItem);
            Click(page.FindControl<Button>("AppearanceButton")!);
            Assert.True(vm.Options.IsAppearance);
            vm.Options.ThemeName = "奥术紫"; vm.Options.DrawerOpacity = 75; vm.Options.HudOpacity = 60;
            vm.Options.SharpCorners = true;
            vm.Options.AutoDrawerHeight = false;
            vm.Options.DrawerWidth = "376"; vm.Options.DrawerHeight = "520";
            vm.Options.SaveCommand.Execute(null);
            RenderAndSave(drawer, Path.Combine(ScreenshotDir, "12-appearance-options.png"));
            vm.Options.RestoreDefaultsCommand.Execute(null);
            vm.Options.SaveCommand.Execute(null);
            vm.LeaveOptions();
            Assert.True(vm.IsBonusTab);
            drawer.KeyPress(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
            drawer.KeyRelease(Key.OemQuestion, RawInputModifiers.None, PhysicalKey.Slash, "/");
            Assert.True(vm.IsShopTab);
            drawer.Close();
        }
    }
}
