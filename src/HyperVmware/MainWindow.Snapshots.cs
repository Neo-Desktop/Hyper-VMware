using System.Windows;
using System.Windows.Input;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Settings;
using HyperVmware.ViewModels.Snapshots;
using HyperVmware.Views.Settings;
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
    /// Lets Take Snapshot and Revert to Snapshot run when at least one of their virtual machines has a connection.
    /// These commands act on all selected virtual machines.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnSnapshotCommandCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null && TargetVms(e.OriginalSource).Any(vm => _viewModel.ConnectionFor(vm) is not null);
    }

    /// <summary>
    /// Lets the Snapshot Manager open when the command has one virtual machine with a connection.
    /// The Snapshot Manager shows the tree of one virtual machine, so it does not open for a multiple selection.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnSnapshotManagerCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null
            && TargetVms(e.OriginalSource) is [var vm]
            && _viewModel.ConnectionFor(vm) is not null;
    }

    /// <summary>
    /// Opens the Snapshot Manager of the virtual machine. The Clone and Export buttons of the window open the Clone wizard
    /// and the Export dialog for the selected snapshot. After a change, the virtual machine list refreshes.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnSnapshotManagerExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVms(e.OriginalSource) is not [var vm] || _viewModel.ConnectionFor(vm) is not { } connection)
        {
            return;
        }

        var transfers = new SnapshotTransfers(this, vm, connection);
        if (CreateSnapshotManager(vm, transfers) is not { } manager)
        {
            return;
        }

        var window = new SnapshotManagerWindow(manager) { Owner = this };
        transfers.Owner = window;
        window.ShowDialog();
    }

    /// <summary>
    /// Takes a snapshot without the Snapshot Manager window. For a multiple selection, the user types the name one time,
    /// and each virtual machine gets a snapshot with that name.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private async void OnTakeSnapshotExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        IReadOnlyList<VmItemViewModel> targets = TargetVms(e.OriginalSource);
        if (targets.Count > 1)
        {
            await TakeSnapshotsAsync(targets);
        }
        else if (targets.Count == 1 && CreateSnapshotManager(targets[0]) is { } manager)
        {
            await RunSnapshotCommandAsync(manager, manager.TakeAsync);
        }
    }

    /// <summary>
    /// Goes back to the current snapshot without the Snapshot Manager window. For a multiple selection, the user confirms one time,
    /// and each virtual machine goes back to its own current snapshot.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private async void OnRevertSnapshotExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        IReadOnlyList<VmItemViewModel> targets = TargetVms(e.OriginalSource);
        if (targets.Count > 1)
        {
            await RevertSnapshotsAsync(targets);
            return;
        }

        if (targets.Count == 0 || CreateSnapshotManager(targets[0]) is not { } manager)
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
    /// Makes a snapshot manager view model for a virtual machine. After a change, the virtual machine list refreshes.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="transfers">Opens the Clone wizard and the Export dialog for a snapshot. Null when there is no window.</param>
    /// <returns>The view model, or null when the virtual machine has no connection.</returns>
    private SnapshotManagerViewModel? CreateSnapshotManager(VmItemViewModel vm, ISnapshotTransfers? transfers = null)
    {
        if (_viewModel.ConnectionFor(vm) is not { } connection)
        {
            return null;
        }

        var manager = new SnapshotManagerViewModel(App.GetSnapshotService(connection), vm.Id, vm.Name, new DialogSnapshotPrompts(), transfers)
        {
            IsTemplate = vm.IsTemplate,
        };
        manager.Changed += async (_, _) => await _viewModel.RefreshAsync();
        return manager;
    }

    /// <summary>
    /// Asks one time for a name and a description, then takes a snapshot of each selected virtual machine.
    /// </summary>
    /// <param name="targets">The selected virtual machines.</param>
    /// <returns>A task that completes when all snapshots are done.</returns>
    private async Task TakeSnapshotsAsync(IReadOnlyList<VmItemViewModel> targets)
    {
        var dialog = new TakeSnapshotDialog(
            "Take Snapshot",
            $"Take a snapshot of each of the {targets.Count} selected virtual machines. All the snapshots get the same name and description.",
            $"Snapshot {DateTime.Now:yyyy-MM-dd HH.mm}")
        { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not { } details)
        {
            return;
        }

        await RunSnapshotBatchAsync(targets, "Take Snapshot", "Taking snapshots", new FixedSnapshotPrompts(details), async manager =>
        {
            await manager.TakeAsync();
            return GroupStepOutcome.Completed;
        });
    }

    /// <summary>
    /// Asks the user one time, then takes each selected virtual machine back to its current snapshot.
    /// A virtual machine without a snapshot does not change.
    /// </summary>
    /// <param name="targets">The selected virtual machines.</param>
    /// <returns>A task that completes when all virtual machines are done.</returns>
    private async Task RevertSnapshotsAsync(IReadOnlyList<VmItemViewModel> targets)
    {
        MessageBoxResult answer = MessageBox.Show(
            this,
            $"Revert {targets.Count} virtual machines to their current snapshots? The current state of each virtual machine is lost. "
                + "A virtual machine that is on is turned off first. A virtual machine without a snapshot does not change.",
            "Revert to Snapshot",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await RunSnapshotBatchAsync(targets, "Revert to Snapshot", "Reverting", new FixedSnapshotPrompts(), async manager =>
        {
            if (manager.CurrentSnapshot is null)
            {
                return GroupStepOutcome.Skipped;
            }

            await manager.RevertAsync();
            return GroupStepOutcome.Completed;
        });
    }

    /// <summary>
    /// Runs one snapshot operation on each virtual machine, some at the same time (see <see cref="GroupOperation"/>).
    /// The status bar shows the progress. At the end, a message shows the errors and the virtual machines that were skipped.
    /// </summary>
    /// <param name="targets">The virtual machines.</param>
    /// <param name="title">The title of the message.</param>
    /// <param name="verb">The progress text, for example "Taking snapshots".</param>
    /// <param name="prompts">The answers that the user gave one time for all virtual machines.</param>
    /// <param name="operation">Runs the operation on the loaded snapshot tree of one virtual machine.</param>
    /// <returns>A task that completes when all virtual machines are done.</returns>
    private async Task RunSnapshotBatchAsync(
        IReadOnlyList<VmItemViewModel> targets,
        string title,
        string verb,
        ISnapshotPrompts prompts,
        Func<SnapshotManagerViewModel, Task<GroupStepOutcome>> operation)
    {
        List<VmItemViewModel> members = targets.Where(vm => _viewModel.ConnectionFor(vm) is not null).ToList();
        if (members.Count == 0)
        {
            return;
        }

        _viewModel.ActivityText = $"{verb} (0 of {members.Count} done)";
        try
        {
            GroupResult<VmItemViewModel> result = await GroupOperation.RunAsync<VmItemViewModel>(
                members,
                async (vm, _) =>
                {
                    var manager = new SnapshotManagerViewModel(App.GetSnapshotService(_viewModel.ConnectionFor(vm)!), vm.Id, vm.Name, prompts)
                    {
                        IsTemplate = vm.IsTemplate,
                    };
                    await manager.LoadAsync();
                    ThrowOnError(manager);
                    GroupStepOutcome outcome = await operation(manager);
                    ThrowOnError(manager);
                    return outcome;
                },
                progress: new Progress<int>(done => _viewModel.ActivityText = $"{verb} ({done} of {members.Count} done)"));

            var lines = new List<string>();
            if (!result.Succeeded)
            {
                lines.Add($"These virtual machines gave an error:\n{result.FormatErrors(m => m.Name)}");
            }

            if (result.Skipped.Count > 0)
            {
                lines.Add($"These virtual machines have no snapshot and did not change: {string.Join(", ", result.Skipped.Select(m => m.Name))}.");
            }

            if (lines.Count > 0)
            {
                MessageBox.Show(
                    this,
                    string.Join("\n\n", lines),
                    title,
                    MessageBoxButton.OK,
                    result.Succeeded ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
        }
        finally
        {
            _viewModel.ActivityText = null;
            await _viewModel.RefreshAsync(force: true);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Changes the error of a snapshot manager to an exception, so that the group operation records it for its virtual machine.
    /// </summary>
    /// <param name="manager">The snapshot manager view model.</param>
    /// <exception cref="InvalidOperationException">The manager has an error.</exception>
    private static void ThrowOnError(SnapshotManagerViewModel manager)
    {
        if (manager.HasError)
        {
            throw new InvalidOperationException(manager.ErrorText);
        }
    }

    /// <summary>
    /// Opens the settings, the Clone wizard and the Export dialog for a snapshot of the Snapshot Manager, on top of its window.
    /// </summary>
    private sealed class SnapshotTransfers : ISnapshotTransfers
    {
        private readonly MainWindow _main;
        private readonly VmItemViewModel _vm;
        private readonly HostConnection _connection;

        /// <summary>
        /// Makes the operations for one virtual machine.
        /// </summary>
        /// <param name="main">The main window, which opens the dialogs.</param>
        /// <param name="vm">The virtual machine of the snapshot manager.</param>
        /// <param name="connection">The host of the virtual machine.</param>
        public SnapshotTransfers(MainWindow main, VmItemViewModel vm, HostConnection connection)
        {
            _main = main;
            _vm = vm;
            _connection = connection;
        }

        /// <summary>The owner window of the dialogs. The main window until the snapshot manager window is made.</summary>
        public Window? Owner { get; set; }

        /// <inheritdoc />
        public void ShowSettings(VmSnapshotInfo snapshot)
        {
            if (VmSettingsServiceFactory.Create(_vm.Host?.Service ?? _main._viewModel.Service) is { } service)
            {
                new VmSettingsDialog(new VmSettingsDialogViewModel(service, _vm.Id, _vm.Name, snapshot)) { Owner = Owner ?? _main }.ShowDialog();
            }
        }

        /// <inheritdoc />
        public void Clone(VmSnapshotInfo snapshot) => _main.ShowCloneWizard(_vm, Owner ?? _main, snapshot);

        /// <inheritdoc />
        public void Export(VmSnapshotInfo snapshot) => ShowExportDialog(_vm, _connection, Owner ?? _main, snapshot);
    }
}
