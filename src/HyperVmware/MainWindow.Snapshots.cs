using System.Windows;
using System.Windows.Input;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Snapshots;
using HyperVmware.Views.Snapshots;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the VM > Snapshot commands and opens the Snapshot Manager.
/// </summary>
public partial class MainWindow
{
    /// <summary>Takes a snapshot of the virtual machine of the open tab, or of the selected virtual machine.</summary>
    public static readonly RoutedUICommand TakeSnapshotCommand = new(
        "Take Snapshot...", nameof(TakeSnapshotCommand), typeof(MainWindow));

    /// <summary>Goes back to the snapshot that the current state comes from (VMware: Revert to Snapshot).</summary>
    public static readonly RoutedUICommand RevertSnapshotCommand = new(
        "Revert to Snapshot", nameof(RevertSnapshotCommand), typeof(MainWindow));

    /// <summary>Opens the Snapshot Manager (Ctrl+M, as in VMware Workstation).</summary>
    public static readonly RoutedUICommand SnapshotManagerCommand = new(
        "Snapshot Manager...",
        nameof(SnapshotManagerCommand),
        typeof(MainWindow),
        new InputGestureCollection { new KeyGesture(Key.M, ModifierKeys.Control) });

    /// <summary>
    /// Lets the snapshot commands run when a host is connected and a virtual machine is selected.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnSnapshotCommandCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null && _viewModel.Connection is not null && SnapshotTarget() is not null;
    }

    /// <summary>
    /// Opens the Snapshot Manager of the virtual machine. After it closes, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private void OnSnapshotManagerExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (CreateSnapshotManager() is not { } manager)
        {
            return;
        }

        var window = new SnapshotManagerWindow(manager) { Owner = this };
        window.ShowDialog();
    }

    /// <summary>
    /// Takes a snapshot without the Snapshot Manager window.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private async void OnTakeSnapshotExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (CreateSnapshotManager() is { } manager)
        {
            await RunSnapshotCommandAsync(manager, manager.TakeAsync);
        }
    }

    /// <summary>
    /// Goes back to the current snapshot without the Snapshot Manager window.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">Not used.</param>
    private async void OnRevertSnapshotExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (CreateSnapshotManager() is not { } manager)
        {
            return;
        }

        await RunSnapshotCommandAsync(manager, async () =>
        {
            if (manager.CurrentSnapshot is null)
            {
                MessageBox.Show(this, $"\"{manager.VmName}\" has no snapshot to revert to.", "Revert to Snapshot",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            await manager.RevertAsync();
        });
    }

    /// <summary>
    /// Reads the snapshot tree, runs one snapshot operation and shows the error, if there is one.
    /// </summary>
    /// <param name="manager">The snapshot manager view model, without a window.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    private async Task RunSnapshotCommandAsync(SnapshotManagerViewModel manager, Func<Task> operation)
    {
        await manager.LoadAsync();
        if (!manager.HasError)
        {
            await operation();
        }

        if (manager.HasError)
        {
            MessageBox.Show(this, manager.ErrorText, "Snapshot", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Makes a snapshot manager view model for the virtual machine of the open tab, or for the selected virtual machine.
    /// </summary>
    /// <returns>The view model, or null when there is no connection or no virtual machine.</returns>
    private SnapshotManagerViewModel? CreateSnapshotManager()
    {
        if (SnapshotTarget() is not { } vm || _viewModel.ConnectionFor(vm) is not { } connection)
        {
            return null;
        }

        var manager = new SnapshotManagerViewModel(App.GetSnapshotService(connection), vm.Id, vm.Name, new DialogSnapshotPrompts());
        manager.Changed += async (_, _) => await _viewModel.RefreshAsync();
        return manager;
    }

    /// <summary>
    /// Gets the virtual machine for a snapshot command: the one of the open tab, or else the selected one.
    /// </summary>
    /// <returns>The virtual machine, or null.</returns>
    private VmItemViewModel? SnapshotTarget() => _viewModel.SelectedTab as VmItemViewModel ?? _viewModel.SelectedVm;
}
