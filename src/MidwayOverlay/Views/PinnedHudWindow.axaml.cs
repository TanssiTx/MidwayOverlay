using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using MidwayOverlay.Contracts;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class PinnedHudWindow : Window
{
    private readonly IWindowOverlayService _windowService;
    private nint _hwnd;
    private IPointer? _entryPointer;
    private PixelPoint _pressAt;
    private string? _entryKey;
    private bool _dragging;
    private Cursor? _dragCursor;
    private readonly string? _dragInstructions;
    internal bool AllowClose { get; set; }
    internal event Action<PinnedHudWindow, PixelPoint?>? DragUpdated;
    internal event Action<PinnedHudWindow, string, PixelPoint, PixelPoint>? EntryDropped;

    public PinnedHudViewModel ViewModel { get; }
    internal void SetContentScale(double scale) => ContentScale.LayoutTransform = new Avalonia.Media.ScaleTransform(scale, scale);

    public PinnedHudWindow()
        : this(new PinnedHudViewModel(), new Services.NoOpWindowOverlayService())
    {
    }

    public PinnedHudWindow(PinnedHudViewModel viewModel, IWindowOverlayService windowService)
    {
        ViewModel = viewModel;
        _windowService = windowService;
        DataContext = viewModel;

        InitializeComponent();
        _dragInstructions = DragHint.Text;

        AttachNative();
        Opened += OnWindowOpened;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
        HudDragHeader.PointerPressed += OnHeaderPointerPressed;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        PointerMoved += OnEntryMoved;
        PointerReleased += OnEntryReleased;
        PointerCaptureLost += (_, _) => CancelEntryDrag();
        Deactivated += (_, _) => CancelEntryDrag();
        PointerPressed += (_, e) => { if (_entryPointer is not null && e.GetCurrentPoint(this).Properties.IsRightButtonPressed) CancelEntryDrag(); };
        KeyDown += (_, e) => { if (_entryPointer is not null && e.Key == Key.Escape) { CancelEntryDrag(); e.Handled = true; } };
    }

    private void OnWindowOpened(object? sender, EventArgs e) => AttachNative();

    private void AttachNative()
    {
        nint? handle = TryGetPlatformHandle()?.Handle;
        if (handle is { } validHandle && validHandle != 0)
        {
            _hwnd = validHandle;
            _windowService.ConnectHud(this, SaveMovedPosition);
        }
        ApplyClickThroughState();
    }

    private void SaveMovedPosition(PixelPoint desired)
    {
        var screen = Screens.ScreenFromWindow(this);
        var visible = screen is null ? desired : OverlayPlacement.Clamp(desired, PixelSize.FromSize(ClientSize, RenderScaling), screen.WorkingArea);
        if (visible != Position) Position = visible;
        ViewModel.RememberPosition(visible);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PinnedHudViewModel.IsClickThroughLocked))
        {
            ApplyClickThroughState();
        }
    }

    private void ApplyClickThroughState()
    {
        bool locked = ViewModel.IsClickThroughLocked;
        if (locked) CancelEntryDrag();
        else DragHint.Text = _dragInstructions;
        CanResize = !locked;
        IsHitTestVisible = !locked;
        if (_hwnd != 0)
        {
            _windowService.SetClickThrough(_hwnd, locked);
        }
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!ViewModel.IsClickThroughLocked && !IsButton(e.Source) && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private static bool IsButton(object? source) => source is Button || source is Visual visual && visual.FindAncestorOfType<Button>() is not null;
    // 无边框挂件的客户区原点就是窗口位置。与跨窗命中测试一起使用屏幕物理像素。
    private PixelPoint ScreenPoint(PointerEventArgs e) => Position + PixelPoint.FromPoint(e.GetPosition(this), RenderScaling);

    private void OnEntryPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel.IsClickThroughLocked || IsButton(e.Source) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _entryKey = (sender as Control)?.DataContext switch
        {
            PinnedRecipeItemViewModel recipe => recipe.Key,
            PinnedBonusTipViewModel bonus => bonus.Key,
            _ => null
        };
        if (_entryKey is null) return;
        if (!_windowService.BeginHudDrag(_hwnd))
        {
            DragHint.Text = "未能取得拖动焦点，请重新点击条目。";
            _entryKey = null;
            return;
        }
        DragHint.Text = _dragInstructions;
        _pressAt = ScreenPoint(e);
        _entryPointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnEntryMoved(object? sender, PointerEventArgs e)
    {
        if (_entryPointer != e.Pointer) return;
        var at = ScreenPoint(e);
        if (!_dragging)
        {
            if (Math.Max(Math.Abs(at.X - _pressAt.X), Math.Abs(at.Y - _pressAt.Y)) < 5 * RenderScaling) return;
            _dragging = true;
            Cursor = _dragCursor ??= new Cursor(StandardCursorType.SizeAll);
        }
        DragUpdated?.Invoke(this, at);
    }

    private void OnEntryReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_entryPointer != e.Pointer) return;
        var at = ScreenPoint(e);
        string? key = _dragging && e.InitialPressMouseButton == MouseButton.Left ? _entryKey : null;
        CancelEntryDrag();
        if (key is not null)
        {
            int grip = (int)Math.Round(16 * RenderScaling);
            EntryDropped?.Invoke(this, key, at, new(grip, grip));
        }
        e.Handled = true;
    }

    internal void SetDropTarget(bool active) => HudShell.Classes.Set("drop-target", active);

    internal void CancelEntryDrag()
    {
        var pointer = _entryPointer;
        if (pointer is null) return;
        _entryPointer = null;
        _entryKey = null;
        _dragging = false;
        Cursor = null;
        if (pointer.Captured == this) pointer.Capture(null);
        _windowService.EndHudDrag(_hwnd);
        DragUpdated?.Invoke(this, null);
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (AllowClose) return;
        e.Cancel = true;
        CancelEntryDrag();
        if (!ViewModel.IsClickThroughLocked) ViewModel.CloseGroupCommand.Execute(null);
        else Hide();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        CancelEntryDrag();
        _dragCursor?.Dispose();
        _windowService.DisconnectHud(this);
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }
}
