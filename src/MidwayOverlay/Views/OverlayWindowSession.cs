using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MidwayOverlay.Contracts;
using MidwayOverlay.Services;
using MidwayOverlay.Models;
using MidwayOverlay.Styles;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

/// <summary>分别记录玩家想显示的窗口和前台是否允许显示；切换应用不改变玩家的选择。</summary>
internal sealed class OverlayWindowSession
{
    private readonly MainOverlayViewModel _vm;
    private readonly IWindowOverlayService _service;
    private bool _allowDisplay = true, _wantDrawer = true;
    private bool _trayOverride;
    private bool _visitActivated;
    private bool DisplayAllowed => Drawer.DesktopBehavior || _allowDisplay || _trayOverride;
    private PixelRect _game;
    private PixelPoint? _restoreWidePos;
    private Size? _restoreWideSize;
    public OverlayDrawerWindow Drawer { get; }
    private readonly Dictionary<PinnedHudViewModel, PinnedHudWindow> _huds = [];
    private int _boundsVersion;
    private bool _needsScreenHeightOnOpen;
    private readonly object _drawerBoundsLock = new();
    private ShelfScreenRect? _cachedDrawerScreenBounds;
    private bool _drawerClosed;
    public PinnedHudWindow Hud => _huds[_vm.PinnedHud];
    internal IReadOnlyCollection<PinnedHudWindow> HudWindows => _huds.Values;

    public OverlayWindowSession(MainOverlayViewModel vm, IWindowOverlayService service)
    {
        _vm = vm;
        _service = service;
        Drawer = new(vm, service);
        foreach (var group in vm.HudGroups) AddHud(group);
        vm.HudGroups.CollectionChanged += OnGroupsChanged;
        vm.HudContentChanged += RefreshHuds;
        vm.PropertyChanged += OnMainPropertyChanged;
        vm.WindowDefaultsApplied += ApplyWindowDefaults;
        vm.DisplayModeChanged += ApplyDisplayModeSize;
        vm.WideMaximizeChanged += ApplyWideMaximize;
        vm.Options.CurrentSizesRequested += ReadCurrentSizes;
        vm.Options.ResolveAutoDrawerHeight = () => (int)Math.Round(ResolveDrawerHeight(0));
        ApplyWindowDefaults();
        vm.HideDrawerRequested += HideDrawer;
        service.ToggleDrawerRequested += ToggleDrawer;
        service.ToggleWideModeRequested += ShowToggledMode;
        service.GameWindowStateChanged += OnGameWindowChanged;
        vm.Options.Updates.DismissedByUser += OpenFromTray;
        Drawer.Activated += (_,_) => { if (Drawer.ExplicitVisit) _visitActivated=true; };
        Drawer.Opened += (_, _) =>
        {
            if (_needsScreenHeightOnOpen && !_vm.IsExpanded && _vm.WindowSizes.DrawerHeight == 0)
            {
                RefreshLimits();
                ApplyDrawerSize();
            }
            RefreshHuds();
            RefreshDrawerScreenBoundsSnapshot();
        };
        Drawer.MoveDragStarted += () => _boundsVersion++;
        Drawer.ScalingChanged += (_, _) =>
        {
            if (_vm.IsExpanded) ApplyWideMaximize();
            else RefreshLimits();
            RefreshDrawerScreenBoundsSnapshot();
        };
        Drawer.PropertyChanged += OnDrawerBoundsPropertyChanged;
        Drawer.PositionChanged += OnDrawerPositionChanged;
        Drawer.Screens.Changed += OnScreensChanged;
        Drawer.Closed += (_, _) =>
        {
            _drawerClosed = true;
            lock (_drawerBoundsLock) _cachedDrawerScreenBounds = null;
            Drawer.PropertyChanged -= OnDrawerBoundsPropertyChanged;
            Drawer.PositionChanged -= OnDrawerPositionChanged;
            _boundsVersion++;
            vm.HideDrawerRequested -= HideDrawer;
            service.ToggleDrawerRequested -= ToggleDrawer;
            service.ToggleWideModeRequested -= ShowToggledMode;
            service.GameWindowStateChanged -= OnGameWindowChanged;
            vm.Options.Updates.DismissedByUser -= OpenFromTray;
            vm.WindowDefaultsApplied -= ApplyWindowDefaults;
            vm.DisplayModeChanged -= ApplyDisplayModeSize;
            vm.WideMaximizeChanged -= ApplyWideMaximize;
            vm.Options.CurrentSizesRequested -= ReadCurrentSizes;
            vm.Options.ResolveAutoDrawerHeight = null;
            Drawer.Screens.Changed -= OnScreensChanged;
            vm.PropertyChanged -= OnMainPropertyChanged;
            vm.HudGroups.CollectionChanged -= OnGroupsChanged;
            vm.HudContentChanged -= RefreshHuds;
            foreach (var hud in _huds.Values.ToArray())
            {
                hud.AllowClose = true;
                hud.Close();
            }
        };
        if (Dispatcher.UIThread.CheckAccess())
            RefreshDrawerScreenBoundsSnapshot();
    }

    private void HideDrawer(object? sender, EventArgs e) { EndVisit(); _wantDrawer = false; ApplyVisibility(); }
    private void ToggleDrawer(object? sender, EventArgs e)
    {
        if (!DisplayAllowed) return;
        if (Drawer.DesktopBehavior && Drawer.WindowState == WindowState.Minimized)
        {
            Drawer.WindowState = WindowState.Normal;
            _wantDrawer = true;
        }
        else { _wantDrawer = !_wantDrawer; if (!_wantDrawer) EndVisit(); }
        ApplyVisibility();
        if (_wantDrawer && Drawer.DesktopBehavior) Drawer.Activate();
    }
    private void ShowToggledMode(object? sender, EventArgs e)
    {
        if (DisplayAllowed && !_wantDrawer) { _wantDrawer = true; ApplyVisibility(); }
    }
    private void OnGameWindowChanged(object? sender, GameWindowBoundsEventArgs state)
    {
        Drawer.SetGameWindowPresent(state.HasGameWindow);
        _allowDisplay = state.IsDotaForeground;
        if ((!state.IsDotaForeground && _visitActivated) || (state.IsDotaForeground && !Drawer.IsActive)) EndVisit();
        _game = state.Bounds;
        if (_allowDisplay && !_vm.NormalWindow)
        {
            if (_vm.IsExpanded) ApplyWideMaximize();
            else RefreshLimits();
        }
        ApplyVisibility();
    }

    private void OnMainPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_vm.NormalWindow)) { EndVisit(); RefreshLimits(); ApplyVisibility(); return; }
        if (e.PropertyName != nameof(_vm.IsTopmost)) return;
        ApplyTopmost(Drawer, _vm.IsTopmost);
        foreach (var hud in _huds.Values) ApplyTopmost(hud, _vm.IsTopmost);
    }

    private void ApplyTopmost(Window window, bool topmost)
    {
        window.Topmost = topmost;
        if (window.TryGetPlatformHandle()?.Handle is nint hwnd && hwnd != 0)
            _service.SetTopmost(hwnd, topmost);
    }

    private void OnGroupsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (PinnedHudViewModel group in e.OldItems)
                if (_huds.Remove(group, out var hud))
                {
                    hud.AllowClose = true;
                    hud.Close();
                }
        if (e.NewItems is not null)
            foreach (PinnedHudViewModel group in e.NewItems) ApplyHudDefaults(AddHud(group));
    }

    private PinnedHudWindow AddHud(PinnedHudViewModel group)
    {
        var hud = new PinnedHudWindow(group, _service) { Topmost = _vm.IsTopmost, WindowStartupLocation = WindowStartupLocation.Manual };
        _huds.Add(group, hud);
        hud.Closed += (_, _) => _huds.Remove(group);
        hud.Opened += (_, _) => PositionHud(hud);
        hud.SizeChanged += (_, _) => PositionHud(hud);
        hud.ScalingChanged += (_, _) => { FitHud(hud); PositionHud(hud); };
        hud.DragUpdated += (source, point) =>
        {
            var target = point is { } p ? DropTarget(source, p) : null;
            foreach (var other in _huds.Values) other.SetDropTarget(other == target && other != source);
        };
        hud.EntryDropped += (source, key, point, offset) =>
        {
            var target = DropTarget(source, point);
            if (target == source) return;
            var screen = source.Screens.ScreenFromPoint(point) ?? source.Screens.ScreenFromWindow(source);
            var desired = point - offset;
            if (screen is not null)
            {
                var size = PixelSize.FromSize(new Size(_vm.WindowSizes.HudWidth, _vm.WindowSizes.HudHeight > 0
                    ? _vm.WindowSizes.HudHeight : OverlayWindowSizes.MinHudHeight), screen.Scaling);
                desired = OverlayPlacement.Clamp(desired, size, screen.WorkingArea);
            }
            _vm.MoveHudEntry(source.ViewModel, key, target?.ViewModel, desired);
        };
        return hud;
    }

    private PinnedHudWindow? DropTarget(PinnedHudWindow source, PixelPoint point)
    {
        bool Contains(PinnedHudWindow w) => w.IsVisible && new PixelRect(w.Position,
            PixelSize.FromSize(w.ClientSize, w.RenderScaling)).Contains(point);
        return Contains(source) ? source : _huds.Values.LastOrDefault(Contains);
    }

    private void ReadCurrentSizes()
    {
        static int Dip(double value, int minimum) => Math.Max(minimum, (int)Math.Round(value));
        var d = Drawer.IsVisible ? Drawer.ClientSize : new Size(Drawer.Width, Drawer.Height);
        var h = Hud.IsVisible ? Hud.ClientSize : new Size(Hud.Width, Hud.Height);
        _vm.Options.SetSizes(new(Dip(d.Width, OverlayWindowSizes.MinDrawerWidth), Dip(d.Height, OverlayWindowSizes.MinDrawerHeight),
            Dip(h.Width, OverlayWindowSizes.MinHudWidth), Hud.SizeToContent == SizeToContent.Height ? 0 : Dip(h.Height, OverlayWindowSizes.MinHudHeight)));
    }

    private void OnScreensChanged(object? sender, EventArgs e)
    {
        if (_vm.IsExpanded) ApplyWideMaximize();
        else RefreshLimits();
        foreach (var hud in _huds.Values) PositionHud(hud);
    }

    private void ApplyWindowDefaults()
    {
        var style = _vm.Appearance;
        OverlayThemePalette.Apply(style, Drawer.Resources);
        Drawer.SetContentScale(style.ScalePercent / 100d);
        RefreshLimits();
        if (_vm.IsExpanded) ApplyWideMaximize();
        else ApplyDrawerSize();
        foreach (var hud in _huds.Values) ApplyHudDefaults(hud);
    }

    private void ApplyHudDefaults(PinnedHudWindow hud)
    {
        var style = _vm.Appearance;
        OverlayThemePalette.Apply(style, hud.Resources, hud: true);
        hud.SetContentScale(style.ScalePercent / 100d);
        FitHud(hud);
        var size = _vm.WindowSizes;
        hud.Width = Math.Clamp(size.HudWidth, hud.MinWidth, hud.MaxWidth);
        hud.SizeToContent = size.HudHeight == 0 ? SizeToContent.Height : SizeToContent.Manual;
        hud.Height = size.HudHeight == 0 ? double.NaN : Math.Clamp(size.HudHeight, hud.MinHeight, hud.MaxHeight);
        PositionHud(hud);
    }

    private void ApplyDisplayModeSize()
    {
        _restoreWidePos = null;
        _restoreWideSize = null;
        _boundsVersion++;
        Drawer.SetMaximizedChrome(false);
        if (Drawer.WindowState != WindowState.Normal) Drawer.WindowState = WindowState.Normal;
        RefreshLimits();
        ApplyDrawerSize();
        if (_vm.IsWideMode)
        {
            var screen = (!_vm.NormalWindow && _game.Width > 0 ? Drawer.Screens.ScreenFromBounds(_game) : null)
                ?? Drawer.Screens.ScreenFromWindow(Drawer) ?? Drawer.Screens.Primary;
            if (screen is not null)
            {
                var area = screen.WorkingArea;
                var pxSize = PixelSize.FromSize(new Size(Drawer.Width, Drawer.Height), screen.Scaling);
                int x = area.X + Math.Max(0, (area.Width - pxSize.Width) / 2);
                int y = area.Y + Math.Max(0, (area.Height - pxSize.Height) / 2);
                Drawer.Position = OverlayPlacement.Clamp(new PixelPoint(x, y), pxSize, area);
            }
        }
        RefreshDrawerScreenBoundsSnapshot();
    }

    private void ApplyNativeDrawerBounds(PixelRect target)
    {
        int version = ++_boundsVersion;
        void Apply()
        {
            if (version != _boundsVersion) return;
            if (Drawer.TryGetPlatformHandle()?.Handle is nint hwnd && hwnd != 0)
                _service.SetNativeBounds(hwnd, target);
        }
        Apply();
        Dispatcher.UIThread.Post(Apply, DispatcherPriority.Render);
    }

    private void ApplyWideMaximize()
    {
        var screen = Drawer.Screens.ScreenFromWindow(Drawer) ?? Drawer.Screens.Primary;

        if (_vm.IsExpanded)
        {
            _restoreWidePos ??= Drawer.Position;
            _restoreWideSize ??= Drawer.ClientSize.Width > 0 ? Drawer.ClientSize : new Size(Drawer.Width, Drawer.Height);
            Drawer.SetMaximizedChrome(true);
            if (screen is not null && (_vm.IsFullScreen ? screen.Bounds : screen.WorkingArea) is { Width: > 0, Height: > 0 } target)
            {
                double scaling = screen.Scaling > 0 ? screen.Scaling : Drawer.RenderScaling;
                if (scaling <= 0) scaling = 1.0;
                // 最大化期间放开 MaxWidth/MaxHeight，避免 Avalonia 的 WM_GETMINMAXINFO 按 WorkingArea 截断全屏尺寸。
                Drawer.MaxWidth = double.PositiveInfinity;
                Drawer.MaxHeight = double.PositiveInfinity;
                double dipW = Math.Max(Drawer.MinWidth, target.Width / scaling);
                double dipH = Math.Max(Drawer.MinHeight, target.Height / scaling);
                Drawer.Position = target.Position;
                Drawer.Width = dipW;
                Drawer.Height = dipH;
                _vm.UpdateWindowWidth(dipW);
                ApplyNativeDrawerBounds(target);
            }
            else
            {
                Drawer.WindowState = _vm.IsFullScreen ? WindowState.FullScreen : WindowState.Maximized;
            }
            RefreshDrawerScreenBoundsSnapshot();
            return;
        }

        Drawer.SetMaximizedChrome(false);
        if (Drawer.WindowState != WindowState.Normal) Drawer.WindowState = WindowState.Normal;
        RefreshLimits();
        var fallback = _vm.WindowSizes;
        double fallbackH = ResolveDrawerHeight(fallback.DrawerHeight, screen);
        double targetW = _restoreWideSize?.Width ?? Math.Max(1120, fallback.DrawerWidth);
        double targetH = _restoreWideSize?.Height ?? Math.Max(760, fallbackH);
        Drawer.Width = Math.Clamp(targetW, Drawer.MinWidth, Drawer.MaxWidth);
        Drawer.Height = Math.Clamp(targetH, Drawer.MinHeight, Drawer.MaxHeight);
        _vm.UpdateWindowWidth(Drawer.Width);
        if (screen is { WorkingArea: { Width: > 0, Height: > 0 } work })
        {
            double scaling = screen.Scaling > 0 ? screen.Scaling : Drawer.RenderScaling;
            if (scaling <= 0) scaling = 1.0;
            var pxSize = PixelSize.FromSize(new Size(Drawer.Width, Drawer.Height), scaling);
            var pos = _restoreWidePos is { } savedPos
                ? OverlayPlacement.Clamp(savedPos, pxSize, work)
                : OverlayPlacement.Clamp(new PixelPoint(
                    work.X + Math.Max(0, (work.Width - pxSize.Width) / 2),
                    work.Y + Math.Max(0, (work.Height - pxSize.Height) / 2)), pxSize, work);
            Drawer.Position = pos;
            ApplyNativeDrawerBounds(new PixelRect(pos, pxSize));
        }
        _restoreWidePos = null;
        _restoreWideSize = null;
        RefreshDrawerScreenBoundsSnapshot();
    }

    private void ApplyDrawerSize()
    {
        var size = _vm.WindowSizes;
        var screen = ResolveDrawerScreen();
        _needsScreenHeightOnOpen = size.DrawerHeight == 0 && screen is null;
        double compactH = ResolveDrawerHeight(size.DrawerHeight, screen);
        double targetW = _vm.IsWideMode ? Math.Max(1120, size.DrawerWidth) : size.DrawerWidth;
        double targetH = _vm.IsWideMode ? Math.Max(760, compactH) : compactH;
        Drawer.Width = Math.Clamp(targetW, Drawer.MinWidth, Drawer.MaxWidth);
        Drawer.Height = Math.Clamp(targetH, Drawer.MinHeight, Drawer.MaxHeight);
        _vm.UpdateWindowWidth(Drawer.Width);
        RefreshDrawerScreenBoundsSnapshot();
    }

    private Avalonia.Platform.Screen? ResolveDrawerScreen()
    {
        var gameScreen = _game.Width > 0 ? Drawer.Screens.ScreenFromBounds(_game) : null;
        return (_vm.NormalWindow || _vm.IsWideMode ? Drawer.Screens.ScreenFromWindow(Drawer) : gameScreen)
            ?? Drawer.Screens.ScreenFromWindow(Drawer)
            ?? Drawer.Screens.Primary
            ?? Drawer.Screens.All.FirstOrDefault();
    }

    private double ResolveDrawerHeight(int configuredHeight, Avalonia.Platform.Screen? screen = null)
    {
        screen ??= ResolveDrawerScreen();
        return screen is { WorkingArea.Height: > 0 }
            ? OverlayWindowSizes.ResolveDrawerHeight(configuredHeight, screen.WorkingArea.Height, screen.Scaling)
            : (configuredHeight > 0 ? configuredHeight : OverlayWindowSizes.FallbackDrawerHeight);
    }

    private void RefreshLimits()
    {
        if (!_vm.IsExpanded)
        {
            Fit(Drawer, ResolveDrawerScreen(),
                OverlayWindowSizes.MinDrawerWidth, OverlayWindowSizes.MinDrawerHeight);
        }
        foreach (var hud in _huds.Values) FitHud(hud);
    }

    private void FitHud(PinnedHudWindow hud)
    {
        var hudScreen = hud.ViewModel.Position is { } p ? hud.Screens.All.MinBy(s => DistanceTo(p, s.WorkingArea))
            : !_vm.NormalWindow && _game.Width > 0 ? hud.Screens.ScreenFromBounds(_game) : null;
        Fit(hud, hudScreen ?? hud.Screens.ScreenFromWindow(hud) ?? hud.Screens.Primary,
            OverlayWindowSizes.MinHudWidth, OverlayWindowSizes.MinHudHeight);
    }

    private static void Fit(Window window, Avalonia.Platform.Screen? screen, int minWidth, int minHeight)
    {
        if (screen is null || screen.WorkingArea.Width <= 0 || screen.WorkingArea.Height <= 0) return;
        double width = Math.Max(1, Math.Floor(screen.WorkingArea.Width / screen.Scaling));
        double height = Math.Max(1, Math.Floor(screen.WorkingArea.Height / screen.Scaling));
        window.MinWidth = Math.Min(minWidth, width); window.MinHeight = Math.Min(minHeight, height);
        window.MaxWidth = width; window.MaxHeight = height;
    }

    internal void PrepareForLaunch()
    {
        _trayOverride = true;
        Drawer.SetExplicitVisit(true);
        Drawer.ShowActivated = true;
        Drawer.Opened += ActivateOnFirstOpen;
    }
    private void ActivateOnFirstOpen(object? sender,EventArgs e)
    {
        Drawer.Opened -= ActivateOnFirstOpen;
        OpenFromTray();
        Drawer.ShowActivated = false; // Later automatic game-follow shows must not take keyboard focus.
    }
    private void EndVisit()
    {
        _trayOverride = _visitActivated = false;
        if (Drawer.ExplicitVisit) Drawer.SetExplicitVisit(false);
    }
    public void OpenFromTray()
    {
        _wantDrawer = _trayOverride = true;
        Drawer.SetExplicitVisit(true);
        if (Drawer.WindowState == WindowState.Minimized) Drawer.WindowState = WindowState.Normal;
        ApplyVisibility();
        Drawer.Activate();
        _visitActivated |= Drawer.IsActive;
    }

    private void ApplyVisibility()
    {
        if (DisplayAllowed && _wantDrawer)
        {
            if (!Drawer.IsVisible) Drawer.Show();
        }
        else if (Drawer.IsVisible) { Drawer.EndSearch(); Drawer.Hide(); }
        RefreshDrawerScreenBoundsSnapshot();
        RefreshHuds();
    }

    private void RefreshHuds()
    {
        foreach (var hud in _huds.Values)
        {
            if (DisplayAllowed && !_vm.HudHidden && hud.ViewModel.HasAnyContent)
            {
                if (!hud.IsVisible) hud.Show();
                PositionHud(hud);
            }
            else if (hud.IsVisible) { hud.CancelEntryDrag(); hud.Hide(); }
        }
    }

    private void PositionHud(PinnedHudWindow hud)
    {
        if (!hud.IsVisible || hud.Screens.All.Count == 0 || _service.IsMovingHud(hud.TryGetPlatformHandle()?.Handle ?? 0)) return;
        var saved = hud.ViewModel.Position;
        var screen = saved is { } p
            ? hud.Screens.All.MinBy(s => DistanceTo(p, s.WorkingArea))!
            : (!_vm.NormalWindow && _game.Width > 0 ? hud.Screens.ScreenFromBounds(_game) : Drawer.Screens.ScreenFromWindow(Drawer))
                ?? hud.Screens.Primary ?? hud.Screens.All[0];
        PixelRect area = screen.WorkingArea;
        var origin = !_vm.NormalWindow && _game.Width > 0 ? _game.Position : area.Position;
        var desired = saved ?? new PixelPoint(origin.X + OverlayPlacement.Px(16, screen.Scaling),
                                               origin.Y + OverlayPlacement.Px(72, screen.Scaling));
        double hudWidth = hud.Bounds.Width > 0 ? hud.Bounds.Width : (hud.ClientSize.Width > 0 ? hud.ClientSize.Width : hud.Width);
        double hudHeight = hud.Bounds.Height > 0 ? hud.Bounds.Height : (hud.ClientSize.Height > 0 ? hud.ClientSize.Height : OverlayWindowSizes.MinHudHeight);
        var size = PixelSize.FromSize(new Size(hudWidth, hudHeight), screen.Scaling);
        var clamped = OverlayPlacement.Clamp(desired, size, area);
        if (hud.Position != clamped) hud.Position = clamped;
    }

    private void OnDrawerBoundsPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty ||
            e.Property == TopLevel.ClientSizeProperty ||
            e.Property == Visual.BoundsProperty ||
            e.Property == Avalonia.Layout.Layoutable.WidthProperty ||
            e.Property == Avalonia.Layout.Layoutable.HeightProperty ||
            e.Property == Window.WindowStateProperty)
        {
            RefreshDrawerScreenBoundsSnapshot();
        }
    }

    private void OnDrawerPositionChanged(object? sender, PixelPointEventArgs e) =>
        RefreshDrawerScreenBoundsSnapshot();

    private ShelfScreenRect? RefreshDrawerScreenBoundsSnapshot()
    {
        Dispatcher.UIThread.VerifyAccess();
        ShelfScreenRect? snapshot = null;
        if (!_drawerClosed && Drawer.IsVisible && Drawer.WindowState != WindowState.Minimized)
        {
            double scale = Drawer.RenderScaling > 0 ? Drawer.RenderScaling : 1.0;
            Size logical = Drawer.ClientSize.Width > 0 && Drawer.ClientSize.Height > 0
                ? Drawer.ClientSize
                : new Size(Drawer.Width, Drawer.Height);
            var px = PixelSize.FromSize(logical, scale);
            if (px.Width > 0 && px.Height > 0)
                snapshot = new ShelfScreenRect(Drawer.Position.X, Drawer.Position.Y, px.Width, px.Height);
        }

        lock (_drawerBoundsLock)
            _cachedDrawerScreenBounds = snapshot;
        return snapshot;
    }

    internal ShelfScreenRect? TryGetDrawerScreenBounds()
    {
        if (Dispatcher.UIThread.CheckAccess())
            return RefreshDrawerScreenBoundsSnapshot();

        lock (_drawerBoundsLock)
            return _cachedDrawerScreenBounds;
    }

    internal async Task RunWithTemporaryDrawerHideAsync(Func<Task> action)
    {
        bool wasVisible = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_drawerClosed || !Drawer.IsVisible) return false;
            Drawer.Hide();
            RefreshDrawerScreenBoundsSnapshot();
            return true;
        });

        try
        {
            await action().ConfigureAwait(false);
        }
        finally
        {
            if (wasVisible)
            {
                try
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (!_drawerClosed && DisplayAllowed && _wantDrawer && !Drawer.IsVisible)
                        {
                            bool prevActivated = Drawer.ShowActivated;
                            Drawer.ShowActivated = false;
                            try { Drawer.Show(); }
                            finally
                            {
                                Drawer.ShowActivated = prevActivated;
                                RefreshDrawerScreenBoundsSnapshot();
                            }
                        }
                    });
                }
                catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException)
                {
                }
            }
        }
    }

    private static double DistanceTo(PixelPoint point, PixelRect rect)
    {
        double dx = (double)point.X - Math.Clamp(point.X, rect.X, rect.Right - 1);
        double dy = (double)point.Y - Math.Clamp(point.Y, rect.Y, rect.Bottom - 1);
        return dx * dx + dy * dy;
    }
}
