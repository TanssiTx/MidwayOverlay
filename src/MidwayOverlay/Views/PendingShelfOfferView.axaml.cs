using Avalonia.Controls;
using Avalonia.Threading;

namespace MidwayOverlay.Views;

public partial class PendingShelfOfferView : UserControl
{
    public PendingShelfOfferView()
    {
        InitializeComponent();
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && IsVisible)
                Dispatcher.UIThread.Post(() => { if (IsEffectivelyVisible) this.BringIntoView(); }, DispatcherPriority.Loaded);
        };
    }
}
