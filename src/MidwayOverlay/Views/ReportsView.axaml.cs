using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class ReportsView : UserControl
{
    public ReportsViewModel ViewModel => (ReportsViewModel)DataContext!;
    private readonly ReportClipboard _clipboard = new();
    private bool _dialog;
    private ReportsViewModel? _boundVm;
    public ReportsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        DetachedFromVisualTree += (_, _) =>
        {
            if (_boundVm is not null)
            {
                _boundVm.CarrierJumped -= OnCarrierJumped;
            }
            _boundVm = null;
            _clipboard.Dispose();
        };
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm is not null)
        {
            _boundVm.CarrierJumped -= OnCarrierJumped;
        }
        _boundVm = DataContext as ReportsViewModel;
        if (_boundVm is not null)
        {
            _boundVm.CarrierJumped += OnCarrierJumped;
        }
    }

    private void OnCarrierJumped(int itemRecordIndex)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var card = CarrierItemsList.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault(b => b.DataContext is ReportItemCard c && c.Item.RecordIndex == itemRecordIndex);
            card?.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    private async void PickFile(object? sender,RoutedEventArgs args) => await WithDialog(async (top,vm) =>
    {
        if(vm.Busy)return;
        var expectedMatch=vm.ShowDetail ? vm.Current?.Run.MatchId : null;
        var selected=await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
            Title="导入已结束的对局",AllowMultiple=false,
            FileTypeFilter=[new("录像、赛后元数据或战绩 JSON"){Patterns=["*.dem","*.meta","*.meta.bz2","*.meta.zst","*.json"]}]
        });
        if(selected.Count==0)return;
        using var file=selected[0];await using var input=await file.OpenReadAsync();
        await vm.ImportFileAsync(input,file.Name,expectedMatch);
    });
    private async void PublishWebsite(object? sender,RoutedEventArgs e)
    {
        if(TopLevel.GetTopLevel(this) is OverlayDrawerWindow w && ViewModel.Current?.Run.Report is {} r)
            await w.ShowWebsiteAsync(report:r,slot:ViewModel.SelectedPlayer?.Player.Slot);
    }

    private async void SaveImage(object? sender,RoutedEventArgs args) => await WithDialog(async (top,vm) =>
    {
        if(vm.CurrentExportImageBytes is not {} imgBytes)return;
        bool webp = vm.UseWebpFormat;
        var file=await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
            Title="保存当前战报图片",SuggestedFileName=vm.SuggestedFileName,DefaultExtension=webp ? "webp" : "png",
            FileTypeChoices=[webp ? new("WebP 图片"){Patterns=["*.webp"]} : new("PNG 图片"){Patterns=["*.png"]}],ShowOverwritePrompt=true
        });
        if(file is null)return;
        using (file)
        {
            if(file.TryGetLocalPath() is {} local) await ReportShareOutput.SaveAsync(local,imgBytes);
            else
            {
                await using var output=await file.OpenWriteAsync();
                if(output.CanSeek)output.SetLength(0);
                await output.WriteAsync(imgBytes);
            }
            vm.SetFeedback($"已保存 {file.Name}。");
        }
    });

    private async void SavePortableJson(object? sender, RoutedEventArgs args) => await WithDialog(async (top, vm) =>
    {
        if (vm.ExportPortableJsonBytes() is not { } jsonBytes) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出可导入的战报 JSON",
            SuggestedFileName = vm.SuggestedJsonFileName,
            DefaultExtension = "json",
            FileTypeChoices = [new("战报 JSON") { Patterns = ["*.json"] }],
            ShowOverwritePrompt = true
        });
        if (file is null) return;
        using (file)
        {
            if (file.TryGetLocalPath() is { } local) await ReportShareOutput.SaveAsync(local, jsonBytes);
            else
            {
                await using var output = await file.OpenWriteAsync();
                if (output.CanSeek) output.SetLength(0);
                await output.WriteAsync(jsonBytes);
            }
            vm.SetFeedback($"已导出 {file.Name}，收件人可在网页图鉴或工具箱中直接导入。");
        }
    });

    private async void CopySummaryLink(object? sender, RoutedEventArgs args) => await CopyTextAsync(ViewModel.SummaryShareLink, "队伍摘要链接已复制。");
    private async void CopyReplayPath(object? sender, RoutedEventArgs args) => await CopyTextAsync(ViewModel.ReplayDirectoryPath, "录像目录路径已复制。");
    private async void CopyOpenDotaTemplate(object? sender, RoutedEventArgs args) => await CopyTextAsync(ViewModel.OpenDotaUrlTemplate, "OpenDota JSON 地址模板已复制。");
    private void OpenReportGuide(object? sender, RoutedEventArgs args)
    {
        const string url = PortableSettlementCodec.GuideUrl + "#view=report";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception) { ViewModel.SetFeedback("无法打开浏览器，请手动访问 " + url, true); }
    }

    private void OpenReplayFolder(object? sender, RoutedEventArgs args)
    {
        string dir = ViewModel.ReplayDirectoryPath;
        if (!ViewModel.HasDetectedReplayDirectory) { ViewModel.SetFeedback("未检测到本机 Dota 2 录像目录。", true); return; }
        try
        {
            string target = Directory.Exists(dir) ? dir : Path.GetDirectoryName(dir) ?? dir;
            if (!Directory.Exists(target)) { ViewModel.SetFeedback("录像目录尚未创建，请先在游戏内下载任意一场录像。", true); return; }
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Win32Exception) { ViewModel.SetFeedback("无法打开录像目录：" + dir, true); }
    }

    private async Task CopyTextAsync(string text, string successMessage) => await WithDialog(async (top, vm) =>
    {
        if (string.IsNullOrEmpty(text)) return;
        if (top.Clipboard is not { } clipboard) { vm.SetFeedback("当前环境不支持剪贴板。", true); return; }
        await clipboard.SetTextAsync(text);
        vm.SetFeedback(successMessage);
    });

    private async void CopyImage(object? sender,RoutedEventArgs args) => await WithDialog(async (top,vm) =>
    {
        if(vm.CurrentPng is not {} png)return;
        if(top.Clipboard is not {} clipboard) {vm.SetFeedback("当前环境不支持剪贴板，请保存图片。",true);return;}
        await _clipboard.CopyAsync(clipboard,png);
        vm.SetFeedback("图片已复制，可粘贴到聊天窗口。");
    });

    private async void SavePages(object? sender,RoutedEventArgs args) => await WithDialog(async (top,vm) =>
    {
        if(!vm.CanExport)return;
        using var document=vm.CreateImageDocument();
        var selected=await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title="选择保存整组图片的位置" });
        if(selected.Count==0)return;
        using var folder=selected[0];
        if(folder.TryGetLocalPath() is not {} local){vm.SetFeedback("请选择本地或共享文件夹。",true);return;}
        var destination=await ReportShareOutput.SavePagesAsync(local,document,vm.UseWebpFormat);
        vm.SetFeedback($"已保存 {document.PageCount} 张图片：{destination}");
    });

    private async Task WithDialog(Func<TopLevel,ReportsViewModel,Task> action)
    {
        if(_dialog || DataContext is not ReportsViewModel vm || TopLevel.GetTopLevel(this) is not {} top)return;
        _dialog=true;
        try{await action(top,vm);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or
                                System.Runtime.InteropServices.ExternalException or ArgumentException or Win32Exception)
        {
            Trace.TraceWarning($"战报文件或系统操作失败：{e.GetType().Name} {e.Message}");
            vm.SetFeedback("未能完成文件或剪贴板操作，请检查保存位置、权限或其他占用程序后重试。",true);
        }
        finally{_dialog=false;}
    }
}
