using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class EncountersView : UserControl
{
    private EncountersViewModel? _vm;

    public EncountersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        StageRoundScroll.AddHandler(PointerWheelChangedEvent, OnStageRoundWheel, RoutingStrategies.Tunnel);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as EncountersViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            SyncRouteColumns(_vm.IsWideLayout);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is not null && e.PropertyName == nameof(EncountersViewModel.IsWideLayout))
            SyncRouteColumns(_vm.IsWideLayout);
    }

    private void SyncRouteColumns(bool wide)
    {
        if (RouteActsItems.ItemsPanelRoot is UniformGrid grid)
            grid.Columns = wide ? 3 : 1;
        else
        {
            RouteActsItems.ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() =>
                new UniformGrid { Columns = wide ? 3 : 1 });
        }
    }

    private void OnStageRoundWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Math.Abs(e.Delta.Y) < 0.001 || StageRoundScroll.Extent.Width <= StageRoundScroll.Viewport.Width) return;
        double maxOffset = Math.Max(0, StageRoundScroll.Extent.Width - StageRoundScroll.Viewport.Width);
        double nextX = Math.Clamp(StageRoundScroll.Offset.X - e.Delta.Y * 42d, 0, maxOffset);
        StageRoundScroll.Offset = new Avalonia.Vector(nextX, StageRoundScroll.Offset.Y);
        e.Handled = true;
    }

    private void ScrollToStageMechanics(object? sender, RoutedEventArgs e)
    {
        StageMechanicsSection.BringIntoView();
    }
}
