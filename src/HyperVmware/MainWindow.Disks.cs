using System.Windows;
using HyperVmware.Manage;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;
using HyperVmware.Views;
using HyperVmware.Views.Disks;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Virtual Disk Utilities dialog: for a virtual machine
/// (VM > Manage > Virtual Disk Utilities), or for the disk files of a host (Edit > Virtual Disk Utilities).
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the disk utilities for the virtual machine of the open tab, or else for the selected virtual machine.
    /// The dialog uses the services of the host of the virtual machine. After the dialog closes, the list refreshes,
    /// because a converted disk can change the virtual machine.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private async void OnDiskUtilitiesClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = _viewModel.SelectedTab as VmItemViewModel ?? _viewModel.SelectedVm;
        HostConnection? connection = _viewModel.ConnectionFor(vm);
        IVmSettingsService? settings = VmSettingsServiceFactory.Create(vm?.Host?.Service ?? _viewModel.Service);
        if (vm is null || connection is null || settings is null)
        {
            MessageBox.Show(this, "Connect to a host and select a virtual machine first.", "Virtual Disk Utilities", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (IsBlockedByTemplate(vm, TemplateGuardedOperation.EditDisks, "Virtual Disk Utilities"))
        {
            return;
        }

        var owner = new DiskOwner(settings, vm.Id, vm.Name, vm.State);
        ShowDiskUtilities(new DiskUtilitiesViewModel(App.GetDiskService(connection), DiskPrompt(), owner), connection);
        await _viewModel.RefreshAsync(force: true);
    }

    /// <summary>
    /// Opens the disk utilities for the disk files of the host of a host node, or of the current host.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnHostDiskUtilitiesClick(object sender, RoutedEventArgs e)
    {
        HostViewModel? host = HostOf(sender) ?? _viewModel.CurrentHost;
        if (host is not { IsConnected: true })
        {
            MessageBox.Show(this, "Connect to the host first.", "Virtual Disk Utilities", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ShowDiskUtilities(new DiskUtilitiesViewModel(App.GetDiskService(host.Connection), DiskPrompt(), host.DisplayName), host.Connection);
    }

    /// <summary>
    /// Shows the Virtual Disk Utilities dialog and waits until it closes.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    /// <param name="connection">The host of the disks. The Browse buttons show its files.</param>
    private void ShowDiskUtilities(DiskUtilitiesViewModel viewModel, HostConnection connection) =>
        new DiskUtilitiesDialog(viewModel) { Owner = this }.ForHost(connection).ShowDialog();

    /// <summary>
    /// Makes the prompt of the disk utilities. Its messages show above the open dialog.
    /// </summary>
    /// <returns>The prompt.</returns>
    private static MessageBoxPrompt DiskPrompt() =>
        new(() => Application.Current.Windows.OfType<DiskUtilitiesDialog>().FirstOrDefault());
}
