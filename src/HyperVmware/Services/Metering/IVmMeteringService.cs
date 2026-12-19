using HyperVmware.Metering;

namespace HyperVmware.Services.Metering;

/// <summary>
/// Reads and controls the resource metering of virtual machines (the Hyper-V commands Measure-VM,
/// Enable-VMResourceMetering, Disable-VMResourceMetering and Reset-VMResourceMetering).
/// </summary>
public interface IVmMeteringService
{
    /// <summary>
    /// Reads the metering values of one virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The report. When metering is off, the report has no values.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VmMeteringReport> GetReportAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the metering values of many virtual machines of one host with one set of host queries.
    /// </summary>
    /// <param name="vmIds">The virtual machine GUIDs.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A report for each virtual machine, keyed by GUID in upper case.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyDictionary<string, VmMeteringReport>> GetReportsAsync(IReadOnlyCollection<string> vmIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns resource metering on or off for a virtual machine. When metering goes off, the host discards the values.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="enabled">True to turn metering on.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task SetEnabledAsync(string vmId, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets all the metering values of a virtual machine to zero. Metering stays on.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task ResetAsync(string vmId, CancellationToken cancellationToken = default);
}
