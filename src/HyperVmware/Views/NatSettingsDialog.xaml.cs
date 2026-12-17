using System.Collections.ObjectModel;
using System.Windows;
using HyperVmware.Networking;
using HyperVmware.ViewModels.Network;

namespace HyperVmware.Views;

/// <summary>
/// The NAT Settings dialog. It edits a copy of the port forwarding rules of one switch.
/// The switch gets the rules only when the user clicks OK.
/// </summary>
public partial class NatSettingsDialog : Window
{
    private readonly SwitchItemViewModel _switch;
    private readonly ObservableCollection<PortForwardItemViewModel> _rules;

    /// <summary>
    /// Makes the dialog for one NAT switch.
    /// </summary>
    /// <param name="target">The switch that owns the rules.</param>
    public NatSettingsDialog(SwitchItemViewModel target)
    {
        InitializeComponent();
        _switch = target;
        _rules = new ObservableCollection<PortForwardItemViewModel>(
            target.PortForwards.Select(r => new PortForwardItemViewModel(r.ToModel())));
        RulesGrid.ItemsSource = _rules;

        NetworkText.Text = target.Name;
        bool valid = Ipv4Subnet.TryParse(target.SubnetAddressText, target.SubnetMaskText, out Ipv4Subnet subnet);
        SubnetText.Text = valid ? $"{subnet.NetworkText} (mask {subnet.MaskText})" : "(not set)";
        GatewayText.Text = valid ? subnet.AddressText : "(not set)";
    }

    /// <summary>
    /// Adds a TCP rule and starts to edit it. When the subnet is known, the address starts with the network part.
    /// </summary>
    /// <param name="sender">The Add button.</param>
    /// <param name="e">Not used.</param>
    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        string address = Ipv4Subnet.TryParse(_switch.SubnetAddressText, _switch.SubnetMaskText, out Ipv4Subnet subnet)
            ? Ipv4Subnet.FormatAddress(subnet.Network + 2)
            : string.Empty;

        var row = new PortForwardItemViewModel(new PortForward(ForwardProtocol.Tcp, 8080, address, 80));
        _rules.Add(row);
        RulesGrid.SelectedItem = row;
        RulesGrid.ScrollIntoView(row);
        RulesGrid.Focus();
    }

    /// <summary>
    /// Removes the selected rule.
    /// </summary>
    /// <param name="sender">The Remove button.</param>
    /// <param name="e">Not used.</param>
    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (RulesGrid.SelectedItem is PortForwardItemViewModel row)
        {
            _rules.Remove(row);
        }
    }

    /// <summary>
    /// Gives the rules to the switch and closes the dialog. The editor checks the rules when the user applies.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        RulesGrid.CommitEdit();
        RulesGrid.CommitEdit();
        _switch.ReplacePortForwards(_rules.Select(r => r.ToModel()));
        DialogResult = true;
    }
}
