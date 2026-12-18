using System.Windows;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Export and Import dialogs, and the Import VMware or OVF dialog.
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

        var viewModel = new ExportDialogViewModel(App.CreateTransferService(connection), vm) { CanBrowse = connection.IsLocal };
        new ExportDialog(viewModel) { Owner = this }.ShowDialog();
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
