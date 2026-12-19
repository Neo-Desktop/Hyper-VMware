using System.Windows;
using System.Windows.Input;
using HyperVmware.Library;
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
    /// Does a power operation on the virtual machine of the open tab, or on the selected virtual machines.
    /// The command parameter is the <see cref="VmPowerAction"/>.
    /// </summary>
    public static readonly RoutedUICommand PowerCommand = new("Power", nameof(PowerCommand), typeof(MainWindow));

    /// <summary>
    /// Lets a power command run when at least one of its virtual machines has a connection, has no power operation
    /// in progress and is in a state that accepts the operation.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data. The parameter is the operation.</param>
    private void OnPowerCommandCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null
            && e.Parameter is VmPowerAction action
            && TargetVms(e.OriginalSource).Any(vm => CanChangePower(vm, action));
    }

    /// <summary>
    /// Does the power operation. Power Off and Reset ask the user first, because the guest can lose data.
    /// With more than one target, the operation runs on all of them (see <see cref="RunSelectionPowerAsync"/>).
    /// After the operation, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data. The parameter is the operation.</param>
    private async void OnPowerCommandExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is not VmPowerAction action)
        {
            return;
        }

        IReadOnlyList<VmItemViewModel> targets = TargetVms(e.OriginalSource);
        if (targets.Count > 1)
        {
            await RunSelectionPowerAsync(targets, action);
            return;
        }

        if (targets.Count == 0 || targets[0] is not { } vm || !CanChangePower(vm, action) || _viewModel.ConnectionFor(vm) is not { } connection)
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

    /// <summary>
    /// Gives true when a virtual machine accepts a power operation now: it has a connection, no operation is in progress
    /// and its state accepts the operation.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="action">The power operation.</param>
    /// <returns>True when the operation can run.</returns>
    private bool CanChangePower(VmItemViewModel vm, VmPowerAction action) =>
        _viewModel.ConnectionFor(vm) is not null && !_vmBusy.Contains(vm.Id) && VmPowerRules.IsAllowed(vm.State, action);

    /// <summary>
    /// Does a power operation on the selected virtual machines, some at the same time (see <see cref="GroupOperation"/>).
    /// The virtual machines whose state does not accept the operation are skipped. The selection can have virtual machines of more than one host.
    /// </summary>
    /// <param name="targets">The selected virtual machines.</param>
    /// <param name="action">The power operation.</param>
    /// <returns>A task that completes when the operation is done on all virtual machines.</returns>
    private Task RunSelectionPowerAsync(IReadOnlyList<VmItemViewModel> targets, VmPowerAction action)
    {
        List<VmItemViewModel> members = targets.Where(vm => CanChangePower(vm, action)).ToList();
        string verb = TeamPower.ProgressVerb(action);
        return RunPowerBatchAsync(
            null,
            "Selection",
            string.Empty,
            members,
            action,
            progress => GroupOperation.RunAsync<VmItemViewModel>(
                members,
                async (vm, ct) =>
                {
                    await App.GetPowerService(_viewModel.ConnectionFor(vm)!).ChangeStateAsync(vm.Id, action, ct);

                    // Show the new state at once, also while the other virtual machines change.
                    _ = _viewModel.RefreshAsync(force: true);
                    return GroupStepOutcome.Completed;
                },
                progress: new Progress<int>(done =>
                    progress.Report(new TeamPowerProgress(done, members.Count, $"{verb} {members.Count} virtual machines ({done} done)")))));
    }
}
