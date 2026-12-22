using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Snapshots;
using HyperVmware.ViewModels;
using HyperVmware.Views.Snapshots;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that runs the snapshot actions at power off (see <see cref="PowerOffMonitor"/>).
/// </summary>
public partial class App
{
    /// <summary>The time that the result of an action stays in the status bar. An error stays until a different text replaces it.</summary>
    private static readonly TimeSpan PowerOffResultTime = TimeSpan.FromSeconds(30);

    private static PowerOffMonitor? _powerOff;

    /// <summary>
    /// Tells if an automatic revert or snapshot after a power off waits or runs. The virtual machine must not start in this time.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>True when the virtual machine must stay off.</returns>
    public static bool IsPowerOffActionPending(VmItemViewModel vm) =>
        vm.Host is { } host && _powerOff?.IsHolding(host.DisplayName, vm.Id) == true;

    /// <summary>
    /// Starts the monitor. It gets the states after each refresh of the virtual machine list.
    /// </summary>
    /// <param name="demo">True in demo mode: the settings stay in memory.</param>
    /// <param name="window">The main window. It tells which virtual machines have an operation in progress.</param>
    /// <param name="viewModel">The main view model.</param>
    private static void StartPowerOffMonitor(bool demo, MainWindow window, MainViewModel viewModel)
    {
        IVmStore<PowerOffSettings> settings = demo ? new MemoryVmStore<PowerOffSettings>() : new PowerOffStore();
        IVmStore<PowerOffWatch> watch = demo ? new MemoryVmStore<PowerOffWatch>() : new PowerOffWatchStore();
        VmSettingsServiceFactory.PowerOffStore = settings;

        var monitor = new PowerOffMonitor(settings, watch, PowerOffDialog.AskAsync);
        monitor.Completed += async result =>
        {
            viewModel.ActivityText = result.Text;
            await viewModel.RefreshAsync(force: true);
            if (!result.IsError)
            {
                await Task.Delay(PowerOffResultTime);
                if (viewModel.ActivityText == result.Text)
                {
                    viewModel.ActivityText = null;
                }
            }
        };

        // Stop before the application closes its other windows. An open question then stays unanswered, and the next start asks it again.
        window.Closed += (_, _) => StopPowerOffMonitor();
        _powerOff = monitor;
        viewModel.Refreshed += async (_, _) => await monitor.ObserveAsync(viewModel.VirtualMachines
            .Where(v => v.Host is { IsConnected: true })
            .Select(v => new PowerOffTarget(
                v.Host!.DisplayName,
                v.Id,
                v.Name,
                v.State,
                GetSnapshotService(v.Host.Connection),
                v.IsTemplate,
                window.HasVmOperation(v),
                v.IsReplicated)));
    }

    /// <summary>
    /// Stops the monitor and closes its questions.
    /// </summary>
    private static void StopPowerOffMonitor()
    {
        _powerOff?.Dispose();
        _powerOff = null;
    }

    /// <summary>
    /// Connects a snapshot service to the monitor, so that Go To, Revert and Branch are not processed as a power off.
    /// </summary>
    /// <typeparam name="TService">The type of the service.</typeparam>
    /// <param name="service">The new service.</param>
    /// <returns>The same service.</returns>
    private static TService WatchReplacedState<TService>(TService service)
        where TService : SnapshotServiceBase
    {
        service.ReplacingState += vmId => _powerOff?.BeginReplaceState(vmId);
        service.ReplacedState += vmId => _powerOff?.EndReplaceState(vmId);
        return service;
    }
}
