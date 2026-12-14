using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class SouvenirsView : UserControl
{
    private SouvenirsViewModel? _vm;

    public SouvenirsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    public void FocusSearchBox()
    {
        SouvenirSearchBox.Focus();
        SouvenirSearchBox.SelectAll();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as SouvenirsViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            SyncLayout(_vm.IsWideLayout);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is not null && e.PropertyName == nameof(SouvenirsViewModel.IsWideLayout))
            SyncLayout(_vm.IsWideLayout);
    }

    private void SyncLayout(bool wide)
    {
        if (wide)
        {
            SouvenirsSplitGrid.ColumnDefinitions = new ColumnDefinitions("310,10,*");
            SouvenirsSplitGrid.RowDefinitions = new RowDefinitions("*");
            Grid.SetRow(SouvenirsListColumn, 0);
            Grid.SetColumn(SouvenirsListColumn, 0);
            Grid.SetRow(SouvenirsDetailHost, 0);
            Grid.SetColumn(SouvenirsDetailHost, 2);
            SouvenirsDetailHost.Margin = new Thickness(0);
            SouvenirDetailScroll.MaxHeight = double.PositiveInfinity;
        }
        else
        {
            SouvenirsSplitGrid.ColumnDefinitions = new ColumnDefinitions("*");
            SouvenirsSplitGrid.RowDefinitions = new RowDefinitions("*,Auto");
            Grid.SetRow(SouvenirsListColumn, 0);
            Grid.SetColumn(SouvenirsListColumn, 0);
            Grid.SetRow(SouvenirsDetailHost, 1);
            Grid.SetColumn(SouvenirsDetailHost, 0);
            SouvenirsDetailHost.Margin = new Thickness(0, 6, 0, 0);
            SouvenirDetailScroll.MaxHeight = 240;
        }
    }
}
