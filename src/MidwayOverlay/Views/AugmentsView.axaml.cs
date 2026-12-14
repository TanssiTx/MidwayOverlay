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
        AugmentSearchBox.Focus();
        AugmentSearchBox.SelectAll();
    }
}
