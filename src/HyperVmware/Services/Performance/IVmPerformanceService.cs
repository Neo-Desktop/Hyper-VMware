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

    /// <summary>
    /// Reads the processor load and the assigned memory of many virtual machines of one host with one request.
    /// The Home tab uses it for the graphs of its list. The samples have no disk, network or guest data.
    /// </summary>
    /// <param name="vmIds">The virtual machine GUIDs.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The samples, keyed by GUID in upper case. A virtual machine that the host does not give is not in the result.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyDictionary<string, VmPerformanceSample>> GetOverviewSamplesAsync(IReadOnlyCollection<string> vmIds, CancellationToken cancellationToken = default);
}
