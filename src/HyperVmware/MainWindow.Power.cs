using System.Windows;
using System.Windows.Input;
using HyperVmware.Models;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the power commands: the toolbar buttons,
/// the VM > Power menu and the power link of the virtual machine tab.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Does a power operation on the virtual machine of the open tab, or on the selected virtual machine.
    /// The command parameter is the <see cref="VmPowerAction"/>.
    /// </summary>
    public static readonly RoutedUICommand PowerCommand = new("Power", nameof(PowerCommand), typeof(MainWindow));

    /// <summary>
    /// Lets a power command run when its virtual machine has a connection, has no power operation
    /// in progress and is in a state that accepts the operation.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data. The parameter is the operation.</param>
    private void OnPowerCommandCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null
            && e.Parameter is VmPowerAction action
            && TargetVm(e.OriginalSource) is { } vm
            && _viewModel.ConnectionFor(vm) is not null
            && !_vmBusy.Contains(vm.Id)
            && VmPowerRules.IsAllowed(vm.State, action);
    }

    /// <summary>
    /// Does the power operation. Power Off and Reset ask the user first, because the guest can lose data.
    /// After the operation, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data. The parameter is the operation.</param>
    private async void OnPowerCommandExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is not VmPowerAction action
            || TargetVm(e.OriginalSource) is not { } vm
            || _viewModel.ConnectionFor(vm) is not { } connection
            || _vmBusy.Contains(vm.Id))
        {
            return;
        }

        if (VmPowerRules.NeedsConfirmation(action)
            && MessageBox.Show(
                this,
                $"Do you want to {VmPowerRules.Verb(action)} \"{vm.Name}\"? The guest operating system does not shut down, and unsaved data in the guest is lost.",
                "Hyper-VMware",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunVmOperationAsync(vm, () => App.GetPowerService(connection).ChangeStateAsync(vm.Id, action));
    }
}
