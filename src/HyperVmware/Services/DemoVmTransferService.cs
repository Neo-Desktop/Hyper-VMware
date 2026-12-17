using System.IO;
using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Shows an export or an import with sample progress. It does not change files or virtual machines.
/// The application uses this service with --demo.
/// </summary>
public sealed class DemoVmTransferService : VmTransferServiceBase
{
    private readonly TimeSpan _stepDelay;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="stepDelay">The time of each sample step. Null gives 1.2 seconds. The unit tests use zero.</param>
    public DemoVmTransferService(TimeSpan? stepDelay = null)
    {
        _stepDelay = stepDelay ?? TimeSpan.FromMilliseconds(1200);
    }

    /// <inheritdoc />
    protected override Task ExportCoreAsync(
        string vmId, VmExportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken) =>
        SimulateAsync(new[] { "Exporting the configuration", "Exporting the disks" }, progress, cancellationToken);

    /// <inheritdoc />
    protected override async Task<string> ImportCoreAsync(
        VmImportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        string[] steps = options.CopiesFiles
            ? new[] { "Reading the configuration", "Copying disk 1 of 1", "Checking the virtual machine", "Registering the virtual machine" }
            : new[] { "Reading the configuration", "Checking the virtual machine", "Registering the virtual machine" };
        await SimulateAsync(steps, progress, cancellationToken);

        return string.IsNullOrWhiteSpace(options.NewName)
            ? Path.GetFileName(ImportSourceFolder(options.SourcePath))
            : options.NewName.Trim();
    }

    /// <summary>
    /// Sends sample progress for each step. Each step has ten parts of <see cref="_stepDelay"/> divided by ten.
    /// </summary>
    /// <param name="steps">The step texts.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes after all steps.</returns>
    private async Task SimulateAsync(IReadOnlyList<string> steps, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        const int parts = 10;
        TimeSpan delay = _stepDelay / parts;

        for (int s = 0; s < steps.Count; s++)
        {
            for (int p = 0; p < parts; p++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int percent = ((s * parts) + p) * 99 / (steps.Count * parts);
                progress?.Report(new VmTransferProgress(percent, steps[s]));
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }
    }
}
