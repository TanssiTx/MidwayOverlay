using Avalonia.Controls;
using Avalonia.Interactivity;
using MidwayOverlay.ViewModels;
using System.Diagnostics;
namespace MidwayOverlay.Views;

public partial class WebsitePublishWindow : Window
{
    public WebsitePublishWindow()=>InitializeComponent();
    private async void CopyLink(object? sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:WebsiteOwnedRow {Url:{} link}} || DataContext is not WebsitePublishViewModel vm)return;
        try {if(Clipboard is null)throw new InvalidOperationException();await Clipboard.SetTextAsync(link);vm.Message="已复制阅读链接。";}
        catch(Exception ex)when(ex is InvalidOperationException or System.Runtime.InteropServices.ExternalException or NotSupportedException)
        {vm.Message="请从文本框复制阅读链接。";}
    }
    private void OpenLink(object? sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:WebsiteOwnedRow {Url:{} link}})return;
        try{Process.Start(new ProcessStartInfo(link){UseShellExecute=true});}
        catch(System.ComponentModel.Win32Exception){if(DataContext is WebsitePublishViewModel vm)vm.Message="无法打开浏览器，请复制链接。";}
    }
}
