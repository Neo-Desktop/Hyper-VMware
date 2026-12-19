using System.Windows;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Metering;
using HyperVmware.Views.Metering;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Resource Metering dialog (VM > Manage > Resource Metering).
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the Resource Metering dialog of the clicked virtual machine, the open tab or the selected virtual machine.
    /// </summary>
    /// <param name="sender">The menu item or the link.</param>
    /// <param name="e">Not used.</param>
    private void OnResourceMeteringClick(object sender, RoutedEventArgs e)
    {
        VmItemViewModel? vm = TargetVm(sender);
        if (vm is null || _viewModel.ConnectionFor(vm) is not { } connection)
        {
            MessageBox.Show(this, "Connect to a host and select a virtual machine first.", "Resource Metering", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var viewModel = new ResourceMeteringViewModel(
            App.GetMeteringService(connection),
            vm.Id,
            vm.Name,
            question => MessageBox.Show(this, question, "Resource Metering", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        new ResourceMeteringDialog(viewModel) { Owner = this }.ShowDialog();
    }
}
