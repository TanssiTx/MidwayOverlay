using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class BuildWorkshopView : UserControl
{
    private readonly ReportClipboard _clipboard = new();
    private BuildWorkshopViewModel? _boundVm;
    private bool _systemActionPending;

    public event Action? BackRequested;

    public BuildWorkshopView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Bind(DataContext as BuildWorkshopViewModel);
        AttachedToVisualTree += (_, _) => Bind(DataContext as BuildWorkshopViewModel);
        DetachedFromVisualTree += (_, _) => { Bind(null); _clipboard.Dispose(); };
    }

    private void Bind(BuildWorkshopViewModel? vm)
    {
        if (ReferenceEquals(_boundVm, vm)) return;
        if (_boundVm is not null)
            _boundVm.PropertyChanged -= OnVmPropertyChanged;
        _boundVm = vm;
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged += OnVmPropertyChanged;
            ApplyLayout(_boundVm.IsWideLayout);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BuildWorkshopViewModel.IsWideLayout) && _boundVm is not null)
            ApplyLayout(_boundVm.IsWideLayout);
        switch (e.PropertyName)
        {
            case nameof(BuildWorkshopViewModel.SelectedHero):
                WorkshopScroll.ScrollToHome(); EquipmentScroll.ScrollToHome();
                AffixScroll.ScrollToHome(); SouvenirScroll.ScrollToHome();
                break;
            case nameof(BuildWorkshopViewModel.EquipTab) or nameof(BuildWorkshopViewModel.EquipQuery):
                EquipmentScroll.ScrollToHome(); break;
            case nameof(BuildWorkshopViewModel.ShowFlex) or nameof(BuildWorkshopViewModel.SouvenirQuery):
                SouvenirScroll.ScrollToHome(); break;
            case nameof(BuildWorkshopViewModel.AffixTab) or nameof(BuildWorkshopViewModel.PaletteQuery):
                AffixScroll.ScrollToHome(); break;
        }
    }

    private void ApplyLayout(bool isWide)
    {
        if (WorkshopBodyGrid is null || LibraryHost is null) return;
        WorkshopBodyGrid.ColumnDefinitions = new ColumnDefinitions(isWide ? "1.15*,0.85*" : "*");
        Grid.SetColumn(LibraryHost, isWide ? 1 : 0);
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private void OnJumpToLibraryClick(object? sender, RoutedEventArgs e)
    {
        if (_boundVm is { IsWideLayout: false })
            _boundVm.CompactPane = "library";
    }

    private async void OnCopyBuildLinkClick(object? sender, RoutedEventArgs e) => await CopyText(code: false);
    private async void OnCopyBuildCodeClick(object? sender, RoutedEventArgs e) => await CopyText(code: true);
    private async void OnPublishWebsite(object? sender,RoutedEventArgs e)=>await WithSystemAction(async(top,vm)=>
    {if(top is OverlayDrawerWindow w)await w.ShowWebsiteAsync(vm.CurrentSharePlan());});
    private async void OnSavePackage(object? sender,RoutedEventArgs e) => await WithSystemAction(async (top,vm) =>
    {
        if(await BuildWorkspaceView.SavePackageFile(top,vm.PlanName,vm.PackWithSource())) vm.ShareStatus="已保存方案和战报，收件人可用「导入方案包」复盘。";
    });

    private Task CopyText(bool code) => WithSystemAction(async (top, vm) =>
    {
        if (top.Clipboard is not { } cb) { vm.ShareStatus = "剪贴板不可用。"; return; }
        await cb.SetTextAsync(code ? vm.ShareCode : vm.ShareLink);
        vm.ShareStatus = code ? "已复制装备码，不含纪念品与永久升级。" : "已复制配装链接。";
    });

    private async void OnCopyBuildImageClick(object? sender, RoutedEventArgs e) => await WithSystemAction(async (top, vm) =>
    {
        if (top.Clipboard is not { } cb) { vm.ShareStatus = "剪贴板不可用。"; return; }
        int page = vm.SharePageIndex;
        byte[]? png = vm.CurrentPreviewPng;
        if (png is null) { vm.ShareStatus = "未能生成分享长图。"; return; }
        await _clipboard.CopyAsync(cb, png);
        vm.ShareStatus = $"已复制第 {page + 1} 页配装图。";
    });

    private async void OnSaveBuildImageClick(object? sender, RoutedEventArgs e) => await WithSystemAction(async (top, vm) =>
    {
        using var doc = vm.CreateShareDocument();
        bool webp = vm.ShareUseWebp;
        string ext = webp ? "webp" : "png";
        if (doc.PageCount <= 1)
        {
            using var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "保存 Build 分享长图", ShowOverwritePrompt = true,
                SuggestedFileName = $"迷乱奇境-Build-{vm.SelectedHero.Name}-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}",
                DefaultExtension = ext,
                FileTypeChoices = [new FilePickerFileType(webp ? "WebP 图片" : "PNG 图片") { Patterns = [$"*.{ext}"] }],
            });
            if (file is null) return;
            if (file.TryGetLocalPath() is not { } path) { vm.ShareStatus = "请选择本地文件。"; return; }
            await ReportShareOutput.SaveAsync(path, await Task.Run(() => doc.Render(0, webp)));
            vm.ShareStatus = $"已保存：{file.Name}";
        }
        else
        {
            var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "选择保存多页长图的目录" });
            using var folder = folders.FirstOrDefault();
            if (folder is null) return;
            if (folder.TryGetLocalPath() is not { } dir) { vm.ShareStatus = "请选择本地目录。"; return; }
            vm.ShareStatus = $"已保存 {doc.PageCount} 页：{await ReportShareOutput.SaveBuildPagesAsync(dir, doc, webp)}";
        }
    });

    private async Task WithSystemAction(Func<TopLevel,BuildWorkshopViewModel,Task> action)
    {
        if (_systemActionPending || _boundVm is not { } vm || TopLevel.GetTopLevel(this) is not { } top) return;
        _systemActionPending = true;
        try { await action(top, vm); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
                                   NotSupportedException or System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            vm.ShareStatus = "操作未完成，请检查保存位置或剪贴板占用后重试。";
            System.Diagnostics.Trace.TraceWarning($"配装分享操作失败：{ex.GetType().Name}");
        }
        finally { _systemActionPending = false; }
    }
}
