using Avalonia.Controls;

namespace MidwayOverlay.Views;

public partial class AugmentsView : UserControl
{
    public AugmentsView()
    {
        InitializeComponent();
    }

    public void FocusSearchBox()
    {
        if (DataContext is MidwayOverlay.ViewModels.AugmentsViewModel vm) vm.IsWeightPanelOpen = false;
        AugmentSearchBox.Focus();
        AugmentSearchBox.SelectAll();
    }
}
