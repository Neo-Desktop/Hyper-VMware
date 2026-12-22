using HyperVmware.Conversion.Export;
using HyperVmware.Conversion.Import;

namespace HyperVmware.Services.OvfExport;

/// <summary>
/// The OVF exporter of demo mode. It checks the target path and shows progress, but it does not read disks or write files.
/// </summary>
public sealed class DemoOvfExporter : OvfExporter
{
    private readonly TimeSpan _stepTime;

    /// <summary>
    /// Makes the demo exporter.
    /// </summary>
    /// <param name="stepTime">The time of each sample progress step. Null gives 60 ms. The unit tests use zero.</param>
    public DemoOvfExporter(TimeSpan? stepTime = null)
        : base(new HostFileMap())
    {
        _stepTime = stepTime ?? TimeSpan.FromMilliseconds(60);
    }

    /// <inheritdoc />
    public override Task<ExportMachine> CheckDisksAsync(ExportMachine machine, CancellationToken cancellationToken = default) => Task.FromResult(machine);

    /// <inheritdoc />
    protected override async Task WritePackageAsync(OvfExportPlan plan, IProgress<ConversionProgress>? progress, CancellationToken cancellationToken)
    {
        const int Steps = 20;
        IReadOnlyList<(int From, int To)> shares = ShareByCapacity(plan.Machine.Disks.Select(d => d.CapacityBytes), 0, 99);
        for (int disk = 0; disk < shares.Count; disk++)
        {
            IProgress<double>? diskProgress = Scale(progress, shares[disk].From, shares[disk].To, DiskStep(plan, disk));
            for (int i = 1; i <= Steps; i++)
            {
                await Task.Delay(_stepTime, cancellationToken);
                diskProgress?.Report((double)i / Steps);
            }
        }
    }
}
