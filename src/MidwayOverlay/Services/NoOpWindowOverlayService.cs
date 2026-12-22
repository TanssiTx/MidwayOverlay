using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>
/// 自检与 Headless 测试使用的窗口服务，不注册系统热键。
/// </summary>
public sealed class NoOpWindowOverlayService : IWindowOverlayService
{
    public bool IsSupported => false;

    public event EventHandler? ToggleDrawerRequested;
    public event EventHandler? TogglePassThroughRequested;
    public event EventHandler? ToggleWideModeRequested;
    public event EventHandler? ToggleFullScreenRequested;
    public event EventHandler? ToggleTopmostRequested;
    public event EventHandler? ToggleHudVisibilityRequested;
    public event EventHandler? ScanShopShelfRequested;
    public event EventHandler<GameWindowBoundsEventArgs>? GameWindowStateChanged;

    public void AttachDrawer(nint hwnd)
    {
    }

    public void SetClickThrough(nint hwnd, bool enabled)
    {
    }

    public void SetNoActivate(nint hwnd, bool enabled)
    {
    }

    public void SetAnchorSide(OverlayAnchorSide side)
    {
    }

    public string? TrySetShortcuts(OverlayShortcuts shortcuts, Action? save = null)
    {
        if (shortcuts.ValidationError is { } error) return error;
        save?.Invoke();
        return null;
    }

    public void SetSlashSearchEnabled(bool enabled) { }

    public void RaiseToggleDrawerForTest() => ToggleDrawerRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseTogglePassThroughForTest() => TogglePassThroughRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseToggleWideModeForTest() => ToggleWideModeRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseToggleFullScreenForTest() => ToggleFullScreenRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseToggleTopmostForTest() => ToggleTopmostRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseToggleHudVisibilityForTest() => ToggleHudVisibilityRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseScanShopShelfForTest() => ScanShopShelfRequested?.Invoke(this, EventArgs.Empty);
    public void RaiseGameWindowChangedForTest(GameWindowBoundsEventArgs args) => GameWindowStateChanged?.Invoke(this, args);

    public void Dispose()
    {
    }
}
