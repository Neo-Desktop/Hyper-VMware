using System.Windows.Threading;
using HyperVmware.Models;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Snapshots;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that runs AutoProtect: snapshots at a fixed interval while a virtual machine runs.
/// </summary>
public partial class App
{
    private DispatcherTimer? _autoProtectTimer;

    /// <summary>
    /// Makes the AutoProtect store and gives it to the settings services. Call this before the main window is made.
    /// </summary>
    /// <param name="demo">True in demo mode: the settings stay in memory.</param>
    /// <returns>The store.</returns>
    private static IAutoProtectStore CreateAutoProtectStore(bool demo)
    {
        IAutoProtectStore store = demo ? new MemoryAutoProtectStore() : new AutoProtectStore();
        VmSettingsServiceFactory.AutoProtectStore = store;
        return store;
    }

    /// <summary>
    /// Starts the AutoProtect timer. Each <see cref="AutoProtectScheduler.TickInterval"/>, the scheduler does the work
    /// that is due for the running virtual machines of the connected hosts. After a new snapshot, the list refreshes.
    /// An error shows in the status bar until a later tick has no error.
    /// </summary>
    /// <param name="store">The AutoProtect settings.</param>
    /// <param name="viewModel">The main view model.</param>
    private void StartAutoProtect(IAutoProtectStore store, MainViewModel viewModel)
    {
        var scheduler = new AutoProtectScheduler(store);
        string? shownError = null;
        _autoProtectTimer = new DispatcherTimer { Interval = AutoProtectScheduler.TickInterval };
        _autoProtectTimer.Tick += async (_, _) =>
        {
            var targets = viewModel.VirtualMachines
                .Where(v => v.State == VmState.Running && v.Host is { IsConnected: true })
                .Select(v => new AutoProtectTarget(v.Host!.DisplayName, v.Id, v.Name, GetSnapshotService(v.Host.Connection), v.IsTemplate))
                .ToList();
            if (targets.Count == 0)
            {
                return;
            }

            IReadOnlyList<AutoProtectResult> results = await scheduler.RunDueAsync(targets);
            AutoProtectResult? failed = results.FirstOrDefault(r => r.Error is not null);
            if (failed is not null)
            {
                shownError = $"AutoProtect, {failed.Target.VmName}: {failed.Error}";
                viewModel.ActivityText = shownError;
            }
            else if (shownError is not null && viewModel.ActivityText == shownError)
            {
                viewModel.ActivityText = null;
                shownError = null;
            }

            if (results.Any(r => r.Taken || r.Deleted > 0))
            {
                await viewModel.RefreshAsync(force: true);
            }
        };
        _autoProtectTimer.Start();
    }

    /// <summary>
    /// Stops the AutoProtect timer.
    /// </summary>
    private void StopAutoProtect()
    {
        _autoProtectTimer?.Stop();
        _autoProtectTimer = null;
    }
}
