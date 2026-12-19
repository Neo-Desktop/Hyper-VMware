using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the team and group power commands: the Team Settings dialog of a folder,
/// and the Power submenu of the host, folder and tag nodes, which powers on or off all their virtual machines together.
/// </summary>
public partial class MainWindow
{
    /// <summary>The power operations of the group Power submenu, with their menu texts.</summary>
    private static readonly (VmPowerAction Action, string Header)[] GroupPowerItems =
    {
        (VmPowerAction.PowerOn, "Power _On"),
        (VmPowerAction.ShutDown, "_Shut Down Guests"),
        (VmPowerAction.Suspend, "S_uspend"),
        (VmPowerAction.PowerOff, "Power O_ff"),
    };

    /// <summary>The keys of the groups that have a group power operation in progress.</summary>
    private readonly HashSet<string> _groupBusy = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Shows the Team Settings dialog of the folder of a context menu.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnTeamSettingsClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FolderNodeViewModel folder)
        {
            _viewModel.Library.For(folder)?.EditTeam(folder);
        }
    }

    /// <summary>
    /// Fills the Power submenu of a host, folder or tag node when it opens. Each item shows how many members accept the operation.
    /// </summary>
    /// <param name="sender">The Power menu item.</param>
    /// <param name="e">The event data.</param>
    private void OnGroupPowerSubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu || e.OriginalSource != menu || menu.DataContext is not LibraryNodeViewModel node
            || _viewModel.Library.For(node) is not { Host: { } host } library || library.GetGroup(node) is not { } group)
        {
            return;
        }

        string key = GroupKey(host, node);
        bool canRun = host.IsConnected && !_groupBusy.Contains(key);
        menu.Items.Clear();
        foreach ((VmPowerAction action, string header) in GroupPowerItems)
        {
            int count = group.Members.Count(m => VmPowerRules.IsAllowed(m.State, action));
            var item = new MenuItem { Header = $"{header} ({count})", IsEnabled = canRun && count > 0 };
            item.Click += async (_, _) => await RunGroupPowerAsync(host, key, group, action);
            menu.Items.Add(item);
        }

        if (group.IsTeam)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem
            {
                Header = $"Start delay: {TeamPower.FormatDelay(group.StartDelay)}",
                IsEnabled = false,
            });
        }
    }

    /// <summary>
    /// Does a power operation on all members of a group, with the rules of <see cref="TeamPower"/>.
    /// </summary>
    /// <param name="host">The host of the group.</param>
    /// <param name="key">The key of the group, from <see cref="GroupKey"/>.</param>
    /// <param name="group">The group.</param>
    /// <param name="action">The power operation.</param>
    /// <returns>A task that completes when the operation is done on all members.</returns>
    private Task RunGroupPowerAsync(HostViewModel host, string key, LibraryGroup group, VmPowerAction action)
    {
        IReadOnlyList<TeamPowerStep<VmItemViewModel>> plan = TeamPower.Plan(group.Members, m => m.State, action, group.StartDelay);
        List<VmItemViewModel> runs = plan.Where(s => s.Run).Select(s => s.Member).ToList();
        return RunPowerBatchAsync(
            key,
            group.Name,
            $" in \"{group.Name}\"",
            runs,
            action,
            async progress =>
            {
                var service = App.GetPowerService(host.Connection);
                return await TeamPower.RunAsync(
                    plan,
                    action,
                    m => m.Name,
                    async (m, ct) =>
                    {
                        await service.ChangeStateAsync(m.Id, action, ct);

                        // Show the new state at once, also while the team waits for the next member.
                        _ = _viewModel.RefreshAsync(force: true);
                    },
                    progress: progress);
            });
    }

    /// <summary>
    /// Runs a power operation on more than one virtual machine: a group of the library or the multiple selection.
    /// Power Off and Reset ask the user first. The virtual machines accept no other operation until the end.
    /// The status bar shows the progress, and a message shows the errors at the end.
    /// </summary>
    /// <param name="key">The key of the group, so that the same group does not run two operations at the same time. Null for no key.</param>
    /// <param name="label">The name in the status bar, for example the folder name.</param>
    /// <param name="where">The text after "virtual machines" in the messages, for example <c> in "Lab"</c>. Can be empty.</param>
    /// <param name="runs">The virtual machines that the operation changes.</param>
    /// <param name="action">The power operation.</param>
    /// <param name="run">Runs the operation with a progress for the status bar, and gives the result.</param>
    /// <returns>A task that completes when the operation is done on all virtual machines.</returns>
    private async Task RunPowerBatchAsync(
        string? key,
        string label,
        string where,
        IReadOnlyList<VmItemViewModel> runs,
        VmPowerAction action,
        Func<IProgress<TeamPowerProgress>, Task<GroupResult<VmItemViewModel>>> run)
    {
        if (runs.Count == 0 || (key is not null && !_groupBusy.Add(key)))
        {
            return;
        }

        try
        {
            if (VmPowerRules.NeedsConfirmation(action)
                && MessageBox.Show(
                    this,
                    $"Do you want to {VmPowerRules.Verb(action)} {runs.Count} virtual machines{where}? The guest operating systems do not shut down, and unsaved data in the guests is lost.",
                    "Hyper-VMware",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            var running = runs.Select(m => m.Id).Where(_vmBusy.Add).ToList();
            CommandManager.InvalidateRequerySuggested();
            var progress = new Progress<TeamPowerProgress>(p =>
                _viewModel.ActivityText = p.Text.Length == 0 ? null : $"{label}: {p.Text}");
            try
            {
                GroupResult<VmItemViewModel> result = await run(progress);
                if (!result.Succeeded)
                {
                    MessageBox.Show(
                        this,
                        $"Cannot {VmPowerRules.Verb(action)} all virtual machines{where}.\n\n{result.FormatErrors(m => m.Name)}",
                        "Hyper-VMware",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            finally
            {
                foreach (string id in running)
                {
                    _vmBusy.Remove(id);
                }
            }
        }
        catch (HyperVServiceException ex)
        {
            MessageBox.Show(this, ex.Message, "Hyper-VMware", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (key is not null)
            {
                _groupBusy.Remove(key);
            }

            _viewModel.ActivityText = null;
            await _viewModel.RefreshAsync(force: true);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Gives the key of a group, so that the same group does not run two power operations at the same time.
    /// </summary>
    /// <param name="host">The host of the group.</param>
    /// <param name="node">The node of the group.</param>
    /// <returns>The key, for example ".|folder|3f2a...".</returns>
    private static string GroupKey(HostViewModel host, LibraryNodeViewModel node) => node switch
    {
        FolderNodeViewModel folder => $"{host.Key}|folder|{folder.FolderId}",
        TagNodeViewModel tag => $"{host.Key}|tag|{tag.Tag}",
        _ => $"{host.Key}|host",
    };
}
