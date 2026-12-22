using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.Win32Smoke;

// 仅操作本测试进程的两个真实 HWND。检查系统命中测试，不生成键盘或鼠标输入。
internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args is ["--test-reopen",var scope])
        {
            using var other=DesktopLaunch.Enter(scope);
            return other is null?0:3;
        }
        bool maximizeOnly = args.Contains("--maximize-only", StringComparer.OrdinalIgnoreCase);
        if (args.Contains("--background-layers"))
        {
            // STA 启动前就必须绑定独立桌面。直接运行时拒绝在用户桌面显示测试窗。
            Check(OnLayerTestDesktop(), "窗口层级测试只能在独立测试桌面运行。");
            AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().SetupWithoutStarting();
            CheckBackgroundLayers(nint.Parse(args[Array.IndexOf(args,"--background-layers")+1]));
            return 0;
        }
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().SetupWithoutStarting();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var check = maximizeOnly ? RunMaximizeOnlyAsync(deadline) : CheckWindows(deadline);
        Dispatcher.UIThread.MainLoop(deadline.Token);
        if (!check.IsCompleted) throw new TimeoutException("桌面检查未能在 30 秒内结束。");
        check.GetAwaiter().GetResult();
        return 0;
    }

    private static async Task RunMaximizeOnlyAsync(CancellationTokenSource done)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        try { await CheckWideMaximizeAndF11Async(); }
        finally { Dispatcher.UIThread.Post(done.Cancel, DispatcherPriority.Background); }
    }

    private static async Task CheckWindows(CancellationTokenSource done)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var provider = new EmbeddedFullPackDataProvider();
        using var windows = new Win32WindowOverlayService();
        using var vm = new MainOverlayViewModel(provider, new SkiaIconCatalog(provider.LoadPack().WebpAssets),
            windows, new NoOpGsiStateFeed(), new InMemoryPreferencesStore());
        var drawer = new OverlayDrawerWindow(vm, windows) { WindowStartupLocation = WindowStartupLocation.Manual };
        var hud = new PinnedHudWindow(vm.PinnedHud, windows);
        var notices = new List<string>();
        windows.Notice += notices.Add;
        string bindingNotice = "";
        windows.ShortcutNoticeChanged += text => bindingNotice = text;
        windows.CaptureRegisteredShortcut = drawer.CaptureRegisteredShortcut;
        windows.ToggleDrawerRequested += (_, _) => { if (drawer.IsVisible) drawer.Hide(); else drawer.Show(); };
        try
        {
            windows.Connect(drawer);
            Check(notices.Count == 0, string.Join(" ", notices));
            Check(bindingNotice.Length == 0, bindingNotice);
            drawer.Position = drawer.Screens.Primary!.WorkingArea.Position + new PixelPoint(80, 80);
            drawer.Show();
            Check(vm.SelectedHero is null && vm.SelectedEquipment is null, "启动时不应预选英雄或装备");
            vm.SelectHero("祈求者");
            vm.TogglePinEquipment(vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar"));
            hud.Position = drawer.Position + new PixelPoint(48, 48);
            hud.Show();
            await Task.Delay(250);
            var d = drawer.TryGetPlatformHandle()!.Handle;
            var h = hud.TryGetPlatformHandle()!.Handle;
            var probe = hud.PointToScreen(new Point(30, 18));
            nint Hit() => GetAncestor(WindowFromPoint(new Point32(probe.X, probe.Y)), 2);
            const uint locked = 0x080800A0;
            Check(((uint)GetWindowLongPtrW(h, -20) & locked) == locked, "锁定样式不完整");
            Check(Hit() == d, "锁定的 HUD 没有穿透到下层抽屉");
            Console.WriteLine("HUD_LOCKED_HIT_UNDERLYING_OK");
            var defaults = OverlayShortcuts.Default;
            nint TestEdge(Window w, nint hwnd, double x, double y)
            {
                var pt = w.PointToScreen(new Point(x, y));
                return SendMessageW(hwnd, 0x84, 0, (nint)((pt.X & 0xffff) | (pt.Y << 16)));
            }
            Check(TestEdge(drawer, d, drawer.ClientSize.Width - 6, drawer.ClientSize.Height - 6) == 17, "抽屉右下角未响应原生缩放");
            Check(TestEdge(drawer, d, 5, drawer.ClientSize.Height / 2) == 10, "抽屉左边缘未响应原生缩放");
            Check(TestEdge(hud, h, hud.ClientSize.Width - 5, hud.ClientSize.Height - 5) != 17, "锁定挂件不应有缩放热区");
            CheckOccupied(h, 151, 1, 0xDB);
            CheckOccupied(h, 152, 1, 0xDD);
            SendHotkey(d, defaults.Hud);
            await Task.Delay(100);
            Check(hud.IsHitTestVisible && Hit() == h, $"{defaults.Hud} 消息未使 HUD 可交互");
            Check(TestEdge(hud, h, hud.ClientSize.Width - 5, hud.ClientSize.Height - 5) == 17, "解锁挂件的缩放角不可用");
            CheckNativeResize(hud, h);
            Check(hud.SizeToContent == SizeToContent.Manual, "拖动挂件底角未退出自动高度");
            SendMessageW(h, 0x0231, 0, 0);
            Check(windows.IsMovingHud(h), "未识别拖动开始");
            hud.Position += new PixelPoint(2, 2);
            SendMessageW(h, 0x0232, 0, 0);
            Check(!windows.IsMovingHud(h) && vm.SavedHudPosition == hud.Position, "拖动结束未保存坐标");
            SendHotkey(d, defaults.Hud);
            Check(!hud.IsHitTestVisible && Hit() == d, "再次锁定未恢复穿透");
            Console.WriteLine("HUD_UNLOCK_MOVE_RELOCK_OK");
            SendHotkey(d, defaults.Drawer);
            Check(!drawer.IsVisible, $"{defaults.Drawer} 消息未收起抽屉");
            SendHotkey(d, defaults.Drawer);
            Check(drawer.IsVisible, "隐藏窗口未收到呼出消息");
            CheckNativeResize(drawer, d);
            drawer.SetGameWindowPresent(true);
            Check(SendMessageW(d, 0x0021, 0, 0) == 3, "随游戏点击未保留焦点");
            windows.SetNoActivate(d, false);
            Check(((uint)GetWindowLongPtrW(d, -20) & 0x08000000) == 0, "搜索不能激活输入");
            windows.SetNoActivate(d, true);
            Console.WriteLine("DRAWER_HOTKEY_FOCUS_FLAGS_OK");

            vm.SwitchSectionCommand.Execute("Options");
            var options = vm.Options;
            options.RecordCommand.Execute("Drawer");
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var focused = GetForegroundWindow() == d;
            SendHotkey(d, defaults.Hud);
            Check(!options.IsRecording && options.DrawerKey == (focused ? "]" : "[") && !hud.IsHitTestVisible,
                "已注册组合未按前台状态完成录制/取消，或误触挂件开关");
            if (!focused) options.DrawerKey = "]"; // 无前台权限的自动测试仍验证下拉方式交换键位。
            options.RecordCommand.Execute("Hud");
            focused = GetForegroundWindow() == d;
            SendHotkey(d, defaults.Drawer);
            Check(!options.IsRecording && options.HudKey == (focused ? "[" : "]") && drawer.IsVisible, "录入已注册组合时误收起抽屉");
            if (!focused) options.HudKey = "[";
            Console.WriteLine(focused ? "REGISTERED_CHORD_CAPTURE_OK" : "BACKGROUND_CAPTURE_CANCEL_OK");
            options.SaveCommand.Execute(null);
            Check(!options.IsError && vm.Shortcuts.Drawer == defaults.Hud, "两个已注册组合未能交换");
            SendHotkey(d, defaults.Hud);
            Check(!drawer.IsVisible && !hud.IsHitTestVisible, "交换后仍触发了旧操作");
            SendHotkey(d, defaults.Hud);
            options.DrawerModifier = "Ctrl";
            options.DrawerKey = "F8";
            options.SaveCommand.Execute(null);
            var live = vm.Shortcuts;
            Check(!options.IsError && live.Drawer.ToString() == "Ctrl+F8", "新键未保存");
            CheckOccupied(h, 153, 2, 0x77);
            CheckFree(h, 154, 1, 0xDD);
            SendHotkey(d, defaults.Hud);
            Check(drawer.IsVisible, "已释放的旧组合仍能触发");
            SendHotkey(d, live.Drawer);
            Check(!drawer.IsVisible, "重绑后未触发新组合");
            SendHotkey(d, live.Drawer);

            // 第二个新组合被其他窗口占用时，第一个临时注册必须释放，两个原键均须保留。
            Check(RegisterHotKey(h, 155, 0x4003, 0x79) != 0, "无法为冲突测试保留 Ctrl+Alt+F10");
            try
            {
                options.DrawerKey = "F9";
                options.HudModifier = "Ctrl+Alt";
                options.HudKey = "F10";
                options.SaveCommand.Execute(null);
                Check(options.IsError && options.Feedback.Contains("Ctrl+Alt+F10") && vm.Shortcuts == live, "未保留原键位");
                CheckFree(h, 154, 2, 0x78);
                CheckOccupied(h, 153, 2, 0x77);
                CheckOccupied(h, 152, 1, 0xDB);
            }
            finally { UnregisterHotKey(h, 155); }
            try
            {
                windows.TrySetShortcuts(live with { Drawer = new("Ctrl", "F9") }, () => throw new IOException("fixture"));
                throw new InvalidOperationException("保存失败未传回调用者");
            }
            catch (IOException) { }
            CheckFree(h, 154, 2, 0x78);
            CheckOccupied(h, 153, 2, 0x77);
            options.RestoreDefaultsCommand.Execute(null);
            options.SaveCommand.Execute(null);
            Check(!options.IsError && vm.Shortcuts == defaults, "未恢复默认键");
            CheckFree(h, 153, 2, 0x77);
            Console.WriteLine("HOTKEY_SWAP_REBIND_ROLLBACK_OK");
            windows.Dispose();
            Check(RegisterHotKey(h, 151, 0x4001, 0xDB) != 0, "抽屉快捷键未释放");
            try
            {
                CheckFree(h, 152, 1, 0xDD);
                using var conflict = new Win32WindowOverlayService();
                conflict.ShortcutNoticeChanged += text => bindingNotice = text;
                conflict.Connect(drawer);
                Check(bindingNotice.Contains(defaults.Drawer.ToString()), "启动时未说明哪个热键冲突");
                Check(conflict.TrySetShortcuts(live with { Hud = defaults.Hud }) is null && bindingNotice.Length == 0,
                    "纠正启动冲突后仍有旧提示");
            }
            finally { UnregisterHotKey(h, 151); }
            Console.WriteLine("HOTKEY_RELEASE_CONFLICT_OK");
            windows.Dispose();
            hud.Close();
            drawer.Close();
            await CheckWideMaximizeAndF11Async();
        }
        finally
        {
            windows.Dispose();
            hud.Close(); drawer.Close();
            // 延后结束消息循环，确保异步检查的异常或结果已传给入口。
            Dispatcher.UIThread.Post(done.Cancel, DispatcherPriority.Background);
        }
    }

    private static async Task CheckWideMaximizeAndF11Async()
    {
        var provider = new EmbeddedFullPackDataProvider();
        using var windows = new Win32WindowOverlayService();
        var prefs = new InMemoryPreferencesStore();
        prefs.Save(UserOverlayPrefs.Default with
        {
            NormalWindow = true,
            Shortcuts = new OverlayShortcuts(new("Ctrl+Alt+Shift", "F7"), new("Ctrl+Alt+Shift", "F8"), true, new("Ctrl+Alt+Shift", "F9"), ShopShelfScan: new("Ctrl+Alt+Shift", "J")),
        });
        using var vm = new MainOverlayViewModel(provider, new SkiaIconCatalog(provider.LoadPack().WebpAssets),
            windows, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm, windows);
        var drawer = session.Drawer;
        var hud = session.Hud;
        drawer.WindowStartupLocation = WindowStartupLocation.Manual;
        try
        {
            windows.Connect(drawer);
            var screen = drawer.Screens.Primary!;
            double expectedCompactH = OverlayWindowSizes.ResolveDrawerHeight(0, screen.WorkingArea.Height, screen.Scaling);
            Check(Math.Abs(drawer.Height - expectedCompactH) <= 1.0,
                $"紧凑默认高度未按工作区 3/4 计算：期望 {expectedCompactH}，实际 {drawer.Height}");
            drawer.Position = screen.WorkingArea.Position + new PixelPoint(80, 80);
            drawer.Show();
            await Task.Delay(180);
            var d = drawer.TryGetPlatformHandle()!.Handle;
            var normalPosition = drawer.Position;
            SendHotkey(d,vm.Shortcuts.Drawer);
            Check(!drawer.IsVisible,"常显模式的显隐快捷键未隐藏窗口");
            SendHotkey(d,vm.Shortcuts.Drawer);
            Check(drawer.IsVisible && drawer.Position == normalPosition,"常显模式未在原位置重新显示窗口");
            Check(Math.Abs(drawer.ClientSize.Height - expectedCompactH) <= 2.0,
                $"紧凑实窗高度与工作区 3/4 偏差过大：期望 {expectedCompactH}，实际 {drawer.ClientSize.Height}");

            // 1. 窄版下 F11 必须处于未占用状态，不干扰其他程序。
            CheckFree(d, 161, 0, 0x7A);

            // 最大化只使用当前屏幕工作区；独立的全屏键使用整个屏幕。
            vm.ToggleWideMode();
            await Task.Delay(180);
            Check(vm.IsWideMode, "未切入宽版模式");
            Check(GetWindowRect(d, out var beforeMax) != 0, "无法读取宽版还原尺寸");

            // 仅在本程序取得前台时验证系统键位占用。
            windows.SetNoActivate(d, false);
            drawer.Activate();
            await Task.Delay(120);
            bool ownForeground = GetForegroundWindow() == d;
            if (ownForeground) CheckOccupied(d, 162, 0, 0x7A);
            vm.ToggleWideMaximizeCommand.Execute(null);
            await Task.Delay(220);
            Check(vm.IsWideMaximized, "宽版最大化状态未激活");
            Check(GetWindowRect(d, out var maxRect) != 0, "无法读取最大化后的物理外框");
            var expected = screen.WorkingArea;
            int maxW = maxRect.Right - maxRect.Left;
            int maxH = maxRect.Bottom - maxRect.Top;
            Console.WriteLine($"WIDE_MAXIMIZE_METRICS screenBounds={screen.Bounds} workArea={expected} scale={screen.Scaling} actual=({maxRect.Left},{maxRect.Top},{maxW}x{maxH}) client={drawer.ClientSize}");
            Check(maxRect.Left == expected.X && maxRect.Top == expected.Y && maxW == expected.Width && maxH == expected.Height,
                $"最大化外框未撑满工作区：期望 {expected}，实际 ({maxRect.Left},{maxRect.Top},{maxW},{maxH})");

            if (ownForeground) SendHotkey(d, vm.Shortcuts.EffectiveFullScreen);
            else vm.ToggleFullScreen();
            await Task.Delay(150);
            Check(vm.IsFullScreen && GetWindowRect(d, out var full) != 0 && full.Left == screen.Bounds.X &&
                full.Top == screen.Bounds.Y && full.Right == screen.Bounds.Right && full.Bottom == screen.Bounds.Bottom, "全屏未覆盖整个显示器");
            vm.Options.Bindings.Single(row => row.Id == "FullScreen").Set(new("Ctrl+Shift", "F10"));
            vm.Options.SaveCommand.Execute(null);
            Check(!vm.Options.IsError && vm.Shortcuts.EffectiveFullScreen.ToString() == "Ctrl+Shift+F10", "全屏改键失败");
            CheckFree(d, 164, 0, 0x7A);
            if (ownForeground) { CheckOccupied(d, 165, 6, 0x79); SendHotkey(d, vm.Shortcuts.EffectiveFullScreen); }
            else vm.ToggleFullScreen();
            await Task.Delay(150);
            Check(!vm.IsFullScreen && vm.IsWideMaximized && GetWindowRect(d, out var back) != 0 && back.Bottom == expected.Bottom,
                "退出全屏未恢复之前的最大化工作区");
            vm.ToggleWideMaximize();
            await Task.Delay(200);
            Check(!vm.IsWideMaximized, "宽版未能还原");
            Check(GetWindowRect(d, out var restored) != 0, "无法读取还原外框");
            int restoredW = restored.Right - restored.Left;
            int restoredH = restored.Bottom - restored.Top;
            Check(restored.Left == beforeMax.Left && restored.Top == beforeMax.Top &&
                restored.Right == beforeMax.Right && restored.Bottom == beforeMax.Bottom, $"还原尺寸或位置改变：{restoredW}x{restoredH}");

            vm.ToggleWideMode();
            await Task.Delay(120);
            Check(!vm.IsWideMode, "未能切回窄版");
            CheckFree(d, 163, 0, 0x7A);
            CheckFree(d, 165, 6, 0x79);
            // 两个独立挂件必须分别拥有系统窗口、穿透、位置及关闭生命周期。
            var cards = vm.FilteredEquipment.Where(c => c.Entry.Recipe is not null).Take(4).ToArray();
            foreach (var card in cards) vm.TogglePinEquipment(card);
            vm.TogglePassThrough();
            vm.MoveHudEntry(vm.PinnedHud, cards[1].Key, null, drawer.Position + new PixelPoint(120, 80));
            var second = session.HudWindows.Single(w => w != hud);
            var h1 = hud.TryGetPlatformHandle()!.Handle;
            var h2 = second.TryGetPlatformHandle()!.Handle;
            Check(h1 != h2 && second.IsVisible && ((uint)GetWindowLongPtrW(h2, -20) & 0x20) == 0, "拆分后的挂件未独立解锁");
            var oldKeys = vm.Shortcuts;
            vm.Options.Bindings.Single(r => r.Id == "Topmost").Set(new("Ctrl+Alt+Shift", "P"));
            vm.Options.Bindings.Single(r => r.Id == "HudVisibility").Set(new("Ctrl+Alt+Shift", "H"));
            vm.Options.SaveCommand.Execute(null);
            Check(!vm.Options.IsError && vm.Shortcuts.EffectiveTopmost != oldKeys.EffectiveTopmost &&
                vm.Shortcuts.EffectiveHudVisibility != oldKeys.EffectiveHudVisibility, "置顶或显隐新键位未生效");
            CheckFree(d, 166, oldKeys.EffectiveTopmost.ModifierCode, oldKeys.EffectiveTopmost.VirtualKey);
            CheckFree(d, 167, oldKeys.EffectiveHudVisibility.ModifierCode, oldKeys.EffectiveHudVisibility.VirtualKey);
            CheckOccupied(d, 168, 7, 'P');
            CheckOccupied(d, 169, 7, 'H');
            SendHotkey(d, vm.Shortcuts.EffectiveTopmost);
            Check(new[] {d, h1, h2}.All(hwnd => ((uint)GetWindowLongPtrW(hwnd, -20) & 8) == 0), "取消置顶未应用于所有窗口");
            SendHotkey(d, vm.Shortcuts.EffectiveTopmost);
            Check(new[] {d, h1, h2}.All(hwnd => ((uint)GetWindowLongPtrW(hwnd, -20) & 8) != 0),
                $"恢复置顶失败 isTopmost={vm.IsTopmost} d=0x{(uint)GetWindowLongPtrW(d, -20):X} h1=0x{(uint)GetWindowLongPtrW(h1, -20):X} h2=0x{(uint)GetWindowLongPtrW(h2, -20):X}");
            SendHotkey(d, vm.Shortcuts.Hud);
            Check(new[] {h1, h2}.All(hwnd => ((uint)GetWindowLongPtrW(hwnd, -20) & 0x20) != 0), "锁定未应用于每个挂件");
            SendHotkey(d, vm.Shortcuts.EffectiveHudVisibility);
            Check(!hud.IsVisible && !second.IsVisible && drawer.IsVisible, "隐藏挂件影响了主窗口或遗漏了挂件");
            SendHotkey(d, vm.Shortcuts.EffectiveHudVisibility);
            Check(hud.IsVisible && second.IsVisible, "未恢复全部挂件");
            SendHotkey(d, vm.Shortcuts.Hud);
            vm.MoveHudEntry(second.ViewModel, cards[1].Key, vm.PinnedHud, default);
            Check(session.HudWindows.Count == 1 && vm.PinnedHud.PinnedRecipes.Count == 4 && GetWindowRect(h2, out _) == 0,
                "合并后空挂件未释放或有条目丢失");
            Console.WriteLine("MULTI_HUD_HWND_TOPMOST_HIDE_MERGE_OK");
            Console.WriteLine(ownForeground ? "WIDE_MAXIMIZE_AND_F11_HOTKEY_OK" : "WIDE_MAXIMIZE_NATIVE_BOUNDS_OK");
        }
        finally
        {
            windows.Dispose();
            hud.Close();
            drawer.Close();
        }
    }

    private static void CheckBackgroundLayers(nint fixtureGame)
    {
        var data = new EmbeddedFullPackDataProvider();
        // 使用测试专用组合，避免与已运行的工具箱默认键冲突。
        var baseline = new OverlayShortcuts(new("Ctrl+Alt+Shift", "F1"), new("Ctrl+Alt+Shift", "F2"),
            WideMode: new("Ctrl+Alt+Shift", "F3"), Topmost: new("Ctrl+Alt+Shift", "F4"),
            HudVisibility: new("Ctrl+Alt+Shift", "F5"), ShopShelfScan: new("Ctrl+Alt+Shift", "F6"));
        var prefs = new InMemoryPreferencesStore();
        prefs.Save(UserOverlayPrefs.Default with { Shortcuts = baseline });
        using var windows = new Win32WindowOverlayService();
        using var vm = new MainOverlayViewModel(data, new SkiaIconCatalog(data.LoadPack().WebpAssets),
            windows, new NoOpGsiStateFeed(), prefs);
        var session = new OverlayWindowSession(vm, windows);
        var drawer = session.Drawer;
        var game = new Window { Title = "测试用游戏窗口", Width = 500, Height = 400 };
        try
        {
            windows.Connect(drawer);
            windows.RefreshForeground(0);
            Check(!drawer.DesktopBehavior && !drawer.IsVisible, "启动时未识别已在后台的游戏窗口");
            game.Show();
            session.PrepareForLaunch(); drawer.Show();
            var launchHwnd=drawer.TryGetPlatformHandle()!.Handle;
            Check(drawer.IsVisible && drawer.WindowState!=WindowState.Minimized &&
                ((uint)GetWindowLongPtrW(launchHwnd,-20)&0x08000000)==0,"主动打开未显示或仍禁止激活");
            vm.Options.Updates.ShowCurrentCommand.Execute(null);
            vm.Options.Updates.DismissCommand.Execute(null);
            Check(drawer.IsVisible && !vm.Options.Updates.DialogOpen && drawer.ExplicitVisit &&
                ((uint)GetWindowLongPtrW(launchHwnd,-20)&0x08000000)==0,"确认日志后主窗口隐藏或归还了焦点");
            Check(GetActiveWindow()==launchHwnd,"确认更新日志后抽屉不是当前线程的活动窗口");
            string scope=Path.Combine(Path.GetTempPath(),"midway-launch-"+Guid.NewGuid().ToString("N"));
            using(var first=DesktopLaunch.Enter(scope)!)
            {
                bool reopened=false;
                first.Listen(()=>{session.OpenFromTray();reopened=true;});
                drawer.WindowState=WindowState.Minimized;drawer.Hide();
                var si=new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false};
                si.ArgumentList.Add("--test-reopen");si.ArgumentList.Add(scope);
                using var second=System.Diagnostics.Process.Start(si)!;
                Check(second.WaitForExit(7000) && second.ExitCode==0,"第二次启动没有转发到原进程");
                var until=DateTime.UtcNow.AddSeconds(3);
                do{Dispatcher.UIThread.RunJobs();Thread.Sleep(10);}while(!reopened && DateTime.UtcNow<until);
                Check(reopened && drawer.IsVisible && drawer.WindowState!=WindowState.Minimized,"未恢复隐藏/最小化的原窗口");
                Check(GetActiveWindow()==launchHwnd,"再次打开后没有激活原窗口");
            }
            Console.WriteLine("EXPLICIT_LAUNCH_DISMISS_REOPEN_OK");
            // The non-input desktop cannot own the interactive foreground. Simulate returning to the game, then leaving.
            SetActiveWindow(game.TryGetPlatformHandle()!.Handle);
            windows.RefreshForeground(fixtureGame);
            windows.RefreshForeground(0);
            Check(!drawer.IsVisible,"随游戏模式离开游戏未隐藏");
            windows.RefreshForeground(fixtureGame);
            Check(drawer.IsVisible,"未识别隔离桌面的模拟游戏窗口");
            var d = drawer.TryGetPlatformHandle()!.Handle;
            var g = game.TryGetPlatformHandle()!.Handle;
            // 独立桌面没有输入前台。在保存时试注册，验证冲突回滚及成功后立即释放。
            Check(vm.Shortcuts == baseline && windows.IsShortcutRegistered(baseline.Drawer), "测试组合未生效");
            var search = new OverlayHotkey("Ctrl+Shift", "F9");
            bool saved = false;
            Check(RegisterHotKey(g, 181, 0x4006, 0x78) != 0, "无法保留测试搜索键");
            try
            {
                var blocked = windows.TrySetShortcuts(baseline with { Search = search, Drawer = new("Ctrl", "F8") }, () => saved = true);
                Check(!saved && blocked?.Contains(search.ToString()) == true, $"占用搜索键检查失败：saved={saved}，提示={blocked}");
                CheckFree(g, 182, 2, 0x77);
                CheckOccupied(g, 183, 7, 0x70);
            }
            finally { UnregisterHotKey(g, 181); }
            Check(windows.TrySetShortcuts(baseline with { Search = search }, () => saved = true) is null && saved,
                "新的搜索键无法保存");
            CheckFree(g, 182, 6, 0x78);
            Check(windows.TrySetShortcuts(baseline, () => { }) is null, "默认搜索键未恢复");
            CheckFree(g, 182, 0, 0xBF);
            Console.WriteLine("SEARCH_PROBE_CONFLICT_ROLLBACK_OK");

            // 验证商店货架扫描快捷键的全局注册、WM_HOTKEY 触发与重绑释放。
            CheckOccupied(g, 184, 7, 0x75);
            int shelfScanTriggers = 0;
            void CountShelfScan(object? _, EventArgs __) => shelfScanTriggers++;
            windows.ScanShopShelfRequested += CountShelfScan;
            try
            {
                SendHotkey(d, baseline.EffectiveShopShelfScan);
                Check(shelfScanTriggers == 1, $"商店货架扫描热键未触发事件：count={shelfScanTriggers}");
            }
            finally { windows.ScanShopShelfRequested -= CountShelfScan; }
            vm.Options.Bindings.Single(row => row.Id == "ShopShelfScan").Set(new("Ctrl+Alt+Shift", "K"));
            vm.Options.SaveCommand.Execute(null);
            Check(!vm.Options.IsError && vm.ShopShelfScanHotkeyHint == "Ctrl+Alt+Shift+K", "商店货架扫描改键未同步至视图模型");
            CheckFree(g, 184, 7, 0x75);
            CheckOccupied(g, 185, 7, 'K');
            vm.Options.Bindings.Single(row => row.Id == "ShopShelfScan").Set(baseline.EffectiveShopShelfScan);
            vm.Options.SaveCommand.Execute(null);
            Check(!vm.Options.IsError && vm.Shortcuts == baseline && vm.ShopShelfScanHotkeyHint == "Ctrl+Alt+Shift+F6", "商店货架扫描热键未能还原");
            CheckFree(g, 185, 7, 'K');
            CheckOccupied(g, 184, 7, 0x75);
            Console.WriteLine("SHOP_SHELF_HOTKEY_OK");
            nint ClickPolicy(nint hwnd) => SendMessageW(hwnd, 0x21, hwnd, (0x201 << 16) | 1);
            bool HasStyle(nint hwnd, uint mask) => ((uint)GetWindowLongPtrW(hwnd,-20) & mask) == mask;
            Check(ClickPolicy(d) == 3, "随游戏置顶时应保持游戏焦点");
            vm.ToggleTopmostCommand.Execute(null);
            SetActiveWindow(d);
            SetActiveWindow(g);
            Check(!HasStyle(d,8) && !HasStyle(d,0x08000000) && ClickPolicy(d) == 1,
                "取消置顶后普通点击仍被拒绝激活");
            // 不向输入桌面模拟点击。检查 Windows 对本窗口点击的答复，再实际激活并核对普通窗口的相对顺序。
            bool Above(nint upper,nint lower)
            {
                for (nint h = GetWindow(upper, 2); h != 0; h = GetWindow(h, 2)) if (h == lower) return true;
                return false;
            }
            Check(Above(g,d), "模拟游戏窗口未覆盖已取消置顶的抽屉");
            SetActiveWindow(d); Check(Above(d,g), "激活后抽屉仍被普通窗口覆盖");
            SetActiveWindow(g); Check(Above(g,d), "其他普通窗口不能回到抽屉上方");
            drawer.EndSearch(); Check(ClickPolicy(d) == 1, "退出搜索后恢复了错误的不激活状态");
            vm.ToggleWindowModeCommand.Execute(null); vm.ToggleTopmostCommand.Execute(null);
            Check(HasStyle(d,8) && ClickPolicy(d) == 1, "常显窗口置顶不应禁止激活");
            windows.RefreshForeground(0); Check(drawer.IsVisible,"常显模式切离模拟游戏不应隐藏");
            windows.RefreshForeground(fixtureGame);
            vm.ToggleWindowModeCommand.Execute(null);
            Check(ClickPolicy(d) == 3, "随游戏置顶后未恢复焦点保护");
            vm.TogglePinEquipment(vm.FilteredEquipment.First(c => c.Entry.Recipe is not null));
            var h = session.Hud.TryGetPlatformHandle()!.Handle;
            vm.ToggleTopmostCommand.Execute(null);
            Check(HasStyle(h,0x08000020), "取消置顶不能解除挂件穿透");
            vm.TogglePassThrough();
            Check(!HasStyle(h,0x08000000) && ClickPolicy(h)==1, "解锁的非置顶挂件应允许点击激活");
            vm.ToggleTopmostCommand.Execute(null);
            Check(HasStyle(h,0x08000000) && ClickPolicy(h)==3,"置顶挂件应恢复焦点保护");
            Console.WriteLine("ISOLATED_DESKTOP_CLICK_AND_Z_ORDER_OK");

            windows.RefreshForeground(0);
            Check(!drawer.IsVisible && !session.Hud.IsVisible, "游戏在后台时未隐藏");
            // 只关闭隔离桌面脚本创建的模拟窗口，验证后台退出时无需再切换前台。
            using var exitWait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            windows.GameWindowStateChanged += (_, state) => { if (!state.HasGameWindow) exitWait.Cancel(); };
            Check(PostMessageW(fixtureGame, 0x0010, 0, 0) != 0, "未能关闭模拟游戏");
            Dispatcher.UIThread.MainLoop(exitWait.Token);
            Check(drawer.IsVisible && session.Hud.IsVisible && ClickPolicy(d) == 1 && !vm.NormalWindow,
                $"游戏退出后未恢复桌面显示或点击激活：desktop={drawer.DesktopBehavior} drawer={drawer.IsVisible} hud={session.Hud.IsVisible} click={ClickPolicy(d)} gameHwnd={GetWindowRect(fixtureGame, out _)}");
            windows.RefreshForeground(0);
            SendHotkey(d, vm.Shortcuts.Drawer);
            Check(!drawer.IsVisible, "无游戏时快捷键未收起窗口");
            windows.RefreshForeground(0);
            SendHotkey(d, vm.Shortcuts.Drawer);
            Check(drawer.IsVisible && ClickPolicy(d) == 1 && GetActiveWindow() == d, "无游戏时快捷键未唤出并激活窗口");
            Console.WriteLine("GAME_EXIT_DESKTOP_HOTKEY_OK");
        }
        finally { drawer.Close(); game.Close(); }
    }

    private static unsafe bool OnLayerTestDesktop()
    {
        char* name = stackalloc char[128];
        return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,256,out _) != 0 &&
            new string(name).StartsWith("MidwayLayerTest-",StringComparison.Ordinal);
    }
    [LibraryImport("kernel32.dll")] private static partial uint GetCurrentThreadId();
    [LibraryImport("user32.dll")] private static partial nint GetThreadDesktop(uint threadId);
    [LibraryImport("user32.dll")] private static unsafe partial int GetUserObjectInformationW(nint desktop,int index,char* buffer,uint bytes,out uint needed);
    [LibraryImport("user32.dll")] private static partial nint GetWindow(nint hwnd,uint cmd);
    [LibraryImport("user32.dll")] private static partial nint SetActiveWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial nint GetActiveWindow();

    private static void Check(bool pass, string failure)
    {
        if (!pass) throw new InvalidOperationException(failure);
    }

    private static void SendHotkey(nint hwnd, OverlayHotkey key) =>
        SendMessageW(hwnd, 0x0312, key.RegistrationId, (nint)(key.VirtualKey << 16 | key.ModifierCode));

    private static void CheckNativeResize(Window window, nint hwnd)
    {
        // 命中实际窗口的右下角，进入系统缩放循环；消息只投递给这个测试 HWND。
        bool entered = false, left = false;
        nint Observe(nint h, uint msg, nint wp, nint lp, ref bool handled)
        {
            if (msg == 0x0231 && h == hwnd)
            {
                entered = true;
                PostMessageW(h, 0x100, 0x27, 1); // Right
                PostMessageW(h, 0x100, 0x28, 1); // Down
                PostMessageW(h, 0x100, 0x0D, 1); // Enter
            }
            if (msg == 0x0232 && h == hwnd) left = true;
            return 0;
        }
        var before = window.ClientSize;
        var corner = window.PointToScreen(new Point(before.Width - 6, before.Height - 6));
        var lp = (nint)((corner.X & 0xffff) | corner.Y << 16);
        Win32Properties.AddWndProcHookCallback(window, Observe);
        try
        {
            using var deadline = new Timer(_ => PostMessageW(hwnd, 0x0202, 0, 0), null, 1500, Timeout.Infinite);
            SendMessageW(hwnd, 0x00A1, 17, lp);
        }
        finally { Win32Properties.RemoveWndProcHookCallback(window, Observe); }
        var after = window.ClientSize;
        Check(entered && left && after.Width > before.Width && after.Height > before.Height,
            $"原生缩放未改变窗口宽高：{before} → {after}，进入={entered}，退出={left}");
        Console.WriteLine($"NATIVE_RESIZE_OK {before} -> {after}");
    }

    private static void CheckFree(nint hwnd, int id, uint modifiers, uint vk)
    {
        Check(RegisterHotKey(hwnd, id, 0x4000 | modifiers, vk) != 0, $"键位未释放：{modifiers}/{vk:X}");
        UnregisterHotKey(hwnd, id);
    }

    private static void CheckOccupied(nint hwnd, int id, uint modifiers, uint vk)
    {
        if (RegisterHotKey(hwnd, id, 0x4000 | modifiers, vk) == 0)
        {
            Check(Marshal.GetLastPInvokeError() == 1409, "注册失败原因并非键位被占用");
            return;
        }
        UnregisterHotKey(hwnd, id);
        throw new InvalidOperationException($"键位未注册：{modifiers}/{vk:X}");
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct Point32(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }
    [LibraryImport("user32.dll")] private static partial nint WindowFromPoint(Point32 point);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial nint GetAncestor(nint hwnd, uint flags);
    [LibraryImport("user32.dll")] private static partial nint GetWindowLongPtrW(nint hwnd, int index);
    [LibraryImport("user32.dll")] private static partial int GetWindowRect(nint hwnd, out Rect32 value);
    [LibraryImport("user32.dll")] private static partial nint SendMessageW(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("user32.dll")] private static partial int PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial int RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")] private static partial int UnregisterHotKey(nint hwnd, int id);
}
