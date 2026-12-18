using System.Windows;
using System.Windows.Input;
using HyperVmware.Models;
using HyperVmware.Services;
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

    /// <summary>The GUIDs of the virtual machines that have a power operation in progress.</summary>
    private readonly HashSet<string> _powerBusy = new(StringComparer.OrdinalIgnoreCase);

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
            && SnapshotTarget() is { } vm
            && _viewModel.ConnectionFor(vm) is not null
            && !_powerBusy.Contains(vm.Id)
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
            || SnapshotTarget() is not { } vm
            || _viewModel.ConnectionFor(vm) is not { } connection
            || !_powerBusy.Add(vm.Id))
        {
            return;
        }

        try
        {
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

            await App.GetPowerService(connection).ChangeStateAsync(vm.Id, action);
        }
        catch (HyperVServiceException ex)
        {
            MessageBox.Show(this, ex.Message, "Hyper-VMware", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _powerBusy.Remove(vm.Id);
            await _viewModel.RefreshAsync(force: true);
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
