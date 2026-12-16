using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed partial class PinnedRecipeItemViewModel : ObservableObject
{
    public string Key { get; }
    public string Name { get; }
    public string SourceBadge { get; }
    public IImage? Icon { get; }
    public IReadOnlyList<RecipeComponentViewModel> Components { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(IsPositiveStatus))]
    private string _remainingGoldText;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(IsPositiveStatus))]
    private bool _canAffordNow;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(IsPositiveStatus))]
    private bool _isOwnedComplete;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasShopAlert))]
    private string _shopAlertText = string.Empty;

    [ObservableProperty]
    private bool _isWholeInShop;

    public bool HasShopAlert => ShopAlertText.Length > 0;
    private ShelfPurchase? _directOffer;
    internal ShelfPurchase? DirectOffer
    {
        get => _directOffer;
        set
        {
            if (!SetProperty(ref _directOffer, value)) return;
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(IsPositiveStatus));
        }
    }
    public bool IsPositiveStatus => IsOwnedComplete || (DirectOffer?.CanBuy ?? (CanAffordNow || RemainingGoldText == "配件齐备"));
    public string StatusText => IsOwnedComplete
        ? "已持有 ✓"
        : DirectOffer?.HudStatus ?? (RemainingGoldText == "配件齐备"
            ? "配件齐备"
            : CanAffordNow && RemainingGoldText.StartsWith("还差", StringComparison.Ordinal)
                ? $"够钱 · {RemainingGoldText}"
                : RemainingGoldText);

    public PinnedRecipeItemViewModel(
        string key,
        string name,
        string sourceBadge,
        IImage? icon,
        IReadOnlyList<RecipeComponentViewModel> components,
        string remainingGoldText,
        bool canAffordNow,
        bool isOwnedComplete = false,
        string shopAlertText = "",
        bool isWholeInShop = false)
    {
        Key = key;
        Name = name;
        SourceBadge = sourceBadge;
        Icon = icon;
        Components = components;
        _remainingGoldText = remainingGoldText;
        _canAffordNow = canAffordNow;
        _isOwnedComplete = isOwnedComplete;
        _shopAlertText = shopAlertText;
        _isWholeInShop = isWholeInShop;
    }
}

public sealed class PinnedBonusTipViewModel(
    string key,
    string name,
    string roundBadge,
    string objective,
    IReadOnlyList<string> shortBullets)
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    public string RoundBadge { get; } = roundBadge;
    public string Objective { get; } = objective;
    public IReadOnlyList<string> ShortBullets { get; } = shortBullets;
}

public sealed partial class PinnedHudViewModel : ObservableObject
{
    private Action<string>? _onUnpinEquipment;
    private Action? _onUnpinBonus;
    private Action? _onToggleClickThrough;
    private Action? _closeGroup;
    private Action<PixelPoint>? _rememberPosition;
    internal List<string> EquipmentKeys { get; } = [];
    internal string? BonusKey { get; set; }
    internal PixelPoint? Position { get; set; }

    public ObservableCollection<PinnedRecipeItemViewModel> PinnedRecipes { get; } = [];
    [ObservableProperty] private bool _compact;

    [ObservableProperty]
    private PinnedBonusTipViewModel? _pinnedBonus;

    [ObservableProperty]
    private bool _isClickThroughLocked = true;

    public bool HasPinnedRecipes => PinnedRecipes.Count > 0;
    public bool HasPinnedBonus => PinnedBonus is not null;
    public bool HasAnyContent => HasPinnedRecipes || HasPinnedBonus;
    public bool ShowInteractiveControls => !IsClickThroughLocked;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(LockStatusText))]
    private string _toggleShortcut = OverlayShortcuts.Default.Hud.ToString();
    public string LockStatusText => IsClickThroughLocked
        ? $"鼠标穿透 · {ToggleShortcut} 解锁"
        : $"可拖动 · {ToggleShortcut} 锁定";

    public void ConfigureCallbacks(
        Action<string> onUnpinEquipment,
        Action onUnpinBonus,
        Action onToggleClickThrough, Action closeGroup, Action<PixelPoint> rememberPosition)
    {
        _onUnpinEquipment = onUnpinEquipment;
        _onUnpinBonus = onUnpinBonus;
        _onToggleClickThrough = onToggleClickThrough;
        _closeGroup = closeGroup;
        _rememberPosition = rememberPosition;
    }

    public void NotifyCollectionsChanged()
    {
        OnPropertyChanged(nameof(HasPinnedRecipes));
        OnPropertyChanged(nameof(HasPinnedBonus));
        OnPropertyChanged(nameof(HasAnyContent));
    }

    partial void OnPinnedBonusChanged(PinnedBonusTipViewModel? value)
    {
        OnPropertyChanged(nameof(HasPinnedBonus));
        OnPropertyChanged(nameof(HasAnyContent));
    }

    partial void OnIsClickThroughLockedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowInteractiveControls));
        OnPropertyChanged(nameof(LockStatusText));
    }

    [RelayCommand]
    private void UnpinRecipe(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            _onUnpinEquipment?.Invoke(key);
        }
    }

    [RelayCommand]
    private void UnpinBonus() => _onUnpinBonus?.Invoke();

    [RelayCommand]
    private void ToggleClickThrough() => _onToggleClickThrough?.Invoke();

    [RelayCommand]
    private void CloseGroup() { if (!IsClickThroughLocked) _closeGroup?.Invoke(); }

    internal void RememberPosition(PixelPoint position) => _rememberPosition?.Invoke(position);
}
