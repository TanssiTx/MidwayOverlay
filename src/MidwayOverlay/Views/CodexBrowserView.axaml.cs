using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class CodexBrowserView : UserControl
{
    private CodexBrowserViewModel? _vm;

    public CodexBrowserViewModel ViewModel => (CodexBrowserViewModel)DataContext!;

    public CodexBrowserView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as CodexBrowserViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            SyncHeroLayout(_vm.IsWideLayout);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is not null && e.PropertyName is nameof(CodexBrowserViewModel.IsWideLayout) or nameof(CodexBrowserViewModel.IsHeroFocus))
            SyncHeroLayout(_vm.IsWideLayout);
        if (e.PropertyName is nameof(CodexBrowserViewModel.SelectedHero) or nameof(CodexBrowserViewModel.HeroSectionFilter)
            or nameof(CodexBrowserViewModel.IsHeroFocus)) HeroesDetailScroll.Offset = default;
    }

    private void SyncHeroLayout(bool wide)
    {
        if (_vm?.IsHeroFocus == true)
        {
            HeroesSplitGrid.ColumnDefinitions = new ColumnDefinitions("*");
            HeroesSplitGrid.RowDefinitions = new RowDefinitions("*");
            Grid.SetRow(HeroesDetailScroll, 0);
            Grid.SetColumn(HeroesDetailScroll, 0);
            HeroesDetailScroll.Margin = new Thickness(0);
        }
        else if (wide)
        {
            HeroesSplitGrid.ColumnDefinitions = new ColumnDefinitions("236,10,*");
            HeroesSplitGrid.RowDefinitions = new RowDefinitions("*");
            Grid.SetRow(HeroesListColumn, 0);
            Grid.SetColumn(HeroesListColumn, 0);
            HeroesListScroll.MaxHeight = double.PositiveInfinity;
            Grid.SetRow(HeroesDetailScroll, 0);
            Grid.SetColumn(HeroesDetailScroll, 2);
            HeroesDetailScroll.Margin = new Thickness(0);
        }
        else
        {
            HeroesSplitGrid.ColumnDefinitions = new ColumnDefinitions("*");
            HeroesSplitGrid.RowDefinitions = new RowDefinitions("Auto,*");
            Grid.SetRow(HeroesListColumn, 0);
            Grid.SetColumn(HeroesListColumn, 0);
            HeroesListScroll.MaxHeight = 160;
            Grid.SetRow(HeroesDetailScroll, 1);
            Grid.SetColumn(HeroesDetailScroll, 0);
            HeroesDetailScroll.Margin = new Thickness(0, 8, 0, 0);
        }
    }

    private void OpenOnlineGuide(object? sender, RoutedEventArgs args)
        => LaunchGuide(sender as Button, "在线完整图鉴 ↗");

    internal static void LaunchGuide(Button? button, string defaultLabel = "") =>
        Launch(ServiceEndpoints.Current.Guide, button, defaultLabel);

    private void OpenUpdateSourceLink(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: string url })
            LaunchHttpsUrl(url, sender as Button, "Valve 更新公告 ↗");
    }

    private static void LaunchHttpsUrl(string url, Button? button, string defaultLabel)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;
        Launch(uri, button, defaultLabel);
    }

    private static void Launch(Uri uri, Button? button, string defaultLabel)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            if (button is not null && defaultLabel.Length > 0) button.Content = defaultLabel;
        }
        catch (Win32Exception ex)
        {
            Trace.TraceWarning($"打开外部链接失败：{ex.Message}");
            if (button is not null)
            {
                button.Content = "打开失败，重试";
                ToolTip.SetTip(button, ex.Message);
            }
        }
    }
}
