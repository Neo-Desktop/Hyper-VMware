using HyperVmware.Performance;

namespace HyperVmware.Services.Performance;

/// <summary>
/// Reads the live performance values and the guest data of a running virtual machine.
/// </summary>
public interface IVmPerformanceService
{
    /// <summary>
    /// Reads one sample: processor load, assigned memory, disk rates and network rates.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The display name of the virtual machine. Old hosts use it to find the network counters.</param>
    /// <param name="includeGuestData">True to also read the guest IP addresses and the guest operating system.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The sample. A value that the host does not give is null.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VmPerformanceSample> GetSampleAsync(string vmId, string vmName, bool includeGuestData, CancellationToken cancellationToken = default);
}
