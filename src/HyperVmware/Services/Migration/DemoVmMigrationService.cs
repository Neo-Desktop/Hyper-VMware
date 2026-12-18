using HyperVmware.Models;

namespace HyperVmware.Services.Migration;

/// <summary>
/// The migration service for demo mode (--demo). It does not use Hyper-V: it shows sample progress and then moves the
/// sample virtual machine to the new demo host with <see cref="DemoHyperVService.Relocate"/>, so that the next refresh shows the move.
/// </summary>
public sealed class DemoVmMigrationService : VmMigrationServiceBase
{
    private readonly TimeSpan _stepDelay;

    /// <summary>
    /// Makes the demo service for one host.
    /// </summary>
    /// <param name="source">The demo host that has the virtual machines.</param>
    /// <param name="stepDelay">The time of each sample step. Null gives 1 second. The unit tests use zero.</param>
    public DemoVmMigrationService(HostConnection source, TimeSpan? stepDelay = null)
        : base(source)
    {
        _stepDelay = stepDelay ?? TimeSpan.FromSeconds(1);
    }

    /// <inheritdoc />
    protected override Task<IReadOnlyList<string>> CheckCoreAsync(
        string vmId, VmMigrationOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

    /// <inheritdoc />
    protected override async Task MigrateCoreAsync(
        string vmId,
        VmState state,
        VmMigrationOptions options,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        await DemoProgress.SimulateAsync(Steps(state, options), _stepDelay, progress, cancellationToken);
        if (!options.MovesHost)
        {
            return;
        }

        IReadOnlyList<VirtualMachine> machines = await new DemoHyperVService(Source).GetVirtualMachinesAsync(cancellationToken);
        VirtualMachine machine = machines.FirstOrDefault(m => m.Id.Equals(vmId, StringComparison.OrdinalIgnoreCase))
            ?? throw new HyperVServiceException("The virtual machine is not on the host. Refresh the list and try again.");
        DemoHyperVService.Relocate(machine, options.DestinationHost!);
    }

    /// <summary>
    /// Gives the sample steps of a migration, as Hyper-V shows them.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The step texts.</returns>
    public static IReadOnlyList<string> Steps(VmState state, VmMigrationOptions options)
    {
        var steps = new List<string> { "Checking the destination" };
        if (options.MovesStorage)
        {
            steps.Add("Copying the virtual hard disks");
        }

        if (options.MovesHost)
        {
            steps.Add(VmMigrationRules.ModeFor(state) switch
            {
                VmMigrationMode.Live => "Copying the memory while the guest runs",
                VmMigrationMode.SavedState => "Copying the saved state",
                _ => "Copying the configuration",
            });
            steps.Add("Registering the virtual machine on the destination host");
        }

        if (options.MovesStorage && !options.KeepSourceFiles)
        {
            steps.Add("Removing the old files");
        }

        return steps;
    }
}
