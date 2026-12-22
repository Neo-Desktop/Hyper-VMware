using System.Windows;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Export and Import dialogs, the Export to OVF dialog, and the Import VMware or OVF dialog.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the Export dialog for the selected virtual machine, or for the virtual machine of the open tab.
    /// </summary>
    /// <param name="sender">The menu item or link.</param>
    /// <param name="e">Not used.</param>
    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = _viewModel.SelectedTab as VmItemViewModel ?? _viewModel.SelectedVm;
        if (RequireConnection() is not { } connection)
        {
            return;
        }

        if (vm is null)
        {
            MessageBox.Show(this, "Select a virtual machine to export.", "Export", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ShowExportDialog(vm, connection, this, null);
    }

    /// <summary>
    /// Opens the Export dialog for a virtual machine, or for one snapshot of it.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="connection">The host of the virtual machine.</param>
    /// <param name="owner">The owner window of the dialog, for example the snapshot manager.</param>
    /// <param name="snapshot">The snapshot to export as a new virtual machine, or null to export the virtual machine.</param>
    private static void ShowExportDialog(VmItemViewModel vm, HostConnection connection, Window owner, VmSnapshotInfo? snapshot)
    {
        var viewModel = new ExportDialogViewModel(App.CreateTransferService(connection), vm, snapshot) { CanBrowse = connection.IsLocal };
        new ExportDialog(viewModel) { Owner = owner }.ShowDialog();
    }

    /// <summary>
    /// Opens the Export to OVF dialog for the virtual machine of the open tab, or else for the selected virtual machine.
    /// The dialog uses the services of the host of the virtual machine.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnExportOvfClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = _viewModel.SelectedTab as VmItemViewModel ?? _viewModel.SelectedVm;
        HostConnection? connection = _viewModel.ConnectionFor(vm);
        IVmSettingsService? settings = VmSettingsServiceFactory.Create(vm?.Host?.Service ?? _viewModel.Service);
        if (vm is null || connection is null || settings is null)
        {
            MessageBox.Show(this, "Connect to a host and select a virtual machine first.", "Export to OVF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        new OvfExportDialog(App.CreateOvfExportDialog(connection, settings, vm)) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Opens the Import dialog. After a good import, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The menu item or tile.</param>
    /// <param name="e">Not used.</param>
    private void OnImportClick(object sender, RoutedEventArgs e)
    {
        if (RequireConnection() is not { } connection)
        {
            return;
        }

        var viewModel = new ImportDialogViewModel(App.CreateTransferService(connection)) { CanBrowse = connection.IsLocal };
        viewModel.Completed += async (_, _) => await _viewModel.RefreshAsync();
        new ImportDialog(viewModel) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Opens the Import VMware or OVF dialog. After a good import, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The menu item or tile.</param>
    /// <param name="e">Not used.</param>
    private void OnImportForeignClick(object sender, RoutedEventArgs e)
    {
        if (RequireConnection() is not { } connection)
        {
            return;
        }

        var viewModel = new ForeignImportDialogViewModel(App.CreateForeignImporter(connection)) { CanBrowse = connection.IsLocal };
        viewModel.Completed += async (_, _) => await _viewModel.RefreshAsync();
        new ForeignImportDialog(viewModel) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Gets the connection of the connected host. Shows a message when there is no connection.
    /// </summary>
    /// <returns>The connection, or null when no host is connected.</returns>
    private HostConnection? RequireConnection()
    {
        if (_viewModel.Connection is { } connection)
        {
            return connection;
        }

        MessageBox.Show(this, "Connect to a Hyper-V host first.", "Hyper-VMware", MessageBoxButton.OK, MessageBoxImage.Information);
        return null;
    }
}
