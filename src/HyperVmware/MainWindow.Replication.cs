using System.Windows;
using HyperVmware.Models.Replication;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Replication;
using HyperVmware.Views;
using HyperVmware.Views.Replication;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Hyper-V Replica dialogs: VM > Manage > Replication
/// and Edit > Replica Server Settings.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the Replication dialog for the virtual machine of the open tab, or else for the selected virtual machine.
    /// After the dialog closes, the list refreshes, because a failover changes the roles and the states.
    /// </summary>
    /// <param name="sender">The menu item or the link.</param>
    /// <param name="e">Not used.</param>
    private async void OnReplicationClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = (sender as FrameworkElement)?.DataContext as VmItemViewModel
            ?? _viewModel.SelectedTab as VmItemViewModel
            ?? _viewModel.SelectedVm;
        HostConnection? connection = _viewModel.ConnectionFor(vm);
        if (vm is null || connection is null)
        {
            MessageBox.Show(this, "Connect to a host and select a virtual machine first.", "Replication", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var viewModel = new ReplicationViewModel(
            App.GetReplicationService(connection), vm.Id, vm.Name, new MessageBoxPrompt(() => this), FindReplicaPeer);
        new ReplicationDialog(viewModel) { Owner = this }.ShowDialog();
        await _viewModel.RefreshAsync(force: true);
    }

    /// <summary>
    /// Opens the Replica Server Settings dialog for the current host.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnReplicaServerSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Connection is not { } connection)
        {
            return;
        }

        var viewModel = new ReplicaServerSettingsViewModel(App.GetReplicationService(connection), _viewModel.HostName);
        new ReplicaServerSettingsDialog(viewModel) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Finds a connected host by a server name of the replication settings, for the steps of a planned failover on the Replica server.
    /// </summary>
    /// <param name="serverName">The server name, for example "hv-dr01.contoso.com".</param>
    /// <returns>The services of the host, or null when the application is not connected to it.</returns>
    private ReplicaPeer? FindReplicaPeer(string serverName)
    {
        HostViewModel? host = _viewModel.Hosts.FirstOrDefault(h => h.IsConnected
            && (ReplicationRules.SameServer(h.Connection.Host, serverName) || ReplicationRules.SameServer(h.DisplayName, serverName)));
        return host is null
            ? null
            : new ReplicaPeer(host.DisplayName, App.GetReplicationService(host.Connection), App.GetPowerService(host.Connection));
    }
}
