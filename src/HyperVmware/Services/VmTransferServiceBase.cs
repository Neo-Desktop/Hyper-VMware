using System.IO;
using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// The base class of the transfer services. It checks the settings. <see cref="HostOperationServiceBase"/>
/// sends the first and the last progress values and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work in <see cref="ExportCoreAsync"/> and <see cref="ImportCoreAsync"/>.
/// </summary>
public abstract class VmTransferServiceBase : HostOperationServiceBase, IVmTransferService
{
    /// <inheritdoc />
    public async Task ExportAsync(
        string vmId,
        VmExportOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateExport(vmId, options);
        await RunWithProgressAsync(async () => { await ExportCoreAsync(vmId, options, progress, cancellationToken); return vmId; }, "export", progress);
    }

    /// <inheritdoc />
    public async Task<string> ImportAsync(
        VmImportOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateImport(options);
        return await RunWithProgressAsync(() => ImportCoreAsync(options, progress, cancellationToken), "import", progress);
    }

    /// <summary>
    /// Checks the export settings. Gives an error with a clear message when a value is not correct.
    /// </summary>
    /// <param name="vmId">The unique ID of the virtual machine.</param>
    /// <param name="options">The export settings.</param>
    /// <exception cref="HyperVServiceException">A value is not correct.</exception>
    public static void ValidateExport(string vmId, VmExportOptions options)
    {
        if (!Guid.TryParse(vmId, out _))
        {
            throw new HyperVServiceException("Select a virtual machine to export.");
        }

        RequireRootedPath(options.DestinationFolder, "export folder");

        bool oneSnapshot = options.Snapshots == SnapshotExportMode.OneSnapshot;
        if (oneSnapshot && string.IsNullOrWhiteSpace(options.SnapshotId))
        {
            throw new HyperVServiceException("Select a snapshot to export.");
        }

        if (!oneSnapshot && options.SnapshotId is not null)
        {
            throw new HyperVServiceException("A snapshot can be given only for the export of one snapshot.");
        }
    }

    /// <summary>
    /// Checks the import settings. Gives an error with a clear message when a value is not correct.
    /// </summary>
    /// <param name="options">The import settings.</param>
    /// <exception cref="HyperVServiceException">A value is not correct.</exception>
    public static void ValidateImport(VmImportOptions options)
    {
        RequireRootedPath(options.SourcePath, "import source");

        if (!options.CopiesFiles)
        {
            return;
        }

        RequireRootedPath(options.DestinationFolder, "destination folder");

        if (IsSameOrInside(options.DestinationFolder!, ImportSourceFolder(options.SourcePath)))
        {
            throw new HyperVServiceException("The destination folder must not be the import source folder.");
        }
    }

    /// <summary>
    /// Gets the export folder from an import source. The source can be the export folder,
    /// its "Virtual Machines" folder or a configuration file in that folder.
    /// </summary>
    /// <param name="sourcePath">The import source path.</param>
    /// <returns>The export folder, without a trailing separator.</returns>
    public static string ImportSourceFolder(string sourcePath)
    {
        string path = TrimSeparators(sourcePath);
        if (HasConfigurationExtension(path))
        {
            path = TrimSeparators(Path.GetDirectoryName(path) ?? path);
        }

        return Path.GetFileName(path).Equals("Virtual Machines", StringComparison.OrdinalIgnoreCase)
            ? TrimSeparators(Path.GetDirectoryName(path) ?? path)
            : path;
    }

    /// <summary>
    /// Gives true when a path names a Hyper-V configuration file (.vmcx, or .xml for older hosts).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a configuration file.</returns>
    public static bool HasConfigurationExtension(string path) =>
        path.EndsWith(".vmcx", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Exports one virtual machine. The settings are correct when this method is called.
    /// </summary>
    /// <param name="vmId">The unique ID of the virtual machine.</param>
    /// <param name="options">The export settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the export is done.</returns>
    protected abstract Task ExportCoreAsync(
        string vmId, VmExportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Imports one virtual machine. The settings are correct when this method is called.
    /// </summary>
    /// <param name="options">The import settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The display name of the imported virtual machine.</returns>
    protected abstract Task<string> ImportCoreAsync(
        VmImportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);
}
