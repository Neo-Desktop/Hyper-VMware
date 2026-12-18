using HyperVmware.Models;

namespace HyperVmware.Services.Power;

/// <summary>
/// Changes the power state of virtual machines: power on, shut down, suspend, pause, power off and reset.
/// </summary>
public interface IVmPowerService
{
    /// <summary>
    /// Does a power operation and waits until the host accepts it.
    /// A shut down only asks the guest to stop: the guest can need more time to turn off.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="action">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host accepted the operation.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task ChangeStateAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken = default);
}
