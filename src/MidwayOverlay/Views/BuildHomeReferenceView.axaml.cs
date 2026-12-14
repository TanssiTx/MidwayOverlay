using Avalonia.Controls;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Views;

public partial class BuildHomeReferenceView : UserControl
{
    public BuildWorkspaceViewModel? ViewModel => DataContext as BuildWorkspaceViewModel;
    public BuildHomeReferenceView() => InitializeComponent();
}
