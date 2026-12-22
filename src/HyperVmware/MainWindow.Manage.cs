using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HyperVmware.Manage;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that renames and deletes virtual machines (VM > Manage),
/// and gives the context menu of a virtual machine its target.
/// </summary>
public partial class MainWindow
{
    /// <summary>Gives a new name to the virtual machine of the command (F2 in the library and in the Home list).</summary>
    public static readonly RoutedUICommand RenameVmCommand = new("Rename...", nameof(RenameVmCommand), typeof(MainWindow));

    /// <summary>
    /// Removes the virtual machine of the command from the host and deletes its disks, after a confirmation
    /// (VMware Workstation: Manage > Delete from Disk; Delete in the library and in the Home list).
    /// </summary>
    public static readonly RoutedUICommand DeleteVmCommand = new("Delete from Disk...", nameof(DeleteVmCommand), typeof(MainWindow));

    /// <summary>
    /// Upgrades the configuration version of the virtual machine of the command, after a confirmation
    /// (Hyper-V Manager: Upgrade Configuration Version).
    /// </summary>
    public static readonly RoutedUICommand UpgradeVmCommand = new("Upgrade Configuration Version...", nameof(UpgradeVmCommand), typeof(MainWindow));

    /// <summary>The GUIDs of the virtual machines that have a power, rename or delete operation in progress.</summary>
    private readonly HashSet<string> _vmBusy = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tells if a power, rename or delete operation of this window is in progress on a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when an operation is in progress.</returns>
    internal bool HasVmOperation(VmItemViewModel vm) => _vmBusy.Contains(vm.Id);

    /// <summary>
    /// Tells if a virtual machine cannot accept an operation now: an operation is in progress, or an automatic revert or snapshot
    /// after a power off waits.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when the virtual machine is busy.</returns>
    private bool IsVmBusy(VmItemViewModel vm) => HasVmOperation(vm) || App.IsPowerOffActionPending(vm);

    /// <summary>
    /// Makes the commands of the virtual machine context menu start at the clicked library or list item,
    /// so that they act on the clicked virtual machine and not on the open tab.
    /// </summary>
    /// <param name="sender">The context menu.</param>
    /// <param name="e">Not used.</param>
    private void OnVmContextMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu { PlacementTarget: IInputElement target } menu)
        {
            SetCommandTarget(menu.Items, target);
        }
    }

    /// <summary>
    /// Sets the command target of the menu items and of their submenu items.
    /// </summary>
    /// <param name="items">The menu items.</param>
    /// <param name="target">The element where the commands start.</param>
    private static void SetCommandTarget(ItemCollection items, IInputElement target)
    {
        foreach (MenuItem item in items.OfType<MenuItem>())
        {
            if (item.Command is RoutedCommand)
            {
                item.CommandTarget = target;
            }

            SetCommandTarget(item.Items, target);
        }
    }

    /// <summary>
    /// Lets Rename and Template Mode run when the virtual machine has a connection and no operation in progress.
    /// Delete from Disk also needs a virtual machine that is off or suspended and is not a template.
    /// Upgrade Configuration Version needs a virtual machine that is off or suspended.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private void OnManageCommandCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        // WPF asks during InitializeComponent, before the constructor sets the view model.
        e.CanExecute = _viewModel is not null
            && TargetVm(e.OriginalSource) is { } vm
            && _viewModel.ConnectionFor(vm) is not null
            && !IsVmBusy(vm)
            && (e.Command != DeleteVmCommand || (VmManageRules.CanDelete(vm.State) && !vm.IsTemplate))
            && (e.Command != UpgradeVmCommand || VmManageRules.CanUpgrade(vm.State));
    }

    /// <summary>
    /// Asks for a new name and gives it to the virtual machine. The dialog shows again while the name is not correct.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private async void OnRenameVmExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVm(e.OriginalSource) is not { } vm
            || _viewModel.ConnectionFor(vm) is not { } connection
            || _viewModel.Library.Dialogs is not { } dialogs)
        {
            return;
        }

        string text = vm.Name;
        while (true)
        {
            if (dialogs.AskText("Rename Virtual Machine", $"Type a new name for \"{vm.Name}\":", text) is not { } typed)
            {
                return;
            }

            if (VmManageRules.ValidateName(typed, out string name) is { } error)
            {
                dialogs.ShowError("Rename Virtual Machine", error);
                text = typed;
                continue;
            }

            if (name != vm.Name)
            {
                await RunVmOperationAsync(vm, () => App.CreateManageService(connection).RenameAsync(vm.Id, name));
            }

            return;
        }
    }

    /// <summary>
    /// Asks the user to confirm, then removes the virtual machine from the host and deletes its disks.
    /// The folder and the tags of the virtual machine are removed from the library.
    /// When disks are kept or cannot be deleted, a message tells the user.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private async void OnDeleteVmExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVm(e.OriginalSource) is not { } vm
            || _viewModel.ConnectionFor(vm) is not { } connection
            || !VmManageRules.CanDelete(vm.State)
            || IsBlockedByTemplate(vm, TemplateGuardedOperation.DeleteVm, "Delete from Disk"))
        {
            return;
        }

        string host = vm.Host?.DisplayName ?? _viewModel.HostName;
        string question = $"Delete \"{vm.Name}\" from the disk?\n\n"
            + $"This removes the virtual machine, its snapshots and its saved state from {host}, and deletes its virtual hard disks. "
            + "Disks that another virtual machine uses, for example the parent disk of a linked clone, are kept.\n\n"
            + "You cannot undo this operation.";
        if (MessageBox.Show(this, question, "Delete from Disk", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            != MessageBoxResult.Yes)
        {
            return;
        }

        string name = vm.Name;
        VmDeleteResult? result = null;
        await RunVmOperationAsync(vm, async () =>
        {
            result = await App.CreateManageService(connection).DeleteAsync(vm.Id);
            _viewModel.Library.For(vm)?.Library.ForgetVm(vm.Id);
        });

        if (result?.Describe(name) is { } report)
        {
            MessageBox.Show(this, report, "Delete from Disk", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>
    /// Asks the user to confirm, then upgrades the configuration version of the virtual machine to the newest version
    /// that its host supports. A message tells the new version. The upgrade cannot be undone.
    /// </summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The command data.</param>
    private async void OnUpgradeVmExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (TargetVm(e.OriginalSource) is not { } vm
            || _viewModel.ConnectionFor(vm) is not { } connection
            || !VmManageRules.CanUpgrade(vm.State))
        {
            return;
        }

        string host = vm.Host?.DisplayName ?? _viewModel.HostName;
        string before = vm.ConfigurationVersion;
        string question = $"Upgrade the configuration version of \"{vm.Name}\"?\n\n"
            + $"The version is {before}. The upgrade gives it the newest version that {host} supports, "
            + "so that it can use the newest Hyper-V features.\n\n"
            + "After the upgrade, hosts with an older version of Hyper-V cannot run this virtual machine. You cannot undo this operation.";
        if (MessageBox.Show(this, question, "Upgrade Configuration Version", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            != MessageBoxResult.Yes)
        {
            return;
        }

        string name = vm.Name;
        string? after = null;
        await RunVmOperationAsync(vm, async () => after = await App.CreateManageService(connection).UpgradeConfigurationAsync(vm.Id));
        if (after is not null)
        {
            MessageBox.Show(this, VmManageRules.DescribeUpgrade(name, before, after), "Upgrade Configuration Version", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>
    /// Runs the Rename or the Delete from Disk command for a key in the library tree or in the Home list:
    /// F2 renames and Delete deletes. The command must be available for the item.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="target">The item that has the keyboard focus. Its data item is the virtual machine.</param>
    /// <returns>True when the key started a command.</returns>
    private static bool TryRunVmKey(Key key, IInputElement target)
    {
        RoutedCommand? command = key switch
        {
            Key.F2 => RenameVmCommand,
            Key.Delete => DeleteVmCommand,
            _ => null,
        };

        if (command is null || !command.CanExecute(null, target))
        {
            return false;
        }

        command.Execute(null, target);
        return true;
    }

    /// <summary>
    /// Runs one operation on a virtual machine: power, rename or delete. The virtual machine accepts no other operation
    /// until this one ends. An error shows in a message box. After the operation, the virtual machine list refreshes.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>A task that completes after the refresh.</returns>
    private async Task RunVmOperationAsync(VmItemViewModel vm, Func<Task> operation)
    {
        if (!_vmBusy.Add(vm.Id))
        {
            return;
        }

        CommandManager.InvalidateRequerySuggested();
        try
        {
            await operation();
        }
        catch (HyperVServiceException ex)
        {
            MessageBox.Show(this, ex.Message, "Hyper-VMware", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _vmBusy.Remove(vm.Id);
            await _viewModel.RefreshAsync(force: true);
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
