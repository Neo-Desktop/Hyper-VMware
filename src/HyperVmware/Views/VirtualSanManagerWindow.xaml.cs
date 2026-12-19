using HyperVmware.ViewModels.Storage;

namespace HyperVmware.Views;

/// <summary>
/// The Virtual SAN Manager window. It uses <see cref="VirtualSanManagerViewModel"/> for its data.
/// </summary>
public partial class VirtualSanManagerWindow : HostToolWindow
{
    /// <summary>
    /// Makes the window and starts to read the virtual SANs.
    /// </summary>
    /// <param name="viewModel">The view model of the manager.</param>
    public VirtualSanManagerWindow(VirtualSanManagerViewModel viewModel)
    {
        InitializeComponent();
        viewModel.Confirm = Ask;
        Attach(viewModel);
    }

    /// <inheritdoc />
    protected override string ToolName => "Virtual SAN Manager";
}
