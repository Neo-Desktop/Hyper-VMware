using HyperVmware.Metering;

namespace HyperVmware.Services.Metering;

/// <summary>
/// The base class of the metering services. It checks the arguments, gives the same error messages for all hosts
/// and changes unexpected errors to <see cref="HyperVServiceException"/>. A subclass does only the hypervisor work
/// in the "Core" methods. <see cref="GetReportAsync"/> uses the batched read, so that there is one read path.
/// </summary>
public abstract class VmMeteringServiceBase : IVmMeteringService
{
    /// <summary>The MetricCollectionEnabled value of ControlMetrics that turns metering on.</summary>
    protected const ushort Enable = 2;

    /// <summary>The MetricCollectionEnabled value of ControlMetrics that turns metering off.</summary>
    protected const ushort Disable = 3;

    /// <summary>The MetricCollectionEnabled value of ControlMetrics that sets the values to zero.</summary>
    protected const ushort Reset = 4;

    /// <inheritdoc />
    public async Task<VmMeteringReport> GetReportAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        IReadOnlyDictionary<string, VmMeteringReport> reports = await GetReportsAsync(new[] { vm }, cancellationToken);
        return reports.TryGetValue(vm, out VmMeteringReport? report) ? report : VmMeteringReport.Disabled(vm);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, VmMeteringReport>> GetReportsAsync(IReadOnlyCollection<string> vmIds, CancellationToken cancellationToken = default)
    {
        string[] ids = vmIds.Select(id => ServiceGuard.RequireGuid(id, "virtual machine")).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<string, VmMeteringReport>>(new Dictionary<string, VmMeteringReport>());
        }

        return ServiceGuard.RunAsync(() => GetReportsCoreAsync(ids, cancellationToken), "read the resource metering values");
    }

    /// <inheritdoc />
    public Task SetEnabledAsync(string vmId, bool enabled, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        return ServiceGuard.RunAsync(
            () => ControlCoreAsync(vm, enabled ? Enable : Disable, cancellationToken),
            enabled ? "turn on resource metering" : "turn off resource metering");
    }

    /// <inheritdoc />
    public Task ResetAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        return ServiceGuard.RunAsync(() => ControlCoreAsync(vm, Reset, cancellationToken), "reset the resource metering values");
    }

    /// <summary>Reads the reports. The arguments are correct.</summary>
    /// <param name="vmIds">The virtual machine GUIDs, in upper case, without duplicates. Not empty.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The reports, keyed by GUID in upper case.</returns>
    protected abstract Task<IReadOnlyDictionary<string, VmMeteringReport>> GetReportsCoreAsync(string[] vmIds, CancellationToken cancellationToken);

    /// <summary>Turns metering on or off, or resets it. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="operation">The MetricCollectionEnabled value: <see cref="Enable"/>, <see cref="Disable"/> or <see cref="Reset"/>.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    protected abstract Task ControlCoreAsync(string vmId, ushort operation, CancellationToken cancellationToken);
}
