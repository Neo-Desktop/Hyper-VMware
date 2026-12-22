using System.IO;
using HyperVmware.Manage;
using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Shows an export or an import with sample progress. It does not change files or virtual machines.
/// The application uses this service with --demo.
/// </summary>
public sealed class DemoVmTransferService : VmTransferServiceBase
{
    /// <summary>The sample switches of the host. The user can select one for a missing switch.</summary>
    private static readonly HostSwitch[] HostSwitches =
    {
        new("c08cb7b8-9b3c-408e-8e30-5e16a3aeb444", "Default Switch"),
        new("5f0b1c52-6f0c-4d0e-9f5d-2f5d6f1b7a10", "External Switch"),
    };

    private readonly TimeSpan _stepDelay;
    private readonly string? _exportSwitch;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="stepDelay">The time of each sample step. Null gives 1.2 seconds. The unit tests use zero.</param>
    /// <param name="exportSwitch">The switch that the sample exports use. Null for a switch that the host has.</param>
    public DemoVmTransferService(TimeSpan? stepDelay = null, string? exportSwitch = null)
    {
        _exportSwitch = exportSwitch;
        _stepDelay = stepDelay ?? TimeSpan.FromMilliseconds(1200);
    }

    /// <inheritdoc />
    protected override Task ExportCoreAsync(
        string vmId, VmExportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        SimulateAsync(
            options.Snapshots == SnapshotExportMode.OneSnapshot
                ? new[] { "Exporting the snapshot configuration", "Exporting the snapshot disks" }
                : new[] { "Exporting the configuration", "Exporting the disks" },
            progress,
            cancellationToken);

    /// <inheritdoc />
    protected override async Task<string> ImportCoreAsync(
        VmImportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        if (_exportSwitch is not null)
        {
            var connection = new AdapterConnection("adapter", $"demo-{_exportSwitch}", _exportSwitch);
            SwitchConnectionPlan plan = SwitchConnectionPlan.Create(new[] { connection }, HostSwitches, options.SwitchSelection);
            if (plan.Missing.Count > 0)
            {
                throw new MissingSwitchException(plan.Missing, HostSwitches.Select(s => s.Name).ToList());
            }
        }

        string[] steps = options.CopiesFiles
            ? new[] { "Reading the configuration", "Copying disk 1 of 1", "Checking the virtual machine", "Registering the virtual machine" }
            : new[] { "Reading the configuration", "Checking the virtual machine", "Registering the virtual machine" };
        await SimulateAsync(steps, progress, cancellationToken);

        return string.IsNullOrWhiteSpace(options.NewName)
            ? Path.GetFileName(ImportSourceFolder(options.SourcePath))
            : options.NewName.Trim();
    }

    /// <summary>
    /// Sends sample progress for each step. See <see cref="DemoProgress.SimulateAsync"/>.
    /// </summary>
    /// <param name="steps">The step texts.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes after all steps.</returns>
    private Task SimulateAsync(IReadOnlyList<string> steps, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        DemoProgress.SimulateAsync(steps, _stepDelay, progress, cancellationToken);
}
