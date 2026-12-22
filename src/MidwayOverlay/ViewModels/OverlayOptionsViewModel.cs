using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Models;

namespace MidwayOverlay.ViewModels;

public sealed partial class ShortcutBindingViewModel(string id, string label, Action changed) : ObservableObject
{
    public string Id { get; } = id;
    public string Label { get; } = label;
    public IReadOnlyList<string> Modifiers { get; } = id is "FullScreen" or "Search"
        ? [OverlayHotkey.NoModifier, .. OverlayHotkey.ModifierNames] : OverlayHotkey.ModifierNames;
    public IReadOnlyList<string> Keys => OverlayHotkey.KeyNames;
    public string ModifierName => $"{Label}的修饰键";
    public string KeyName => $"{Label}的按键";
    public string RecordName => $"录入{Label}快捷键";
    [ObservableProperty] private string _modifier = "";
    [ObservableProperty] private string _key = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RecordLabel))] private bool _isRecording;
    public string RecordLabel => IsRecording ? "取消录制" : "按键绑定";
    public OverlayHotkey Chord => new(Modifier, Key);
    internal void Set(OverlayHotkey chord) { Modifier = chord.Modifier; Key = chord.Key; }
    partial void OnModifierChanged(string value) => changed();
    partial void OnKeyChanged(string value) => changed();
}

/// <summary>选项页编辑的是草稿；只有保存才影响实际热键、窗口和偏好。</summary>
public sealed partial class OverlayOptionsViewModel : ObservableObject
{
    private readonly Func<OverlayShortcuts, OverlayAnchorSide, OverlayStyleSettings, OverlayWindowSizes, string?> _apply;
    public IReadOnlyList<ShortcutBindingViewModel> Bindings { get; }
    public OverlayOptionsViewModel(Func<OverlayShortcuts, OverlayAnchorSide, OverlayStyleSettings, OverlayWindowSizes, string?> apply)
    {
        _apply = apply;
        Bindings = [Row("Drawer", "显示或收起主窗口"), Row("Hud", "锁定或解锁挂件"), Row("Wide", "切换紧凑与宽屏"),
            Row("Search", "快速搜索装备"), Row("Topmost", "切换窗口置顶"), Row("FullScreen", "进入或退出全屏（宽屏）"),
            Row("HudVisibility", "隐藏或显示全部挂件"), Row("ShopShelfScan", "立即扫描商店货架")];
        ShortcutBindingViewModel Row(string id, string label) => new(id, label, () =>
        { SetFeedback(""); SaveCommand.NotifyCanExecuteChanged(); });
    }
    private OverlayShortcuts _saved = OverlayShortcuts.Default;
    private OverlayAnchorSide _savedAnchor;
    private OverlayStyleSettings _savedStyle = OverlayStyleSettings.Default;
    private OverlayWindowSizes _savedSizes = OverlayWindowSizes.Default;
    private bool _savedCapture;
    private bool _savedReplay;
    [ObservableProperty] private bool _verifyReplaySettlement;
    [ObservableProperty] private string _replayStatus = "已关闭";
    internal void SyncSavedReplay(bool enabled) => VerifyReplaySettlement = _savedReplay = enabled;
    internal event Action? ReplayFolderRequested;
    [RelayCommand] private void OpenReplayFolder() => ReplayFolderRequested?.Invoke();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanChangeCapture))] private bool _autoCaptureGameCache;
    [ObservableProperty] private string _captureStatus = "已关闭";
    [ObservableProperty] private string _captureReadiness = "开局前请安装联动配置，并在 Steam 原有启动选项后添加 -gamestateintegration。";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowGsiUnavailableHint), nameof(GsiDockTooltip), nameof(AutoCaptureTooltip))]
    private bool _isGsiLaunchAvailable;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanChangeCapture), nameof(AutoCaptureTooltip))]
    private bool _canStartCapture;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AutoCaptureTooltip))] private string _captureReason = "";
    public bool CanChangeCapture => CanStartCapture || AutoCaptureGameCache || _savedCapture;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GsiDockTooltip), nameof(AutoCaptureTooltip))]
    private string _gsiUnavailableReason = "";
    public bool ShowGsiUnavailableHint => !IsGsiLaunchAvailable;
    public string GsiDockTooltip => IsGsiLaunchAvailable ? "进入 Dota 2 前台时自动对齐窗口位置" : GsiUnavailableReason;
    public string AutoCaptureTooltip => CanStartCapture
        ? "对局结束或打开赛后结算页时，自动从本机 Steam 缓存或同场录像归档完整战报，无需额外配置账号。"
        : CaptureReason;
    public bool CaptureActive => _savedCapture;
    public void UpdateGsiLaunchAvailability(bool available, string reason, bool canCapture, string captureReason)
    {
        IsGsiLaunchAvailable = available;
        GsiUnavailableReason = reason;
        CanStartCapture = canCapture;
        CaptureReason = captureReason;
    }
    public void SyncAutoCaptureState(bool enabled, string status)
    {
        _savedCapture = enabled;
        AutoCaptureGameCache = enabled;
        CaptureStatus = status;
        OnPropertyChanged(nameof(CaptureActive));
        OnPropertyChanged(nameof(CanChangeCapture));
    }
    public event Action? RetryCaptureRequested;
    public event Action? CaptureFolderRequested;
    [RelayCommand] private void RetryCapture() => RetryCaptureRequested?.Invoke();
    [RelayCommand] private void OpenCaptureFolder() => CaptureFolderRequested?.Invoke();
    private string _message = "";
    private bool _failed;
    public string DrawerModifier { get => Bindings[0].Modifier; set => Bindings[0].Modifier = value; }
    public string DrawerKey { get => Bindings[0].Key; set => Bindings[0].Key = value; }
    public string HudModifier { get => Bindings[1].Modifier; set => Bindings[1].Modifier = value; }
    public string HudKey { get => Bindings[1].Key; set => Bindings[1].Key = value; }
    public string WideModifier { get => Bindings[2].Modifier; set => Bindings[2].Modifier = value; }
    public string WideKey { get => Bindings[2].Key; set => Bindings[2].Key = value; }
    [ObservableProperty] private bool _enableSlashSearch = true;
    [ObservableProperty] private OverlayAnchorSide _anchor;
    [ObservableProperty] private string _section = "Keys";
    [ObservableProperty] private string? _recording;
    [ObservableProperty] private string _drawerWidth = "424";
    [ObservableProperty] private string _drawerHeight = "740";
    [ObservableProperty] private bool _autoDrawerHeight = true;
    [ObservableProperty] private string _hudWidth = "292";
    [ObservableProperty] private string _hudHeight = "200";
    [ObservableProperty] private bool _autoHudHeight = true;
    public Func<int>? ResolveAutoDrawerHeight { get; set; }
    [ObservableProperty] private string _themeName = "琥珀";
    [ObservableProperty] private double _drawerOpacity = 94;
    [ObservableProperty] private double _hudOpacity = 88;
    [ObservableProperty] private int _scalePercent = 100;
    [ObservableProperty] private string _scalePercentText = "100";
    [ObservableProperty] private bool _sharpCorners;
    [ObservableProperty] private bool _compactHud;
    private bool _syncingScale;
    public IReadOnlyList<string> Themes => ThemeLabels;
    public IReadOnlyList<int> Scales { get; } = [75, 100, 125, 150];
    public bool IsKeys => Section == "Keys";
    public bool IsWindows => Section == "Windows";
    public bool IsAppearance => Section == "Appearance";
    public bool IsCapture => Section == "Capture";
    public bool IsUpdates => Section == "Updates";
    public UpdatesViewModel Updates { get; } = new();
    internal Services.LocalGameArt? GameArt { get; set; }
    public bool UsesLocalArt => GameArt != null;
    [ObservableProperty] private string artStatus = "等待载入本机素材。";
    [ObservableProperty] private bool artBusy;
    internal Func<string?,Task>? LoadArt { get; set; }
    [RelayCommand] private Task RetryArt()=>LoadArt?.Invoke(null) ?? Task.CompletedTask;
    [ObservableProperty] private string guideDataVersionText = "";
    [ObservableProperty] private string guideSyncStatus = "未检查线上图鉴资料。";
    [ObservableProperty] private bool guideSyncBusy;
    [ObservableProperty] private bool guideAutoSync = true;
    [ObservableProperty] private bool hasPendingGuideRestart;
    internal Func<Task>? CheckGuideSyncAsync { get; set; }
    internal Action? ToggleGuideAutoSyncAction { get; set; }
    internal Action? RequestRestartForGuideUpdate { get; set; }
    [RelayCommand] private Task CheckGuideSync() => CheckGuideSyncAsync?.Invoke() ?? Task.CompletedTask;
    [RelayCommand] private void ToggleGuideAutoSync() => ToggleGuideAutoSyncAction?.Invoke();
    [RelayCommand] private void RestartForGuideUpdate() => RequestRestartForGuideUpdate?.Invoke();
    public bool ShowGsiOptions => IsCapture || IsWindows;
    public bool IsRecording => Recording is not null;
    public string EscapeHint => IsRecording ? "Esc 取消录制" : "Esc 返回";
    public event Action? CurrentSizesRequested;

    private OverlayShortcuts Draft
    {
        get
        {
            OverlayHotkey? Optional(int index, OverlayHotkey defaultKey) => Bindings[index].Chord == defaultKey ? null : Bindings[index].Chord;
            return new(Bindings[0].Chord, Bindings[1].Chord, EnableSlashSearch, Optional(2, OverlayShortcuts.DefaultWideMode),
                Optional(4, OverlayShortcuts.DefaultTopmost), Optional(5, OverlayShortcuts.DefaultFullScreen),
                Optional(6, OverlayShortcuts.DefaultHudVisibility), Optional(3, OverlayShortcuts.DefaultSearch),
                Optional(7, OverlayShortcuts.DefaultShopShelfScan));
        }
    }
    private static int Number(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1;
    private int ParsedScale => int.TryParse(ScalePercentText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1;
    private OverlayWindowSizes Sizes => new(Number(DrawerWidth), AutoDrawerHeight ? 0 : Number(DrawerHeight), Number(HudWidth), AutoHudHeight ? 0 : Number(HudHeight));
    private OverlayStyleSettings Style => new((OverlayThemePreset)Array.IndexOf(ThemeLabels, ThemeName), (int)Math.Round(DrawerOpacity),
        (int)Math.Round(HudOpacity), ParsedScale is >= OverlayStyleSettings.MinScalePercent and <= OverlayStyleSettings.MaxScalePercent ? ParsedScale : ScalePercent,
        SharpCorners ? OverlayCornerStyle.Sharp : OverlayCornerStyle.Rounded, CompactHud);
    private static readonly string[] ThemeLabels = ["琥珀", "石板蓝", "绯红", "奥术紫"];
    private string? Validation => Draft.ValidationError
        ?? (!AutoDrawerHeight && Sizes.DrawerHeight == 0 ? "固定抽屉高度至少为 520。" : null)
        ?? (!AutoHudHeight && Sizes.HudHeight == 0 ? "固定挂件高度至少为 80。" : Sizes.Error)
        ?? (!ThemeLabels.Contains(ThemeName) ? "请选择有效的配色主题。" : null)
        ?? (ParsedScale is < OverlayStyleSettings.MinScalePercent or > OverlayStyleSettings.MaxScalePercent
            ? $"内容缩放请填写 {OverlayStyleSettings.MinScalePercent}–{OverlayStyleSettings.MaxScalePercent} 之间的整数。" : null);
    public bool DockLeft => Anchor == OverlayAnchorSide.TopLeft;
    public bool DockManual => Anchor == OverlayAnchorSide.Manual;
    public bool CanSave => !IsRecording && Validation is null;
    public bool IsError => (!IsRecording && Validation is not null) || _failed;
    public string Feedback => IsRecording ? (_message.Length > 0 ? _message : "请按下组合键；Esc 取消。") :
        Validation ?? (_message.Length > 0 ? _message :
        Draft != _saved || Anchor != _savedAnchor || Style != _savedStyle || Sizes != _savedSizes || AutoCaptureGameCache != _savedCapture || VerifyReplaySettlement != _savedReplay ? "修改尚未保存。" : "");

    internal void Open(OverlayShortcuts shortcuts, OverlayAnchorSide anchor, OverlayStyleSettings style, OverlayWindowSizes sizes, bool autoCapture = false, bool replay = false)
    {
        _saved = NormalizeOptionalDefaults(shortcuts);
        _savedAnchor = anchor;
        _savedStyle = style;
        _savedSizes = sizes;
        AutoCaptureGameCache = _savedCapture = autoCapture;
        VerifyReplaySettlement = _savedReplay = replay;
        OnPropertyChanged(nameof(CaptureActive));
        Section = "Keys";
        Recording = null;
        SetDraft(_saved, anchor, style, sizes);
        SetFeedback("");
    }

    private static OverlayShortcuts NormalizeOptionalDefaults(OverlayShortcuts s) => s with
    {
        WideMode = s.EffectiveWideMode == OverlayShortcuts.DefaultWideMode ? null : s.EffectiveWideMode,
        Topmost = s.EffectiveTopmost == OverlayShortcuts.DefaultTopmost ? null : s.EffectiveTopmost,
        FullScreen = s.EffectiveFullScreen == OverlayShortcuts.DefaultFullScreen ? null : s.EffectiveFullScreen,
        HudVisibility = s.EffectiveHudVisibility == OverlayShortcuts.DefaultHudVisibility ? null : s.EffectiveHudVisibility,
        Search = s.EffectiveSearch == OverlayShortcuts.DefaultSearch ? null : s.EffectiveSearch,
        ShopShelfScan = s.EffectiveShopShelfScan == OverlayShortcuts.DefaultShopShelfScan ? null : s.EffectiveShopShelfScan,
    };

    private void SetDraft(OverlayShortcuts shortcuts, OverlayAnchorSide anchor, OverlayStyleSettings style, OverlayWindowSizes sizes)
    {
        OverlayHotkey[] chords = [shortcuts.Drawer, shortcuts.Hud, shortcuts.EffectiveWideMode, shortcuts.EffectiveSearch,
            shortcuts.EffectiveTopmost, shortcuts.EffectiveFullScreen, shortcuts.EffectiveHudVisibility, shortcuts.EffectiveShopShelfScan];
        for (int i = 0; i < chords.Length; i++) Bindings[i].Set(chords[i]);
        EnableSlashSearch = shortcuts.EnableSlashSearch;
        Anchor = anchor;
        SetSizes(sizes);
        ThemeName = ThemeLabels[(int)style.Theme];
        DrawerOpacity = style.DrawerOpacityPercent;
        HudOpacity = style.HudOpacityPercent;
        ScalePercent = style.ScalePercent;
        ScalePercentText = style.ScalePercent.ToString(CultureInfo.InvariantCulture);
        SharpCorners = style.CornerStyle == OverlayCornerStyle.Sharp;
        CompactHud = style.CompactHud;
    }

    [RelayCommand] private void UseCurrentSizes() => CurrentSizesRequested?.Invoke();

    [RelayCommand]
    private void SetScalePreset(string? value)
    {
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) &&
            n is >= OverlayStyleSettings.MinScalePercent and <= OverlayStyleSettings.MaxScalePercent)
        {
            ScalePercent = n;
            ScalePercentText = n.ToString(CultureInfo.InvariantCulture);
        }
    }

    partial void OnScalePercentChanged(int value)
    {
        if (_syncingScale) return;
        _syncingScale = true;
        try { ScalePercentText = value.ToString(CultureInfo.InvariantCulture); }
        finally { _syncingScale = false; }
    }

    partial void OnScalePercentTextChanged(string value)
    {
        if (_syncingScale) return;
        if (int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) &&
            n is >= OverlayStyleSettings.MinScalePercent and <= OverlayStyleSettings.MaxScalePercent)
        {
            _syncingScale = true;
            try { ScalePercent = n; }
            finally { _syncingScale = false; }
        }
    }

    internal void SetSizes(OverlayWindowSizes sizes)
    {
        DrawerWidth = sizes.DrawerWidth.ToString(CultureInfo.InvariantCulture);
        AutoDrawerHeight = sizes.DrawerHeight == 0;
        int defaultHeight = Math.Max(OverlayWindowSizes.MinDrawerHeight, ResolveAutoDrawerHeight?.Invoke() ?? OverlayWindowSizes.FallbackDrawerHeight);
        DrawerHeight = (AutoDrawerHeight ? defaultHeight : sizes.DrawerHeight).ToString(CultureInfo.InvariantCulture);
        HudWidth = sizes.HudWidth.ToString(CultureInfo.InvariantCulture);
        AutoHudHeight = sizes.HudHeight == 0;
        HudHeight = (AutoHudHeight ? 200 : sizes.HudHeight).ToString(CultureInfo.InvariantCulture);
    }

    [RelayCommand] private void SelectSection(string? tab) => Section = tab is "Windows" or "Appearance" or "Capture" or "Updates" ? tab : "Keys";
    partial void OnSectionChanged(string value)
    {
        CancelRecording();
        OnPropertyChanged(nameof(IsKeys)); OnPropertyChanged(nameof(IsWindows)); OnPropertyChanged(nameof(IsAppearance));
        OnPropertyChanged(nameof(IsCapture)); OnPropertyChanged(nameof(ShowGsiOptions));
        OnPropertyChanged(nameof(IsUpdates));
    }
    [RelayCommand] private void Record(string target) => Recording = Recording == target ? null : target;
    public void CancelRecording() => Recording = null;
    partial void OnRecordingChanged(string? value)
    {
        SetFeedback("");
        OnPropertyChanged(nameof(IsRecording)); OnPropertyChanged(nameof(EscapeHint));
        foreach (var row in Bindings) row.IsRecording = row.Id == value;
        SaveCommand.NotifyCanExecuteChanged();
    }
    internal void InvalidRecording() => SetFeedback(Recording switch
    {
        "Search" => "请按组合键、单个标点或 F1 至 F11。",
        "FullScreen" => "请使用组合键，或单独按 F1 至 F11。",
        _ => "请使用 Ctrl、Alt 或 Shift 加上下拉框中的一个按键。"
    }, true);
    public bool Capture(OverlayHotkey key)
    {
        if (!IsRecording) return false;
        if (!(Recording == "Search" ? key.ValidForSearch : key.Valid)) { InvalidRecording(); return true; }
        var row = Bindings.FirstOrDefault(r => r.Id == Recording);
        if (row is null) return false;
        if (!row.Modifiers.Contains(key.Modifier)) { InvalidRecording(); return true; }
        CancelRecording();
        row.Set(key);
        SetFeedback($"已录入 {key}，保存后生效。");
        return true;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(EnableSlashSearch) or nameof(Anchor) or nameof(AutoCaptureGameCache) or nameof(VerifyReplaySettlement)
            or nameof(DrawerWidth) or nameof(DrawerHeight) or nameof(AutoDrawerHeight) or nameof(HudWidth) or nameof(HudHeight) or nameof(AutoHudHeight)
            or nameof(ThemeName) or nameof(DrawerOpacity) or nameof(HudOpacity) or nameof(ScalePercent) or nameof(ScalePercentText) or nameof(SharpCorners) or nameof(CompactHud))
        {
            SetFeedback("");
            SaveCommand.NotifyCanExecuteChanged();
            if (e.PropertyName == nameof(Anchor))
            { OnPropertyChanged(nameof(DockLeft)); OnPropertyChanged(nameof(DockManual)); }
        }
    }

    private void SetFeedback(string message, bool failed = false)
    {
        _message = message;
        _failed = failed;
        OnPropertyChanged(nameof(Feedback));
        OnPropertyChanged(nameof(IsError));
    }

    [RelayCommand] private void SelectDock(string? location)
        => Anchor = location == "TopLeft" ? OverlayAnchorSide.TopLeft : OverlayAnchorSide.Manual;

    [RelayCommand] private void RestoreDefaults()
    {
        CancelRecording();
        SetDraft(OverlayShortcuts.Default, UserOverlayPrefs.Default.AnchorSide, OverlayStyleSettings.Default, OverlayWindowSizes.Default);
        AutoCaptureGameCache = false;
        VerifyReplaySettlement = false;
        SetFeedback("已填入默认选项，保存后生效。");
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        var shortcuts = Draft;
        if (IsRecording) return;
        if (Validation is { } invalid) { SetFeedback(invalid, true); return; }
        if (_apply(shortcuts, Anchor, Style, Sizes) is { } error) { SetFeedback(error, true); return; }
        _saved = shortcuts;
        _savedAnchor = Anchor;
        _savedStyle = Style;
        _savedSizes = Sizes;
        _savedCapture = AutoCaptureGameCache;
        _savedReplay = VerifyReplaySettlement;
        OnPropertyChanged(nameof(CaptureActive));
        SetFeedback("选项已保存。");
    }
}
