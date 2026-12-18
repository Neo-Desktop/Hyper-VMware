using HyperVmware.Models;

namespace HyperVmware.Services.Migration;

/// <summary>
/// The base class of the migration services. It checks the arguments with <see cref="VmMigrationRules"/>, sends the first and
/// the last progress values and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work in <see cref="CheckCoreAsync"/> and <see cref="MigrateCoreAsync"/>.
/// </summary>
public abstract class VmMigrationServiceBase : HostOperationServiceBase, IVmMigrationService
{
    /// <summary>
    /// Makes the base service.
    /// </summary>
    /// <param name="source">The host that has the virtual machines.</param>
    protected VmMigrationServiceBase(HostConnection source)
    {
        Source = source;
    }

    /// <summary>The host that has the virtual machines.</summary>
    protected HostConnection Source { get; }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> CheckAsync(
        string vmId, VmState state, VmMigrationOptions options, CancellationToken cancellationToken = default)
    {
        string vm = Validate(vmId, state, options);
        return RunAsync(() => CheckCoreAsync(vm, options, cancellationToken), "compatibility check");
    }

    /// <inheritdoc />
    public async Task MigrateAsync(
        string vmId,
        VmState state,
        VmMigrationOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string vm = Validate(vmId, state, options);
        await RunWithProgressAsync(
            async () =>
            {
                await MigrateCoreAsync(vm, state, options, progress, cancellationToken);
                return true;
            },
            "migration",
            progress);
    }

    /// <summary>
    /// Checks the arguments of a migration.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The GUID in upper case.</returns>
    /// <exception cref="HyperVServiceException">An argument is not correct.</exception>
    private string Validate(string vmId, VmState state, VmMigrationOptions options)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine to move");
        ArgumentNullException.ThrowIfNull(options);
        if (VmMigrationRules.Check(state, Source.DisplayName, options) is { } problem)
        {
            throw new HyperVServiceException(problem);
        }

        return vm;
    }

    /// <summary>
    /// Asks the host if the migration is possible. The arguments are correct.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="options">The settings.</param>
    /// <param name="cancellationToken">Token to stop the check.</param>
    /// <returns>The problems. An empty list when the host found no problem.</returns>
    protected abstract Task<IReadOnlyList<string>> CheckCoreAsync(
        string vmId, VmMigrationOptions options, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the virtual machine. The arguments are correct.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the move.</param>
    /// <returns>A task that completes when the move is complete.</returns>
    protected abstract Task MigrateCoreAsync(
        string vmId,
        VmState state,
        VmMigrationOptions options,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken);
}
