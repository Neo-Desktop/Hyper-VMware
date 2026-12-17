using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Exports virtual machines to a folder and imports virtual machines from a folder.
/// All paths are paths on the Hyper-V host, not on the computer that runs the UI.
/// </summary>
public interface IVmTransferService
{
    /// <summary>
    /// Exports one virtual machine. The export has the configuration, the disks and, as an option, the snapshots.
    /// </summary>
    /// <param name="vmId">The unique ID (GUID) of the virtual machine.</param>
    /// <param name="options">The export settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the export is done.</returns>
    /// <exception cref="HyperVServiceException">The export failed.</exception>
    Task ExportAsync(
        string vmId,
        VmExportOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports one virtual machine from an export.
    /// </summary>
    /// <param name="options">The import settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The display name of the imported virtual machine.</returns>
    /// <exception cref="HyperVServiceException">The import failed.</exception>
    Task<string> ImportAsync(
        VmImportOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
