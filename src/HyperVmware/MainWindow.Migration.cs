using System.Windows;
using HyperVmware.Library;
using HyperVmware.Manage;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Migrate dialog: from the VM > Manage menu, from the context menu
/// of a virtual machine, and when the user drops a virtual machine on the node of a different host in the library.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the Migrate dialog for the virtual machine of a context menu, or for the selected virtual machine.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnMigrateClick(object sender, RoutedEventArgs e)
    {
        if (TargetVm(sender) is { } vm)
        {
            ShowMigrateDialog(vm, null);
        }
    }

    /// <summary>
    /// Gives true when a dragged item is a virtual machine that can move to the host of a host node:
    /// the node is a connected host that is not the host of the virtual machine.
    /// </summary>
    /// <param name="node">The node under the mouse.</param>
    /// <param name="item">The dragged item.</param>
    /// <returns>True when a drop opens the Migrate dialog.</returns>
    private static bool IsMigrationDrop(LibraryNodeViewModel node, object item) =>
        node is HostNodeViewModel { Host: { IsConnected: true } target }
        && item is VmItemViewModel { Host: { } source }
        && source != target;

    /// <summary>
    /// Opens the Migrate dialog. After a move to a different host, the library of the new host gets the tags and the
    /// folder of the virtual machine, and the lists of all hosts refresh.
    /// </summary>
    /// <param name="vm">The virtual machine to move.</param>
    /// <param name="preferredHost">The destination host to select first, or null.</param>
    private void ShowMigrateDialog(VmItemViewModel vm, HostViewModel? preferredHost)
    {
        if (IsBlockedByTemplate(vm, TemplateGuardedOperation.Migrate, "Migrate"))
        {
            return;
        }

        if (vm.Host is not { IsConnected: true } source)
        {
            MessageBox.Show(this, "Connect to the host of the virtual machine first.", "Migrate", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        List<string> destinations = _viewModel.Hosts
            .Where(h => h.IsConnected && h != source)
            .Select(h => h.Connection.DisplayName)
            .ToList();
        var viewModel = new MigrateDialogViewModel(
            App.CreateMigrationService(source.Connection),
            vm,
            source.Connection.DisplayName,
            destinations,
            preferredHost?.Connection.DisplayName,
            new LiveMigrationSetup(this));

        string vmId = vm.Id;
        viewModel.Completed += async (_, _) =>
        {
            if (viewModel.Options is { MovesHost: true, DestinationHost: { } name } && _viewModel.FindHost(name) is { } target)
            {
                VmLibrary.TransferEntry(source.Library.Library, target.Library.Library, vmId);
            }

            await _viewModel.RefreshAsync(force: true);
        };
        new MigrateDialog(viewModel, name => _viewModel.FindHost(name)?.Connection) { Owner = this }.ShowDialog();
    }
}
