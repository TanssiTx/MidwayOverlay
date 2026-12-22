using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>热键投递到抽屉自己的 HWND；游戏窗口仅用于识别前台和读取外框。</summary>
public sealed unsafe partial class Win32WindowOverlayService : IWindowOverlayService
{
    private const uint ForegroundEvent = 3, LocationEvent = 0x800B;
    private const uint Layered = 0x80000, Transparent = 0x20, NoActivate = 0x08000000, ToolWindow = 0x80;
    private const int ExStyle = -20;
    [ThreadStatic] private static Win32WindowOverlayService? s_uiOwner;
    private Window? _drawerWindow;
    private readonly Dictionary<nint, (Window Window, Action<PixelPoint> Moved, Win32Properties.CustomWindowStylesCallback Styles)> _huds = [];
    private nint _drawer, _movingHud, _dragHud, _returnAfterDrag, _game, _foregroundHook, _locationHook;
    private readonly DispatcherTimer _presenceTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _foreground, _noActivate = true, _hudLocked = true, _disposed;
    private OverlayShortcuts _shortcuts = OverlayShortcuts.Default;
    private readonly HashSet<OverlayHotkey> _registered = [];
    private bool _slashSearchEnabled = true;
    private bool _searchConflictReported;
    private string _globalShortcutNotice = "", _fullScreenNotice = "";
    public bool IsMovingHud(nint hwnd) => hwnd != 0 && hwnd == _movingHud;
    private OverlayAnchorSide _side = OverlayAnchorSide.Manual;
    private bool _wideMode;
    private PixelRect _bounds;
    private bool _drawerInSizeMove;
    private Size _beforeDrawerDrag;

    public bool IsSupported => OperatingSystem.IsWindows();
    public event EventHandler? ToggleDrawerRequested;
    public event EventHandler? TogglePassThroughRequested;
    public event EventHandler? ToggleWideModeRequested;
    public event EventHandler? ToggleFullScreenRequested;
    public event EventHandler? ToggleTopmostRequested;
    public event EventHandler? ToggleHudVisibilityRequested;
    public event EventHandler? ScanShopShelfRequested;
    public event EventHandler<GameWindowBoundsEventArgs>? GameWindowStateChanged;
    public event Action<string>? Notice;
    public event Action<string>? ShortcutNoticeChanged;
    public event Action? SearchRequested;
    public Func<OverlayHotkey, bool, bool>? CaptureRegisteredShortcut { get; set; }
    public bool IsShortcutRegistered(OverlayHotkey key) => _registered.Contains(key);

    public void Connect(Window drawer)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (s_uiOwner is not null) throw new InvalidOperationException("窗口服务已连接。");
        s_uiOwner = this;
        _drawerWindow = drawer;
        Win32Properties.AddWindowStylesCallback(drawer, DrawerStyles);
        Win32Properties.AddWndProcHookCallback(drawer, Messages);
        drawer.PropertyChanged += OnDrawerPropertyChanged;
        drawer.SizeChanged += OnDrawerSizeChanged;
        _foregroundHook = SetWinEventHook(ForegroundEvent, ForegroundEvent, 0, &OnWinEvent, 0, 0, 0);
        if (_foregroundHook == 0) Report("无法监听前台窗口，仍可手动使用抽屉。");
        if (drawer.TryGetPlatformHandle()?.Handle is nint hwnd && hwnd != 0) AttachDrawer(hwnd);
        _presenceTimer.Tick += CheckGamePresence;
        _presenceTimer.Start();
        Dispatcher.UIThread.Post(RefreshForeground);
    }

    public void AttachDrawer(nint hwnd)
    {
        if (hwnd == _drawer || !IsOwnWindow(hwnd)) return;
        ReleaseKeys();
        _drawer = hwnd;
        List<string> errors = [];
        foreach (var key in _shortcuts.GlobalKeys)
        {
            if (Register(key) is { } error) errors.Add(error);
            else _registered.Add(key);
        }
        string notice = errors.Count == 0 ? "" : $"{string.Join(" ", errors)} 可从通知区域打开「选项」改键。";
        if (notice.Length > 0) Trace.TraceWarning(notice);
        _globalShortcutNotice = notice;
        NotifyShortcutStatus();
        SetNoActivate(hwnd, _drawerWindow?.ShowActivated != true);
        UpdateFullScreenKey();
    }

    private string? Register(OverlayHotkey key)
    {
        if (RegisterHotKey(_drawer, key.RegistrationId, 0x4000 | key.ModifierCode, key.VirtualKey) != 0) return null;
        int error = Marshal.GetLastPInvokeError();
        return error == 1409 ? $"{key} 已被占用。" : $"Windows 无法注册 {key}（错误 {error}）。";
    }

    public string? TrySetShortcuts(OverlayShortcuts shortcuts, Action? save = null)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (shortcuts.ValidationError is { } invalid) return invalid;
        List<OverlayHotkey> added = [];
        bool committed = false;
        try
        {
            var desired = shortcuts.GlobalKeys.ToHashSet();
            if (WantsFullScreenKey) desired.Add(shortcuts.EffectiveFullScreen);
            if (shortcuts.EnableSlashSearch && WantsSearchKey) desired.Add(shortcuts.EffectiveSearch);
            // 试注册新组合；只在适用的前台状态下保留临时快捷键。
            var probe = desired.ToHashSet();
            if (_shortcuts.EffectiveFullScreen != shortcuts.EffectiveFullScreen) probe.Add(shortcuts.EffectiveFullScreen);
            if (shortcuts.EnableSlashSearch && save is not null &&
                (!_shortcuts.EnableSlashSearch || _shortcuts.EffectiveSearch != shortcuts.EffectiveSearch))
                probe.Add(shortcuts.EffectiveSearch);
            if (_drawer != 0)
                foreach (var key in probe)
                {
                    if (_registered.Contains(key)) continue;
                    if (Register(key) is { } error) return error + " 原设置未更改。";
                    added.Add(key);
                }
            save?.Invoke();
            _shortcuts = shortcuts;
            _registered.UnionWith(added);
            committed = true;
            foreach (var old in _registered.Where(k => !desired.Contains(k)).ToArray())
            {
                UnregisterHotKey(_drawer, old.RegistrationId);
                _registered.Remove(old);
            }
            _globalShortcutNotice = "";
            _fullScreenNotice = "";
            _searchConflictReported = false;
            NotifyShortcutStatus();
            return null;
        }
        finally
        {
            if (!committed)
                foreach (var key in added) UnregisterHotKey(_drawer, key.RegistrationId);
        }
    }

    public void SetSlashSearchEnabled(bool enabled)
    {
        _slashSearchEnabled = enabled;
        UpdateSearchKey();
    }

    public void ConnectHud(Window window, Action<PixelPoint> moved)
    {
        if (window.TryGetPlatformHandle()?.Handle is not { } hwnd || !IsOwnWindow(hwnd)) return;
        Win32Properties.CustomWindowStylesCallback styles = (style, ex) => HudStyles(hwnd, style, ex);
        if (!_huds.TryAdd(hwnd, (window, moved, styles))) return;
        Win32Properties.AddWindowStylesCallback(window, styles);
        Win32Properties.AddWndProcHookCallback(window, Messages);
    }

    public void DisconnectHud(Window window)
    {
        var entry = _huds.FirstOrDefault(p => p.Value.Window == window);
        nint hwnd = entry.Key;
        EndHudDrag(hwnd);
        if (!_huds.Remove(hwnd)) return;
        Win32Properties.RemoveWndProcHookCallback(window, Messages);
        Win32Properties.RemoveWindowStylesCallback(window, entry.Value.Styles);
        if (_movingHud == hwnd) _movingHud = 0;
    }

    public bool BeginHudDrag(nint hwnd)
    {
        if (!_huds.ContainsKey(hwnd) || _hudLocked) return false;
        // 后台窗口的鼠标捕获不能覆盖其他进程。只在玩家主动拖解锁条目期间激活这个挂件。
        EndHudDrag(_dragHud);
        var previous = GetForegroundWindow();
        ChangeStyle(hwnd, 0, NoActivate);
        if (previous != hwnd && SetForegroundWindow(hwnd) == 0)
        {
            ApplyHudInteraction(hwnd);
            return false;
        }
        _dragHud = hwnd;
        _returnAfterDrag = previous;
        return true;
    }

    public void EndHudDrag(nint hwnd)
    {
        if (hwnd == 0 || _dragHud != hwnd) return;
        var previous = _returnAfterDrag;
        _dragHud = _returnAfterDrag = 0;
        if (!IsOwnWindow(hwnd)) return;
        ApplyHudInteraction(hwnd);
        if (HudAvoidsActivation(hwnd) && previous != hwnd && GetForegroundWindow() == hwnd && (IsOwnWindow(previous) || (previous == _game && IsDotaWindow(previous))))
            SetForegroundWindow(previous);
    }

    private (uint, uint) DrawerStyles(uint style, uint ex)
        => (style, _noActivate ? ex | NoActivate : ex & ~NoActivate);
    private (uint, uint) HudStyles(nint hwnd, uint style, uint ex)
    {
        uint target = (ex | Layered | ToolWindow) & ~(Transparent | NoActivate);
        if (_hudLocked) target |= Transparent;
        if (HudAvoidsActivation(hwnd)) target |= NoActivate;
        return (style, target);
    }

    public void SetClickThrough(nint hwnd, bool enabled)
    {
        if (!_huds.ContainsKey(hwnd)) return;
        _hudLocked = enabled;
        ApplyHudInteraction(hwnd);
    }

    private bool HudAvoidsActivation(nint hwnd) => hwnd != _dragHud && (_hudLocked || _huds[hwnd].Window.Topmost);

    private void ApplyHudInteraction(nint hwnd)
    {
        var (_, flags) = HudStyles(hwnd, 0, 0);
        ChangeStyle(hwnd, flags, (Transparent | NoActivate) & ~flags);
    }

    public void SetNoActivate(nint hwnd, bool enabled)
    {
        if (hwnd == 0 || hwnd != _drawer) return;
        bool releaseFocus = enabled && !_noActivate && _drawerWindow?.IsActive == true && GetForegroundWindow() == hwnd;
        _noActivate = enabled;
        ChangeStyle(hwnd, enabled ? NoActivate : 0, enabled ? 0 : NoActivate);
        if (releaseFocus && _foreground && IsDotaWindow(_game))
            SetForegroundWindow(_game);
        UpdateSearchKey();
        UpdateFullScreenKey();
    }

    private void OnDrawerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty)
        {
            UpdateSearchKey();
            UpdateFullScreenKey();
        }
    }

    private void OnDrawerSizeChanged(object? sender, SizeChangedEventArgs e) => DockDrawer();

    private bool WantsSearchKey => _slashSearchEnabled && !_disposed && _foreground && _game != 0 &&
        _drawerWindow?.IsVisible == true && _drawer != 0 && GetForegroundWindow() == _game;

    private void UpdateSearchKey()
    {
        if (!_shortcuts.EnableSlashSearch) return;
        var key = _shortcuts.EffectiveSearch;
        if (!WantsSearchKey)
        {
            if (_registered.Remove(key)) UnregisterHotKey(_drawer, key.RegistrationId);
            if (_searchConflictReported) { _searchConflictReported = false; NotifyShortcutStatus(); }
            return;
        }
        if (_registered.Contains(key)) return;
        bool conflict = Register(key) is not null;
        if (!conflict) _registered.Add(key);
        if (_searchConflictReported != conflict)
        {
            _searchConflictReported = conflict;
            NotifyShortcutStatus();
        }
    }

    private bool WantsFullScreenKey => _wideMode && !_disposed && _drawerWindow?.IsVisible == true && _drawer != 0 &&
        GetForegroundWindow() is var foreground && (IsOwnWindow(foreground) || (_foreground && foreground == _game));

    private void UpdateFullScreenKey()
    {
        var key = _shortcuts.EffectiveFullScreen;
        if (!WantsFullScreenKey)
        {
            if (_registered.Remove(key)) UnregisterHotKey(_drawer, key.RegistrationId);
            if (_fullScreenNotice.Length != 0) { _fullScreenNotice = ""; NotifyShortcutStatus(); }
        }
        else if (!_registered.Contains(key))
        {
            var error = Register(key);
            if (error is null) _registered.Add(key);
            var notice = error is null ? "" : $" {error} 可在选项中更改全屏快捷键。";
            if (notice != _fullScreenNotice) { _fullScreenNotice = notice; NotifyShortcutStatus(); }
        }
    }

    private void NotifyShortcutStatus() => ShortcutNoticeChanged?.Invoke(
        (_globalShortcutNotice + _fullScreenNotice + (_searchConflictReported ? $" 无法注册 {_shortcuts.EffectiveSearch} 搜索键。仍可点击搜索框输入。" : "")).Trim());

    private static void ChangeStyle(nint hwnd, uint add, uint remove)
    {
        nint old = GetWindowLongPtrW(hwnd, ExStyle);
        if (old == 0 && Marshal.GetLastPInvokeError() != 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        nint updated = (nint)(((uint)old | add) & ~remove);
        if (updated == old) return;
        if (SetWindowLongPtrW(hwnd, ExStyle, updated) == 0 && Marshal.GetLastPInvokeError() != 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        // SWP_FRAMECHANGED | NOACTIVATE | NOZORDER | NOMOVE | NOSIZE
        if (SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x37) == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private nint Messages(nint hwnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        // 只处理本程序的无边框窗口。由系统执行拖动缩放，保持原生 DPI、光标与鼠标捕获行为。
        bool isHud = _huds.TryGetValue(hwnd, out var hud);
        var window = hwnd == _drawer ? _drawerWindow : isHud && !_hudLocked ? hud.Window : null;
        if (msg == 0x0084 && window is { CanResize: true } && GetWindowRect(hwnd, out var rect) != 0)
        {
            int x = (short)((long)lParam & 0xffff), y = (short)(((long)lParam >> 16) & 0xffff);
            int hit = ResizeHit(new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top),
                new(x, y), window.RenderScaling);
            if (hit != 0) { handled = true; return hit; }
        }
        if (msg == 0x00A1 && window is { CanResize: true } && wParam >= 10 && wParam <= 17)
        {
            if (isHud && wParam >= 12 && window.SizeToContent == SizeToContent.Height)
            {
                double current = window.ClientSize.Height;
                window.SizeToContent = SizeToContent.Manual;
                window.Height = Math.Max(current, window.MinHeight);
            }
            // 和 Avalonia 的 BeginResizeDrag 相同，交给系统非客户区的缩放循环。
            handled = true;
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
        if (hwnd == _drawer && msg == 0x0231)
        { _drawerInSizeMove = true; _beforeDrawerDrag = _drawerWindow?.ClientSize ?? default; }
        if (hwnd == _drawer && msg == 0x0232)
        {
            _drawerInSizeMove = false;
            if (_drawerWindow?.ClientSize != _beforeDrawerDrag) DockDrawer();
        }
        if (msg == 0x0312 && hwnd == _drawer)
        {
            foreach (var key in _registered)
            {
                if (key.RegistrationId != wParam) continue;
                handled = true;
                if (CaptureRegisteredShortcut?.Invoke(key, GetForegroundWindow() == _drawer) == true) return 0;
                if (key == _shortcuts.Drawer) ToggleDrawerRequested?.Invoke(this, EventArgs.Empty);
                else if (key == _shortcuts.Hud) TogglePassThroughRequested?.Invoke(this, EventArgs.Empty);
                else if (key == _shortcuts.EffectiveWideMode) ToggleWideModeRequested?.Invoke(this, EventArgs.Empty);
                else if (key == _shortcuts.EffectiveTopmost) ToggleTopmostRequested?.Invoke(this, EventArgs.Empty);
                else if (key == _shortcuts.EffectiveHudVisibility) ToggleHudVisibilityRequested?.Invoke(this, EventArgs.Empty);
                else if (key == _shortcuts.EffectiveShopShelfScan) ScanShopShelfRequested?.Invoke(this, EventArgs.Empty);
                else if (key == _shortcuts.EffectiveFullScreen && WantsFullScreenKey) ToggleFullScreenRequested?.Invoke(this, EventArgs.Empty);
                else if (_shortcuts.EnableSlashSearch && key == _shortcuts.EffectiveSearch && WantsSearchKey) SearchRequested?.Invoke();
                return 0;
            }
        }
        else if (msg == 0x0021 && ((isHud && HudAvoidsActivation(hwnd)) || (hwnd == _drawer && _noActivate)))
        {
            handled = true;
            return 3; // MA_NOACTIVATE：投递鼠标点击，但不激活窗口。
        }
        else if (isHud && msg == 0x0231) _movingHud = hwnd;
        else if (isHud && msg == 0x0232)
        {
            _movingHud = 0;
            if (!_hudLocked) hud.Moved(hud.Window.Position);
        }
        return 0;
    }

    internal static int ResizeHit(PixelRect r, PixelPoint point, double scale)
    {
        if (!r.Contains(point)) return 0;
        int x = point.X - r.X, y = point.Y - r.Y, right = r.Right - 1 - point.X, bottom = r.Bottom - 1 - point.Y;
        int edge = OverlayPlacement.Px(7, scale), corner = OverlayPlacement.Px(15, scale);
        if (x < corner && y < corner) return 13;
        if (right < corner && y < corner) return 14;
        if (x < corner && bottom < corner) return 16;
        if (right < corner && bottom < corner) return 17;
        if (x < edge) return 10;
        if (right < edge) return 11;
        if (y < edge) return 12;
        return bottom < edge ? 15 : 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnWinEvent(nint hook, uint evt, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        // OUTOFCONTEXT 在安装钩子的 UI 线程交付。退回消息循环后再操作窗口，避免回调重入。
        var owner = s_uiOwner;
        if (owner is null || owner._disposed) return;
        if ((hook == owner._foregroundHook && evt == ForegroundEvent) ||
            (hook == owner._locationHook && evt == LocationEvent && hwnd == owner._game && objectId == 0 && childId == 0))
            Dispatcher.UIThread.Post(owner.RefreshForeground);
    }

    private static bool IsOwnWindow(nint hwnd)
        => hwnd != 0 && GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == Environment.ProcessId;

    private static bool IsDotaWindow(nint hwnd)
    {
        if (hwnd == 0) return false;
        char* buffer = stackalloc char[256];
        int count = GetClassNameW(hwnd, buffer, 256);
        if (!new ReadOnlySpan<char>(buffer, count).Equals("SDL_app", StringComparison.OrdinalIgnoreCase)) return false;
        count = GetWindowTextW(hwnd, buffer, 256);
        return new ReadOnlySpan<char>(buffer, count).Contains("Dota 2", StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshForeground()
    {
        // During activation Windows may briefly report no foreground HWND. It is not an app switch.
        var hwnd=GetForegroundWindow();
        if (hwnd != 0 || (_game != 0 && !IsDotaWindow(_game))) RefreshForeground(hwnd);
    }

    private static nint FindGameWindow()
    {
        nint hwnd = 0;
        while ((hwnd = FindWindowExW(0, hwnd, "SDL_app", null)) != 0)
            if (IsDotaWindow(hwnd)) return hwnd;
        return 0;
    }

    private void CheckGamePresence(object? sender, EventArgs e)
    {
        // 游戏在后台启动或退出时，前台窗口可能一直不变。仅在游戏窗口出现或消失时重新应用显隐策略。
        if (_game == 0 ? FindGameWindow() != 0 : !IsDotaWindow(_game))
            RefreshForeground(GetForegroundWindow());
    }

    internal void RefreshForeground(nint hwnd)
    {
        if (_disposed) return;
        nint game = IsDotaWindow(hwnd) ? hwnd : IsDotaWindow(_game) ? _game : FindGameWindow();
        bool changed = game != _game;
        if (changed)
        {
            ReleaseLocationHook();
            _game = game;
            _foreground = false;
            _bounds = default;
            if (game != 0 && GetWindowThreadProcessId(game, out uint pid) != 0)
            {
                _locationHook = SetWinEventHook(LocationEvent, LocationEvent, 0, &OnWinEvent, pid, 0, 0);
                if (_locationHook == 0) Report("未能监听游戏窗口移动。重新切回游戏时会校正位置。");
            }
        }
        if (game == 0)
        {
            UpdateSearchKey();
            UpdateFullScreenKey();
            if (changed || (!IsOwnWindow(hwnd) && _drawerWindow?.IsVisible == true))
                GameWindowStateChanged?.Invoke(this, GameWindowBoundsEventArgs.NoGame);
            return;
        }
        if (IsOwnWindow(hwnd))
        {
            UpdateSearchKey();
            UpdateFullScreenKey();
            if (_foreground) ReadBounds(); // 输入框或通知区域菜单不打断跟随。
            return;
        }
        if (hwnd != game)
        {
            _foreground = false;
            UpdateSearchKey();
            UpdateFullScreenKey();
            GameWindowStateChanged?.Invoke(this, new(false, _bounds));
            return;
        }
        bool entering = !_foreground;
        _foreground = true;
        ReadBounds(entering);
        UpdateSearchKey();
        UpdateFullScreenKey();
    }

    private void ReadBounds(bool entering = false)
    {
        if (DwmGetWindowAttribute(_game, 9, out var rect, (uint)sizeof(Rect)) < 0 ||
            rect.Right <= rect.Left || rect.Bottom <= rect.Top)
        {
            if (entering || _bounds.Width > 0)
            {
                _bounds = default;
                GameWindowStateChanged?.Invoke(this, new(true, _bounds));
            }
            return;
        }
        PixelRect bounds = new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        if (!entering && bounds == _bounds) return;
        _bounds = bounds;
        DockDrawer();
        GameWindowStateChanged?.Invoke(this, new(true, bounds));
    }

    public void SetAnchorSide(OverlayAnchorSide side)
    {
        _side = side;
        DockDrawer();
    }

    public void SetWideMode(bool enabled)
    {
        _wideMode = enabled;
        UpdateFullScreenKey();
        if (!enabled) DockDrawer();
    }

    public void SetNativeBounds(nint hwnd, PixelRect bounds)
    {
        if (hwnd == 0 || hwnd != _drawer || bounds.Width <= 0 || bounds.Height <= 0) return;
        // SWP_NOZORDER (0x04) | SWP_NOACTIVATE (0x10) | SWP_FRAMECHANGED (0x20)
        if (SetWindowPos(hwnd, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0034) == 0)
            Report($"未能设置窗口大小和位置（Windows 错误 {Marshal.GetLastPInvokeError()}）。");
    }

    public void SetTopmost(nint hwnd, bool topmost)
    {
        if (hwnd == 0 || (hwnd != _drawer && !_huds.ContainsKey(hwnd))) return;
        // SWP_NOOWNERZORDER (0x0200) | SWP_NOACTIVATE (0x0010) | SWP_NOMOVE (0x0002) | SWP_NOSIZE (0x0001)
        // Avalonia 的 SetTopmost 省略 SWP_NOOWNERZORDER，同进程存在弹窗/挂件时 Windows 可能静默忽略 HWND_TOPMOST。
        if (SetWindowPos(hwnd, topmost ? -1 : -2, 0, 0, 0, 0, 0x0213) == 0)
            Report($"未能切换窗口置顶状态（Windows 错误 {Marshal.GetLastPInvokeError()}）。");
        if (_huds.ContainsKey(hwnd)) ApplyHudInteraction(hwnd);
    }

    private void DockDrawer()
    {
        if (_side != OverlayAnchorSide.TopLeft || _wideMode || !_foreground || _drawerInSizeMove || _drawerWindow is not { } window || _bounds.Width <= 0) return;
        var screen = window.Screens.ScreenFromBounds(_bounds);
        double scale = screen?.Scaling ?? window.RenderScaling;
        var dip = window.IsVisible && window.ClientSize.Width > 0 ? window.ClientSize : new Size(window.Width, window.Height);
        var size = PixelSize.FromSize(dip, scale);
        window.Position = OverlayPlacement.Drawer(_bounds, size, scale, screen?.WorkingArea);
    }

    private void Report(string message) { Trace.TraceWarning(message); Notice?.Invoke(message); }
    private void ReleaseLocationHook()
    {
        if (_locationHook != 0) { UnhookWinEvent(_locationHook); _locationHook = 0; }
    }
    private void ReleaseKeys()
    {
        foreach (var key in _registered) UnregisterHotKey(_drawer, key.RegistrationId);
        _registered.Clear();
        _searchConflictReported = false;
    }
    public void Dispose()
    {
        if (_disposed) return;
        Dispatcher.UIThread.VerifyAccess();
        _disposed = true;
        ReleaseKeys();
        ReleaseLocationHook();
        _presenceTimer.Stop();
        _presenceTimer.Tick -= CheckGamePresence;
        if (_foregroundHook != 0) UnhookWinEvent(_foregroundHook);
        if (s_uiOwner == this) s_uiOwner = null;
        if (_drawerWindow is not null)
        {
            _drawerWindow.PropertyChanged -= OnDrawerPropertyChanged;
            _drawerWindow.SizeChanged -= OnDrawerSizeChanged;
            Win32Properties.RemoveWndProcHookCallback(_drawerWindow, Messages);
            Win32Properties.RemoveWindowStylesCallback(_drawerWindow, DrawerStyles);
        }
        foreach (var hud in _huds.Values.ToArray()) DisconnectHud(hud.Window);
        _drawer = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll", SetLastError = true)] private static partial int RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")] private static partial int UnregisterHotKey(nint hwnd, int id);
    [LibraryImport("user32.dll")] private static partial nint SetWinEventHook(uint first, uint last, nint module,
        delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void> callback, uint process, uint thread, uint flags);
    [LibraryImport("user32.dll")] private static partial int UnhookWinEvent(nint hook);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowExW(nint parent, nint after, string className, string? windowName);
    [LibraryImport("user32.dll")] private static partial int GetWindowRect(nint hwnd, out Rect value);
    [LibraryImport("user32.dll")] private static partial nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("user32.dll")] private static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [LibraryImport("user32.dll")] private static partial int GetClassNameW(nint hwnd, char* buffer, int size);
    [LibraryImport("user32.dll")] private static partial int GetWindowTextW(nint hwnd, char* buffer, int size);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial nint GetWindowLongPtrW(nint hwnd, int index);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [LibraryImport("user32.dll", SetLastError = true)] private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, out Rect value, uint size);
}
