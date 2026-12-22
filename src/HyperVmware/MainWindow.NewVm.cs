using System.Windows;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Services.Provisioning;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.NewVm;
using HyperVmware.Views;
using HyperVmware.Views.NewVm;

namespace HyperVmware;

/// <summary>
/// The part of the main window that opens the New Virtual Machine wizard.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Runs the New command (File menu, Home tile, Ctrl+N): shows the New Virtual Machine wizard.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private void OnNewVmExecuted(object sender, System.Windows.Input.ExecutedRoutedEventArgs e) => OnNewVmClick(sender, e);

    /// <summary>
    /// Shows the New Virtual Machine wizard for the connected host. After a creation, the method
    /// refreshes the list and opens the tab of the new virtual machine, so that its console shows the installation.
    /// </summary>
    /// <param name="sender">The menu item, the toolbar button or the Home tile.</param>
    /// <param name="e">Not used.</param>
    private async void OnNewVmClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Connection is null)
        {
            MessageBox.Show(this, "Connect to a Hyper-V host first.", "New Virtual Machine", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        IVmProvisioner provisioner = VmProvisionerFactory.Create(_viewModel.Connection);
        // The default folder from Edit > Preferences is a folder of this computer, so it applies only to the local host.
        string? folder = _viewModel.Connection.IsLocal ? App.Preferences.Current.DefaultVmFolder : null;
        var wizard = new NewVmWizardViewModel(provisioner, _viewModel.HostName, _viewModel.VirtualMachines.Select(v => v.Name), folder);
        if (new NewVmWizard(wizard) { Owner = this }.ForHost(_viewModel.Connection).ShowDialog() != true || wizard.CreatedVmId is not { } id)
        {
            return;
        }

        await _viewModel.RefreshAsync();
        VmItemViewModel? created = _viewModel.VirtualMachines.FirstOrDefault(v => v.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (created is not null)
        {
            _viewModel.SelectedVm = created;
            _viewModel.OpenVmCommand.Execute(created);
        }
    }
}
