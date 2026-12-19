using System.Windows;
using HyperVmware.Manage;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;
using HyperVmware.Views.Disks;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Virtual Disk Utilities dialog (VM > Manage > Virtual Disk Utilities).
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

        var viewModel = new DiskUtilitiesViewModel(App.GetDiskService(connection), settings, vm.Id, vm.Name, vm.State);
        new DiskUtilitiesDialog(viewModel) { Owner = this }.ShowDialog();
        await _viewModel.RefreshAsync(force: true);
    }
}
