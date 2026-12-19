using System.Windows;
using HyperVmware.Models;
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

        ShowCloneWizard(vm, this, null);
    }

    /// <summary>
    /// Opens the Clone wizard for a virtual machine. After a good clone, the virtual machine list refreshes.
    /// </summary>
    /// <param name="vm">The source virtual machine. Null shows a message.</param>
    /// <param name="owner">The owner window of the wizard, for example the snapshot manager.</param>
    /// <param name="snapshot">The snapshot to select as the clone source, or null for the current state.</param>
    private void ShowCloneWizard(VmItemViewModel? vm, Window owner, VmSnapshotInfo? snapshot)
    {
        // Clone on the host of the virtual machine, which can be different from the current host.
        HostConnection? connection = _viewModel.ConnectionFor(vm);
        if (vm is null || connection is null)
        {
            MessageBox.Show(owner, "Select a virtual machine to clone.", "Clone", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // The default folder from Edit > Preferences is a folder of this computer, so it applies only to the local host.
        string? folder = connection.IsLocal ? App.Preferences.Current.DefaultVmFolder : null;
        var viewModel = new CloneWizardViewModel(App.CreateCloneService(connection), vm, folder)
        {
            CanBrowse = connection.IsLocal,
            InitialSnapshot = snapshot,
        };
        viewModel.Completed += async (_, _) => await _viewModel.RefreshAsync();
        new CloneWizard(viewModel) { Owner = owner }.ShowDialog();
    }
}
