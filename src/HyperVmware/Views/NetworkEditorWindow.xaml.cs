using System.Windows;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using HyperVmware.ViewModels.Network;

namespace HyperVmware.Views;

/// <summary>
/// The Virtual Network Editor window. It uses <see cref="NetworkEditorViewModel"/> for its data.
/// </summary>
public partial class NetworkEditorWindow : HostToolWindow
{
    private readonly NetworkEditorViewModel _viewModel;

    /// <summary>
    /// Makes the window and starts to read the switches.
    /// </summary>
    /// <param name="viewModel">The view model of the editor.</param>
    public NetworkEditorWindow(NetworkEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _viewModel.Confirm = Ask;
        Attach(viewModel);
    }

    /// <inheritdoc />
    protected override string ToolName => "Virtual Network Editor";

    /// <summary>
    /// Opens the NAT settings (port forwarding) of the selected switch.
    /// </summary>
    /// <param name="sender">The NAT Settings button.</param>
    /// <param name="e">Not used.</param>
    private void OnNatSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedSwitch is { } item)
        {
            new NatSettingsDialog(item) { Owner = this }.ShowDialog();
        }
    }

    /// <summary>
    /// Opens the MAC Address Range dialog of the host. The dialog writes the range when the user clicks OK.
    /// </summary>
    /// <param name="sender">The MAC Address Range button.</param>
    /// <param name="e">Not used.</param>
    private void OnMacRangeClick(object sender, RoutedEventArgs e)
    {
        new MacAddressRangeDialog(new MacAddressRangeViewModel(_viewModel.Service)) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Opens the DHCP settings of the selected switch. The switch gets the settings when the user clicks OK.
    /// </summary>
    /// <param name="sender">The DHCP Settings button.</param>
    /// <param name="e">Not used.</param>
    private void OnDhcpSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedSwitch is not { } item)
        {
            return;
        }

        DhcpScopeSettings? settings = item.SettingsForDhcpDialog(out Ipv4Subnet? subnet);
        if (subnet is not { } server)
        {
            MessageBox.Show(this, "Type the host IP address and the subnet mask first. The DHCP service uses them.",
                "DHCP Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialogModel = new DhcpSettingsViewModel(item.Name, server, item.IsNat, settings);
        var dialog = new DhcpSettingsDialog(dialogModel, _viewModel.Service, item.Original.Id) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result is { } result)
        {
            item.ApplyDhcpSettings(result);
        }
    }
}
