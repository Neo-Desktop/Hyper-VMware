using HyperVmware.Models;

namespace HyperVmware.Services.Migration;

/// <summary>
/// Moves virtual machines: to a different host (live migration when the virtual machine runs), to a different
/// folder on the same host (storage migration), or both. The service works on the host that has the virtual machine now.
/// </summary>
public interface IVmMigrationService
{
    /// <summary>
    /// Asks the host if the migration is possible, without a change. The answer has the problems that stop the migration,
    /// for example a destination host that does not accept migrations or a processor that is not compatible.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <param name="cancellationToken">Token to stop the check.</param>
    /// <returns>The problems. An empty list when the host found no problem.</returns>
    /// <exception cref="HyperVServiceException">The settings are not correct, or the host cannot do the check.</exception>
    Task<IReadOnlyList<string>> CheckAsync(
        string vmId, VmState state, VmMigrationOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the virtual machine and waits until the move is complete.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the move. Hyper-V then keeps the virtual machine on the source.</param>
    /// <returns>A task that completes when the virtual machine is in its new location.</returns>
    /// <exception cref="HyperVServiceException">The move failed.</exception>
    Task MigrateAsync(
        string vmId,
        VmState state,
        VmMigrationOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
