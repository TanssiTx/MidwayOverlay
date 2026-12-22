using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.ComponentModel;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class OverlayDrawerWindow : Window
{
    private readonly IWindowOverlayService _windowService;
    private nint _hwnd;
    private bool _keyboardPageOpen;

    public MainOverlayViewModel ViewModel { get; }
    internal void SetContentScale(double scale) => ContentScale.LayoutTransform = new Avalonia.Media.ScaleTransform(scale, scale);
    internal void SetMaximizedChrome(bool maximized)
    {
        PanelShellBorder.Margin = maximized ? new Avalonia.Thickness(0) : new Avalonia.Thickness(4);
        if (maximized) PanelShellBorder.CornerRadius = new Avalonia.CornerRadius(0);
        else PanelShellBorder.ClearValue(Border.CornerRadiusProperty);
        ResizeGripIcon.IsVisible = !maximized;
        CanResize = !maximized;
    }
    public event EventHandler? InstallGsiRequested;
    public event EventHandler? RecheckGsiRequested;
    public event EventHandler? QuitRequested;
    internal event Action? MoveDragStarted;
    internal async Task ShowWebsiteAsync(BuildPlan? plan=null,MatchReport? report=null,int? slot=null)
    {
        try
        {
            using var vm=ViewModel.WebsiteDraft(plan,report,slot);
            await new WebsitePublishWindow { DataContext=vm }.ShowDialog(this);
        }
        catch(Exception e) when(e is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { ViewModel.OperationNotice="无法打开网站发布页："+e.Message; }
    }

    public OverlayDrawerWindow()
        : this(null!, null!)
    {
    }

    public OverlayDrawerWindow(MainOverlayViewModel viewModel, IWindowOverlayService windowService)
    {
        ViewModel = viewModel;
        _windowService = windowService;
        DataContext = viewModel;

        InitializeComponent();

        Opened += OnWindowOpened;
        TitleBarDragArea.PointerPressed += OnTitleBarPointerPressed;
        ShopDetailScroll.DataContextChanged += (_, _) => ShopDetailScroll.ScrollToHome();
        // 提醒和手录区可独立滚动；窄窗也留下一张可读的装备卡片。
        ShopListColumn.SizeChanged += (_, e) => ShopToolsScroll.MaxHeight = Math.Max(0, e.NewSize.Height - 128);
        foreach (var strip in new[] { QuickComponentsScroll, OwnedUpgradesScroll, HeroSectionScroll })
            strip.AddHandler(PointerWheelChangedEvent, OnHorizontalWheel, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnAnyGotFocus, RoutingStrategies.Bubble);
        AddHandler(LostFocusEvent, OnAnyLostFocus, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnDrawerKeyDown, RoutingStrategies.Tunnel);
        OptionsPane.InstallGsiRequested += (_, _) => InstallGsiRequested?.Invoke(this, EventArgs.Empty);
        OptionsPane.CopyGsiLaunchOptionRequested += (_, _) => CopyGsiLaunchOption();
        foreach (var pane in new Control[] { OptionsPane, BuildPane, ReportsPane, CodexPane })
            pane.AddHandler(PointerPressedEvent, (_, _) => EnablePageInput(), RoutingStrategies.Tunnel);
        SizeChanged += (_, e) => ViewModel?.UpdateWindowWidth(e.NewSize.Width);
        PanelShellBorder.SizeChanged += (_, e) =>
        {
            // 按内容缩放后的实际可用宽度折叠标题文字，保留按钮与状态指示。
            bool roomy = e.NewSize.Width >= 330;
            GsiStatusLabel.IsVisible = HeroSummaryLabel.IsVisible = FooterVersion.IsVisible = roomy;
            ModeTitleLabel.IsVisible = FollowTitleLabel.IsVisible = e.NewSize.Width >= 300;
        };
        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnSectionChanged;
            Closed += (_, _) => viewModel.PropertyChanged -= OnSectionChanged;
            SyncResponsiveLayout(viewModel.IsWideLayout);
        }
        Deactivated += (_, _) => { ViewModel?.Options.CancelRecording(); if (!_keyboardPageOpen) EndSearch(); };
        Closed += (_, _) => ViewModel?.Options.CancelRecording();
    }

    private void OnSectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainOverlayViewModel.NormalWindow) or nameof(MainOverlayViewModel.IsTopmost))
        {
            RestoreClickPolicy();
            return;
        }
        if (e.PropertyName == nameof(MainOverlayViewModel.IsWideLayout))
        {
            SyncResponsiveLayout(ViewModel.IsWideLayout);
            return;
        }
        if (e.PropertyName != nameof(MainOverlayViewModel.IsInputPage) || _keyboardPageOpen == ViewModel.IsInputPage) return;
        _keyboardPageOpen = ViewModel.IsInputPage;
        if (_keyboardPageOpen) EnablePageInput();
        else EndSearch();
    }

    private void SyncResponsiveLayout(bool wide)
    {
        if (wide)
        {
            ShopSplitGrid.ColumnDefinitions = new ColumnDefinitions("1.08*,10,*");
            ShopSplitGrid.RowDefinitions = new RowDefinitions("*");
            Grid.SetRow(ShopListColumn, 0);
            Grid.SetColumn(ShopListColumn, 0);
            Grid.SetRow(ShopDetailHost, 0);
            Grid.SetColumn(ShopDetailHost, 2);
            ShopDetailHost.Margin = new Avalonia.Thickness(0);
            ShopDetailScroll.MaxHeight = double.PositiveInfinity;
        }
        else
        {
            ShopSplitGrid.ColumnDefinitions = new ColumnDefinitions("*");
            ShopSplitGrid.RowDefinitions = new RowDefinitions("*,Auto");
            Grid.SetRow(ShopListColumn, 0);
            Grid.SetColumn(ShopListColumn, 0);
            Grid.SetRow(ShopDetailHost, 1);
            Grid.SetColumn(ShopDetailHost, 0);
            ShopDetailHost.Margin = new Avalonia.Thickness(0, 6, 0, 0);
            ShopDetailScroll.MaxHeight = 164;
        }
    }

    private void EnablePageInput()
    {
        if (!ViewModel.IsInputPage || _hwnd == 0 || !_windowService.IsSupported || !IsVisible) return;
        _windowService.SetNoActivate(_hwnd, false);
        if (!IsActive) Activate();
    }

    private void OnInstallGsiClick(object? sender, RoutedEventArgs e) => InstallGsiRequested?.Invoke(this, e);
    private void OnRecheckGsiClick(object? sender, RoutedEventArgs e) => RecheckGsiRequested?.Invoke(this, e);
    private void OnQuitClick(object? sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, e);
    private void OnCopyGsiArgClick(object? sender, RoutedEventArgs e) => CopyGsiLaunchOption();
    private void OnOpenOnlineGuideClick(object? sender, RoutedEventArgs e)
        => CodexBrowserView.LaunchGuide(sender as Button);

    private static void OnHorizontalWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not ScrollViewer strip || Math.Abs(e.Delta.Y) < 0.001 || strip.Extent.Width <= strip.Viewport.Width) return;
        double nextX = Math.Clamp(strip.Offset.X - e.Delta.Y * 42d, 0, strip.Extent.Width - strip.Viewport.Width);
        strip.Offset = new Avalonia.Vector(nextX, strip.Offset.Y);
        e.Handled = true;
    }
    private async void CopyGsiLaunchOption()
    {
        try
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(Services.GsiConfigInstaller.LaunchOption);
                ViewModel?.NotifyGsiLaunchOptionCopied();
                return;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"复制启动参数失败：{ex.Message}");
        }
        if (ViewModel is not null)
            ViewModel.OperationNotice = $"复制失败，请手动输入：{Services.GsiConfigInstaller.LaunchOption}";
    }

    private bool IsAnyTextBoxFocused => FocusManager?.GetFocusedElement() is TextBox;

    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_hwnd == 0 || !_windowService.IsSupported || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Avalonia.Visual v && v.FindAncestorOfType<TextBox>(includeSelf: true) is { } tb)
        {
            _windowService.SetNoActivate(_hwnd, false);
            Activate();
            tb.Focus();
        }
    }

    public void EndSearch()
    {
        ViewModel?.Options.CancelRecording();
        if (IsAnyTextBoxFocused || OptionsPane.IsKeyboardFocusWithin ||
            BuildPane.IsKeyboardFocusWithin || ReportsPane.IsKeyboardFocusWithin || CodexPane.IsKeyboardFocusWithin ||
            SouvenirsPane.IsKeyboardFocusWithin || AugmentsPane.IsKeyboardFocusWithin || EncountersPane.IsKeyboardFocusWithin)
            FocusManager?.ClearFocus();
        if (_hwnd != 0) _windowService.SetNoActivate(_hwnd, PreserveGameFocus);
    }

    internal bool ExplicitVisit { get; private set; }
    internal void SetExplicitVisit(bool enabled)
    {
        ExplicitVisit=enabled;
        RestoreClickPolicy();
    }
    private bool _hasGameWindow;
    internal bool DesktopBehavior => ViewModel.NormalWindow || !_hasGameWindow;
    internal void SetGameWindowPresent(bool present)
    {
        if (_hasGameWindow == present) return;
        _hasGameWindow = present;
        RestoreClickPolicy();
    }
    private bool PreserveGameFocus => !ExplicitVisit && !DesktopBehavior && ViewModel.IsTopmost;

    private void RestoreClickPolicy()
    {
        if (_hwnd != 0)
            _windowService.SetNoActivate(_hwnd, PreserveGameFocus &&
                !ViewModel.IsInputPage && !IsAnyTextBoxFocused);
    }

    public bool CaptureRegisteredShortcut(OverlayHotkey key, bool drawerIsForeground)
    {
        if (!ViewModel.IsOptionsTab || !ViewModel.Options.IsRecording) return false;
        // 焦点切离与 WM_HOTKEY 可能先后到达。此时结束录制，既不读取其他应用的按键，也不执行旧操作。
        if (!IsVisible || !drawerIsForeground) { ViewModel.Options.CancelRecording(); return true; }
        return ViewModel.Options.Capture(key);
    }

    public void BeginEquipmentSearch()
    {
        if (!ViewModel.ShowSearchShortcut || IsAnyTextBoxFocused || ViewModel.IsHeroPickerOpen || ViewModel.Options.Updates.DialogOpen) return;
        if (_hwnd != 0 && _windowService.IsSupported)
        {
            _windowService.SetNoActivate(_hwnd, false);
            Activate();
        }
        if (ViewModel.IsSouvenirsTab)
        {
            SouvenirsViewControl.FocusSearchBox();
            return;
        }
        if (ViewModel.IsAugmentsTab)
        {
            AugmentsViewControl.FocusSearchBox();
            return;
        }
        ViewModel.SwitchSectionCommand.Execute("Shop");
        EquipmentSearchBox.Focus();
        EquipmentSearchBox.SelectAll();
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        nint? handle = TryGetPlatformHandle()?.Handle;
        if (handle is { } validHandle && validHandle != 0)
        {
            _hwnd = validHandle;
            _windowService.AttachDrawer(_hwnd);
            RestoreClickPolicy();
        }
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Button || e.Source is Avalonia.Visual source && source.FindAncestorOfType<Button>() is not null) return;
        if (ViewModel.IsWideMode && e.ClickCount == 2)
        {
            ViewModel.ToggleWideMaximizeCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (ViewModel.IsFullScreen || ViewModel.IsWideMaximized) return;
        MoveDragStarted?.Invoke();
        BeginMoveDrag(e);
    }

    private void OnAnyGotFocus(object? sender, GotFocusEventArgs e)
    {
        if (_hwnd != 0 && e.Source is TextBox)
        {
            _windowService.SetSlashSearchEnabled(false);
            _windowService.SetNoActivate(_hwnd, false);
        }
    }

    private void OnAnyLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_hwnd != 0 && e.Source is TextBox && !ViewModel.IsInputPage)
        {
            _windowService.SetSlashSearchEnabled(ViewModel.ShowSearchShortcut);
            RestoreClickPolicy();
        }
    }

    private void OnDrawerKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel.Options.Updates.DialogOpen)
        {
            if (e.Key == Key.Escape && !ViewModel.Options.Updates.Busy)
            {
                ViewModel.Options.Updates.DismissCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }
        if (!ViewModel.Options.IsRecording)
        {
            if (OverlayHotkey.TryFromInput(e.KeyModifiers, e.Key, out var chord) &&
                !_windowService.IsShortcutRegistered(chord))
            {
                var keys = ViewModel.Shortcuts;
                System.Windows.Input.ICommand? command =
                    chord == keys.EffectiveFullScreen && ViewModel.IsWideMode ? ViewModel.ToggleFullScreenCommand :
                    chord == keys.EffectiveWideMode ? ViewModel.ToggleWideModeCommand :
                    chord == keys.EffectiveTopmost ? ViewModel.ToggleTopmostCommand :
                    chord == keys.EffectiveHudVisibility ? ViewModel.ToggleHudVisibilityCommand :
                    chord == keys.EffectiveShopShelfScan ? ViewModel.ScanShopShelfNowCommand : null;
                if (command is not null) { command.Execute(null); e.Handled = true; return; }
            }
        }
        if (e.Key == Key.Escape && ViewModel.IsEncounterGroup && ViewModel.Encounters.TryCloseModal())
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && ViewModel.IsHeroPickerOpen && !ViewModel.Options.IsRecording)
        {
            ViewModel.IsHeroPickerOpen = false;
            if (!ViewModel.IsInputPage) EndSearch();
            e.Handled = true; return;
        }
        if (ViewModel.IsWorkspaceTab || ViewModel.IsCodexTab)
        {
            if (e.Key == Key.Escape && !this.GetVisualDescendants().OfType<ComboBox>().Any(c => c.IsDropDownOpen))
            {
                e.Handled = true;
                if (ViewModel.IsBuildTab && ViewModel.Builds.CloseSubpage() ||
                    ViewModel.IsReportsTab && ViewModel.Reports.CloseSubpage()) return;
                ViewModel.SwitchSectionCommand.Execute("Shop");
            }
            return;
        }
        if (ViewModel.IsOptionsTab)
        {
            var options = ViewModel.Options;
            if (options.IsRecording)
            {
                e.Handled = true;
                if (e.Key == Key.Escape) { options.CancelRecording(); return; }
                if (e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt) return;
                if (!OverlayHotkey.TryFromInput(e.KeyModifiers, e.Key, out var key)) options.InvalidRecording();
                // 已注册的组合由本窗口的 WM_HOTKEY 完成录入，避免同一击键也触发旧操作。
                else if (!_windowService.IsShortcutRegistered(key)) options.Capture(key);
                return;
            }
            if (e.Key == Key.Escape && !OptionsPane.HasOpenPicker)
            {
                ViewModel.LeaveOptions();
                e.Handled = true;
            }
            return;
        }
        if (ViewModel.ShowSearchShortcut && !IsAnyTextBoxFocused && !ViewModel.IsHeroPickerOpen &&
            OverlayHotkey.TryFromInput(e.KeyModifiers, e.Key, out var search) && search == ViewModel.Shortcuts.EffectiveSearch)
        {
            BeginEquipmentSearch();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            EndSearch();
            if (ViewModel.IsSouvenirsTab && ViewModel.Souvenirs.HasQuery)
            {
                ViewModel.Souvenirs.Query = string.Empty;
                e.Handled = true;
                return;
            }
            if (ViewModel.IsAugmentsTab && ViewModel.Augments.HasQuery)
            {
                ViewModel.Augments.Query = string.Empty;
                e.Handled = true;
                return;
            }
            if (ViewModel.IsShopTab && ViewModel.IsShopShelfOpen)
            {
                ViewModel.IsShopShelfOpen = false;
                e.Handled = true;
                return;
            }
            if (ViewModel.IsStagesTab && ViewModel.Encounters.HasStageQuery)
            {
                ViewModel.Encounters.StageQuery = string.Empty;
                e.Handled = true;
                return;
            }
            if (ViewModel.IsBossesTab && ViewModel.Encounters.HasBossQuery)
            {
                ViewModel.Encounters.BossQuery = string.Empty;
                e.Handled = true;
                return;
            }
            if (ViewModel.IsIntermissionTab && ViewModel.Encounters.HasIntermissionQuery)
            {
                ViewModel.Encounters.IntermissionQuery = string.Empty;
                e.Handled = true;
                return;
            }
            if (ViewModel.HasEquipmentQuery)
            {
                ViewModel.EquipmentQuery = string.Empty;
                e.Handled = true;
                return;
            }

            if (ViewModel.HasReverseLookup)
            {
                ViewModel.ClearReverseLookup();
                e.Handled = true;
                return;
            }

            ViewModel.RequestHideDrawerCommand.Execute(null);
            e.Handled = true;
        }
    }
}
