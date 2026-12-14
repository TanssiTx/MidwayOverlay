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

public sealed class HudGroupsAndWindowControlsTests
{
    private static void Layout(Window w)
    {
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        Dispatcher.UIThread.RunJobs();
    }

    private static Point Center(Window w, Control c) =>
        c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;

    internal static void Click(Window w, Control c)
    {
        c.BringIntoView(); Layout(w);
        var p = Center(w, c);
        w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left);
        Layout(w);
    }

    private static void Drag(PinnedHudWindow w, string key, PixelPoint destination, bool cancel = false)
    {
        var card = w.GetVisualDescendants().OfType<Border>().Single(c => c.Classes.Contains("hud-entry") &&
            (c.DataContext is PinnedRecipeItemViewModel r && r.Key == key || c.DataContext is PinnedBonusTipViewModel b && b.Key == key));
        card.BringIntoView(); Layout(w);
        var from = card.TranslatePoint(new Point(12, 12), w)!.Value;
        w.MouseDown(from, MouseButton.Left);
        var to = (destination - w.Position).ToPoint(w.RenderScaling);
        w.MouseMove(to);
        if (cancel) w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        w.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void DragSplitsAndMergesWindowsAndCloseOnlyUnpinsItsGroup()
    {
        var pack = new EmbeddedFullPackDataProvider();
        var prefs = new InMemoryPreferencesStore();
        using var platform = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(pack, new SkiaIconCatalog(pack.LoadPack().WebpAssets), platform, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm, platform);
        var drawer = session.Drawer;
        try
        {
            drawer.Show();
            var cards = vm.FilteredEquipment.Where(e => e.Entry.Recipe is not null).Take(5).ToArray();
            foreach (var card in cards) vm.TogglePinEquipment(card);
            var bonus = vm.BonusRounds[0];
            vm.TogglePinBonusRound(bonus);
            var first = session.Hud;
            Assert.Equal(5, first.ViewModel.PinnedRecipes.Count);
            Layout(first);
            Assert.False(first.FindControl<Button>("CloseHudGroupButton")!.IsEffectivelyVisible);
            platform.RaiseTogglePassThroughForTest();
            Layout(first);
            var outside = first.Position + new PixelPoint(380, 45);
            Drag(first, cards[0].Key, outside, cancel: true);
            Assert.Single(session.HudWindows);
            Drag(first, cards[0].Key, outside);
            Assert.Equal(2, session.HudWindows.Count);
            var second = session.HudWindows.Single(w => w != first);
            Layout(second);
            Assert.Equal(cards[0].Key, Assert.Single(second.ViewModel.PinnedRecipes).Key);
            var inside = second.Position + new PixelPoint(30, 30);
            string drag = "未收到松手事件";
            first.EntryDropped += (_, key, p, _) => drag = $"{key} 松手于 {p}";
            Drag(first, bonus.Key, inside);
            Assert.True(second.ViewModel.PinnedBonus?.Key == bonus.Key,
                $"{drag}；目标 {inside}，窗口 {first.Position}/{first.ClientSize}、{second.Position}/{second.ClientSize}，共 {session.HudWindows.Count} 组");
            Layout(second);
            using (var frame = second.CaptureRenderedFrame())
            {
                Assert.NotNull(frame);
                var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts/screenshots"));
                Directory.CreateDirectory(directory);
                frame.Save(Path.Combine(directory, "hud-detached-unlocked.png"));
            }
            Drag(second, cards[0].Key, inside);
            Assert.Equal(2, session.HudWindows.Count);

            Click(drawer, drawer.FindControl<Button>("HudVisibilityButton")!);
            Assert.False(first.IsVisible || second.IsVisible);
            vm.ToggleComponentOwnedManual(cards[0].Components[0].Key);
            platform.RaiseGameWindowChangedForTest(new(false, default));
            platform.RaiseGameWindowChangedForTest(new(true, new(0, 0, 1920, 1080)));
            Assert.False(first.IsVisible || second.IsVisible);
            platform.RaiseToggleHudVisibilityForTest();
            Assert.True(first.IsVisible && second.IsVisible);
            Assert.True(drawer.IsVisible);
            Assert.Equal(2, prefs.Load().HudGroups!.Count);
            var saved = prefs.Load();
            using var restart = new MainOverlayViewModel(pack, new SkiaIconCatalog(pack.LoadPack().WebpAssets), new NoOpWindowOverlayService(),
                new NoOpGsiStateFeed(), prefs);
            Assert.Equal(2, restart.HudGroups.Count);
            Assert.Equal(cards[0].Key, Assert.Single(restart.HudGroups[1].PinnedRecipes).Key);
            Assert.Equal(second.ViewModel.Position, restart.HudGroups[1].Position);
            Assert.Equal(saved.PinnedBonusRoundKey, restart.HudGroups[1].BonusKey);

            // 移回一件，关闭剩下只有口诀的窗口时，五件装备都应保留。
            Drag(second, cards[0].Key, first.Position + new PixelPoint(40, 36));
            Assert.Equal(5, first.ViewModel.PinnedRecipes.Count);
            Click(second, second.FindControl<Button>("CloseHudGroupButton")!);
            Assert.Same(first, Assert.Single(session.HudWindows));
            Assert.False(bonus.IsPinned);
            Assert.All(cards, c => Assert.True(c.IsPinned));
            Assert.Null(prefs.Load().PinnedBonusRoundKey);
            Click(first, first.FindControl<Button>("CloseHudGroupButton")!);
            Assert.False(first.IsVisible);
            Assert.Empty(prefs.Load().PinnedEquipmentKeys);
            Assert.All(cards, c => Assert.False(c.IsPinned));
        }
        finally { drawer.Close(); }
    }

    [AvaloniaFact]
    public void LegacyPinsAndChosenKeysSurviveFileMigrationAndRestart()
    {
        var directory = Directory.CreateTempSubdirectory("midway-hud-groups-");
        try
        {
            string path = Path.Combine(directory.FullName, "prefs.json");
            File.WriteAllText(path, """
                {"anchorSide":1,"isClickThroughLocked":false,"craftedAntiqueKeys":[],
                 "pinnedEquipmentKeys":["item_black_king_bar","item_blink","item_dc_trident","item_boots"],
                 "pinnedHudX":170,"pinnedHudY":220,
                 "shortcuts":{"drawer":{"modifier":"Alt+Shift","key":"P"},"hud":{"modifier":"Alt","key":"]"}}}
                """);
            var pack = new EmbeddedFullPackDataProvider();
            var store = new FileUserPreferencesStore(path);
            using var windows = new NoOpWindowOverlayService();
            MainOverlayViewModel Load() => new(pack, new SkiaIconCatalog(pack.LoadPack().WebpAssets), windows, new NoOpGsiStateFeed(), store);
            using var vm = Load();
            Assert.True(vm.IsTopmost);
            Assert.Equal(4, vm.PinnedHud.PinnedRecipes.Count);
            Assert.Equal(new PixelPoint(170, 220), vm.SavedHudPosition);
            Assert.Equal("Alt+Shift+P", vm.Shortcuts.Drawer.ToString());
            Assert.NotEqual(vm.Shortcuts.Drawer, vm.Shortcuts.EffectiveTopmost);
            vm.MoveHudEntry(vm.PinnedHud, "item_blink", null, new(580, 200));
            vm.ToggleTopmostCommand.Execute(null);
            using var restarted = Load();
            Assert.False(restarted.IsTopmost);
            Assert.Equal(2, restarted.HudGroups.Count);
            Assert.Equal(3, restarted.PinnedHud.PinnedRecipes.Count);
            Assert.Equal("item_blink", Assert.Single(restarted.HudGroups[1].PinnedRecipes).Key);
            Assert.Equal(new PixelPoint(580, 200), restarted.HudGroups[1].Position);
            Assert.Equal(vm.Shortcuts, restarted.Shortcuts);
            Assert.Equal(4, store.Load().PinnedEquipmentKeys.Count);
        }
        finally { directory.Delete(true); }
    }

    [AvaloniaFact]
    public void FollowModeWithoutGameAllowsDesktopHotkeysAndKeepsManualVisibility()
    {
        var pack = new EmbeddedFullPackDataProvider();
        using var platform = new NoOpWindowOverlayService();
        var prefs = new InMemoryPreferencesStore();
        using var vm = new MainOverlayViewModel(pack, new SkiaIconCatalog(pack.LoadPack().WebpAssets), platform, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm, platform);
        var w = session.Drawer;
        try
        {
            w.Show();
            vm.TogglePinBonusRound(vm.BonusRounds[0]);
            platform.RaiseGameWindowChangedForTest(Contracts.GameWindowBoundsEventArgs.NoGame);
            Assert.True(w.IsVisible && session.Hud.IsVisible);
            w.WindowState = WindowState.Minimized;
            platform.RaiseToggleDrawerForTest();
            Assert.True(w.IsVisible && w.WindowState == WindowState.Normal);
            platform.RaiseToggleDrawerForTest();
            platform.RaiseToggleHudVisibilityForTest();
            platform.RaiseGameWindowChangedForTest(new(true, default));
            platform.RaiseGameWindowChangedForTest(new(false, default));
            platform.RaiseGameWindowChangedForTest(Contracts.GameWindowBoundsEventArgs.NoGame);
            Assert.False(w.IsVisible || session.Hud.IsVisible || prefs.Load().NormalWindow);
            platform.RaiseToggleDrawerForTest();
            Assert.True(w.IsVisible);
            Assert.False(session.Hud.IsVisible);
            platform.RaiseGameWindowChangedForTest(new(false, default));
            Assert.False(w.IsVisible);
            platform.RaiseGameWindowChangedForTest(new(true, default));
            Assert.True(w.IsVisible);
        }
        finally { w.Close(); }
    }

    [AvaloniaFact]
    public void HeaderStaysInEverySectionAndGlobalBindingsCanBeEditedWithoutFiring()
    {
        var pack = new EmbeddedFullPackDataProvider();
        var prefs = new InMemoryPreferencesStore();
        using var platform = new NoOpWindowOverlayService();
        using var vm = new MainOverlayViewModel(pack, new SkiaIconCatalog(pack.LoadPack().WebpAssets), platform, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm, platform);
        var w = session.Drawer;
        try
        {
            w.Show();
            var hero = w.FindControl<Border>("HeroSelectionBar")!;
            foreach (var wide in new[] { false, true })
            {
                if (wide) vm.ToggleWideMode();
                foreach (var page in new[] { "Shop", "Bonus", "Stages", "Reports", "Build", "Options", "Codex" })
                {
                    vm.SwitchSectionCommand.Execute(page); Layout(w);
                    Assert.True(hero.IsEffectivelyVisible);
                    vm.ToggleHeroPickerCommand.Execute(null);
                    w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    Assert.False(vm.IsHeroPickerOpen);
                    Assert.Equal(page, vm.ActiveSection.ToString());
                }
            }
            var maximize = w.FindControl<Button>("WideMaximizeButton")!;
            Assert.DoesNotContain(maximize.GetVisualDescendants().OfType<TextBlock>(), t => !string.IsNullOrEmpty(t.Text));
            Click(w, w.FindControl<Button>("TopmostButton")!);
            Assert.False(w.Topmost || session.Hud.Topmost || prefs.Load().IsTopmost);
            platform.RaiseToggleTopmostForTest();
            Assert.True(w.Topmost && session.Hud.Topmost && prefs.Load().IsTopmost);
            vm.SwitchSectionCommand.Execute("Options"); Layout(w);
            vm.Options.RecordCommand.Execute("FullScreen");
            w.KeyPress(Key.F7, RawInputModifiers.None, PhysicalKey.F7, null);
            Assert.False(vm.IsFullScreen || vm.Options.IsRecording);
            vm.Options.SaveCommand.Execute(null);
            Assert.Equal("F7", prefs.Load().Shortcuts!.EffectiveFullScreen.ToString());
            w.KeyPress(Key.F11, RawInputModifiers.None, PhysicalKey.F11, null);
            Assert.False(vm.IsFullScreen);
            w.KeyPress(Key.F7, RawInputModifiers.None, PhysicalKey.F7, null);
            Assert.True(vm.IsFullScreen);
            vm.ToggleFullScreen();
            vm.Options.RecordCommand.Execute("Topmost");
            Assert.True(w.CaptureRegisteredShortcut(vm.Shortcuts.EffectiveHudVisibility, true));
            Assert.False(vm.Options.CanSave);
            Assert.Contains("不能使用同一组", vm.Options.Feedback);
            vm.Options.RecordCommand.Execute("Topmost");
            w.KeyPress(Key.T, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.T, null);
            vm.Options.RecordCommand.Execute("HudVisibility");
            w.KeyPress(Key.H, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.H, null);
            vm.Options.SaveCommand.Execute(null);
            Assert.Equal("Ctrl+Shift+T", prefs.Load().Shortcuts!.EffectiveTopmost.ToString());
            Assert.Equal("Ctrl+Shift+H", prefs.Load().Shortcuts!.EffectiveHudVisibility.ToString());
            Click(w,w.FindControl<Button>("WindowModeButton")!);
            Assert.True(prefs.Load().NormalWindow);
            platform.RaiseGameWindowChangedForTest(new(false,default)); Assert.True(w.IsVisible);
            platform.RaiseToggleDrawerForTest(); Assert.False(w.IsVisible);
            platform.RaiseToggleDrawerForTest(); Assert.True(w.IsVisible);
            platform.RaiseGameWindowChangedForTest(new(true,default));
            platform.RaiseGameWindowChangedForTest(new(false,default)); Assert.True(w.IsVisible);
            Click(w,w.FindControl<Button>("WindowModeButton")!); Assert.False(w.IsVisible);
        }
        finally { w.Close(); }
    }
}
