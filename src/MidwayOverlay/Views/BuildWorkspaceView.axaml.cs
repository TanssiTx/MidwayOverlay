using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MidwayOverlay.Services;
using System.Text.Json;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class BuildWorkspaceView : UserControl
{
    public BuildWorkspaceViewModel? ViewModel => DataContext as BuildWorkspaceViewModel;
    public BuildWorkspaceView() => InitializeComponent();
    private void OnWorkshopBack() => ViewModel?.BackToLibraryCommand.Execute(null);
    private async void PublishWebsite(object? sender,RoutedEventArgs e)
    {if(sender is Button {DataContext:SavedBuildRow row} && TopLevel.GetTopLevel(this) is OverlayDrawerWindow w)await w.ShowWebsiteAsync(row.Plan);}
    private async void ManageWebsite(object? sender,RoutedEventArgs e)
    {if(TopLevel.GetTopLevel(this) is OverlayDrawerWindow w)await w.ShowWebsiteAsync();}
    private static readonly FilePickerFileType PackageType=new("Build 方案包"){Patterns=["*.json"]};
    private async void ExportPackage(object? sender,RoutedEventArgs e)
    {
        if (sender is not Button {DataContext:SavedBuildRow row} || ViewModel is not {} vm || TopLevel.GetTopLevel(this) is not {} top) return;
        try
        {
            if (!await SavePackageFile(top,row.Name,vm.ExportPackage(row.Plan))) return;
            vm.PackageFeedback(row.HasReport ? (row.Plan.Origin!.PublicationId is null ? "已保存方案和队伍战报，含比赛号。" : "已保存方案和网站参考战报，不含比赛号。") : "已保存 Build 方案包。");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {vm.PackageFeedback("无法保存方案包："+ex.Message,true);}
    }
    internal static async Task<bool> SavePackageFile(TopLevel top,string name,byte[] bytes)
    {
        using var file=await top.StorageProvider.SaveFilePickerAsync(new(){Title="保存 Build 方案包",SuggestedFileName="Build-"+string.Concat(name.Take(64).Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c))+".midway.json",FileTypeChoices=[PackageType],ShowOverwritePrompt=true});
        if(file is null)return false;
        if(file.TryGetLocalPath() is {} path) await ReportShareOutput.SaveAsync(path,bytes);
        else {await using var output=await file.OpenWriteAsync();if(output.CanSeek)output.SetLength(0);await output.WriteAsync(bytes);}
        return true;
    }
    private async void ImportPackage(object? sender,RoutedEventArgs e)
    {
        if(ViewModel is not {} vm || TopLevel.GetTopLevel(this) is not {} top)return;
        try
        {
            var files=await top.StorageProvider.OpenFilePickerAsync(new(){Title="导入 Build 方案包",FileTypeFilter=[PackageType]});
            using var file=files.FirstOrDefault(); if(file is null)return;
            await using var input=await file.OpenReadAsync();
            using var buffer=new MemoryStream();
            byte[] block=new byte[65536]; int n;
            while((n=await input.ReadAsync(block))!=0){if(buffer.Length+n>8*1024*1024)throw new InvalidDataException("方案包超过 8 MiB。");buffer.Write(block,0,n);}
            vm.ImportPackage(buffer.GetBuffer().AsMemory(0,(int)buffer.Length));
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or ArgumentException)
        {vm.PackageFeedback("无法导入方案包："+ex.Message,true);}
    }
}
