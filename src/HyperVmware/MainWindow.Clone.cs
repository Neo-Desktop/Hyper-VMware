using System.Windows;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using HyperVmware.Views;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Clone Virtual Machine Wizard.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the Clone wizard for the virtual machine of the link, the open tab or the selection.
    /// After a good clone, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The menu item or link.</param>
    /// <param name="e">Not used.</param>
    private void OnCloneClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = (sender as FrameworkElement)?.DataContext as VmItemViewModel
            ?? _viewModel.SelectedTab as VmItemViewModel
            ?? _viewModel.SelectedVm;
        if (RequireConnection() is null)
        {
            return;
        }

        // Clone on the host of the virtual machine, which can be different from the current host.
        HostConnection? connection = _viewModel.ConnectionFor(vm);
        if (vm is null || connection is null)
        {
            MessageBox.Show(this, "Select a virtual machine to clone.", "Clone", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // The default folder from Edit > Preferences is a folder of this computer, so it applies only to the local host.
        string? folder = connection.IsLocal ? App.Preferences.Current.DefaultVmFolder : null;
        var viewModel = new CloneWizardViewModel(App.CreateCloneService(connection), vm, folder) { CanBrowse = connection.IsLocal };
        viewModel.Completed += async (_, _) => await _viewModel.RefreshAsync();
        new CloneWizard(viewModel) { Owner = this }.ShowDialog();
    }
}
