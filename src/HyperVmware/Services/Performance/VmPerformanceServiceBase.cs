using HyperVmware.Performance;

namespace HyperVmware.Services.Performance;

/// <summary>
/// The base class of the performance services. It checks the arguments and changes unexpected errors
/// to <see cref="HyperVServiceException"/>. A subclass does only the hypervisor work in <see cref="GetSampleCoreAsync"/>.
/// </summary>
public abstract class VmPerformanceServiceBase : IVmPerformanceService
{
    /// <inheritdoc />
    public Task<VmPerformanceSample> GetSampleAsync(string vmId, string vmName, bool includeGuestData, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        return ServiceGuard.RunAsync(
            () => GetSampleCoreAsync(vm, vmName ?? string.Empty, includeGuestData, cancellationToken),
            "read the performance data");
    }

    /// <summary>Reads one sample. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="vmName">The display name of the virtual machine. Not null.</param>
    /// <param name="includeGuestData">True to also read the guest data.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The sample.</returns>
    protected abstract Task<VmPerformanceSample> GetSampleCoreAsync(string vmId, string vmName, bool includeGuestData, CancellationToken cancellationToken);
}
