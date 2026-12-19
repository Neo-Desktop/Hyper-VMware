using System.Windows;
using HyperVmware.ViewModels.Metering;

namespace HyperVmware.Views.Metering;

/// <summary>
/// The "Resource Metering" window of one virtual machine. It shows the values of the Hyper-V command Measure-VM,
/// and turns metering on or off or resets it. The window reads the values when it opens and when the user clicks Refresh.
/// </summary>
public partial class ResourceMeteringDialog : Window
{
    /// <summary>
    /// Makes the window. The values load when the window shows.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public ResourceMeteringDialog(ResourceMeteringViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.RefreshAsync();
    }
}
