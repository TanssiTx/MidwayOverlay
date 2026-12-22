using Avalonia;
using Avalonia.Controls;
using MidwayOverlay.Models;

namespace MidwayOverlay.Contracts;

/// <summary>
/// 仅在自身进程内管理悬浮窗属性（点击穿透、不抢焦点、热键呼出与前台对齐 DOTA 2 窗口）。
/// 严禁向游戏进程注入钩子或读取外部进程内存。
/// </summary>
public interface IWindowOverlayService : IDisposable
{
    bool IsSupported { get; }
    bool IsMovingHud(nint hwnd) => false;

    event EventHandler? ToggleDrawerRequested;
    event EventHandler? TogglePassThroughRequested;
    event EventHandler? ToggleWideModeRequested;
    event EventHandler? ToggleFullScreenRequested;
    event EventHandler? ToggleTopmostRequested;
    event EventHandler? ToggleHudVisibilityRequested;
    event EventHandler? ScanShopShelfRequested;
    event EventHandler<GameWindowBoundsEventArgs>? GameWindowStateChanged;

    void AttachDrawer(nint hwnd);
    void ConnectHud(Window window, Action<PixelPoint> moved) { }
    void DisconnectHud(Window window) { }
    bool BeginHudDrag(nint hwnd) => true;
    void EndHudDrag(nint hwnd) { }
    void SetClickThrough(nint hwnd, bool enabled);
    void SetNoActivate(nint hwnd, bool enabled);
    void SetAnchorSide(OverlayAnchorSide side);
    void SetWideMode(bool enabled) { }
    void SetNativeBounds(nint hwnd, PixelRect bounds) { }
    void SetTopmost(nint hwnd, bool topmost) { }
    /// <summary>先保留新组合，再调用保存回调。注册失败返回原因；保存失败时释放新组合，继续使用旧键。</summary>
    string? TrySetShortcuts(OverlayShortcuts shortcuts, Action? save = null);
    void SetSlashSearchEnabled(bool enabled);
    bool IsShortcutRegistered(OverlayHotkey shortcut) => false;
}

public sealed class GameWindowBoundsEventArgs(bool isDotaForeground, PixelRect bounds) : EventArgs
{
    public static GameWindowBoundsEventArgs NoGame { get; } = new(false, default) { HasGameWindow = false };
    public bool HasGameWindow { get; private init; } = true;
    public bool IsDotaForeground { get; } = isDotaForeground;
    public PixelRect Bounds { get; } = bounds;
}
