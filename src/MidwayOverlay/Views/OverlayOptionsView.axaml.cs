using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class OverlayOptionsView : UserControl
{
    public event EventHandler? CopyGsiLaunchOptionRequested;
    public event EventHandler? InstallGsiRequested;

    public OverlayOptionsView()
    {
        InitializeComponent();
    }

    private void RecordLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ShortcutBindingViewModel { IsRecording: true } } && DataContext is OverlayOptionsViewModel vm) vm.CancelRecording();
    }

    private void OnCopyGsiArgClick(object? sender, RoutedEventArgs e) => CopyGsiLaunchOptionRequested?.Invoke(this, e);
    private void OnInstallGsiClick(object? sender, RoutedEventArgs e) => InstallGsiRequested?.Invoke(this, e);
    private async void PickArtFolder(object? sender,RoutedEventArgs e)
    {
        if(DataContext is not OverlayOptionsViewModel {LoadArt: { } load} vm || TopLevel.GetTopLevel(this) is not { } window)return;
        try
        {
            var result=await window.StorageProvider.OpenFolderPickerAsync(new(){Title="选择 Dota 2 安装目录（dota 2 beta）",AllowMultiple=false});
            if(result.FirstOrDefault()?.TryGetLocalPath() is { } path)await load(path);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { vm.ArtStatus="无法选择游戏目录："+ex.Message; }
    }

    internal bool HasOpenPicker => this.GetVisualDescendants().OfType<ComboBox>().Any(box => box.IsDropDownOpen);
}
