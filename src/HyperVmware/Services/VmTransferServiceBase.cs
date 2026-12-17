using System.IO;
using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// The base class of the transfer services. It checks the settings, sends the first and the last
/// progress values and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work in <see cref="ExportCoreAsync"/> and <see cref="ImportCoreAsync"/>.
/// </summary>
public abstract class VmTransferServiceBase : IVmTransferService
{
    /// <inheritdoc />
    public async Task ExportAsync(
        string vmId,
        VmExportOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateExport(vmId, options);
        progress?.Report(new VmTransferProgress(0, "Starting the export"));
        await RunAsync(async () => { await ExportCoreAsync(vmId, options, progress, cancellationToken); return vmId; }, "export");
        progress?.Report(new VmTransferProgress(100, "Export complete"));
    }

    /// <inheritdoc />
    public async Task<string> ImportAsync(
        VmImportOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateImport(options);
        progress?.Report(new VmTransferProgress(0, "Starting the import"));
        string name = await RunAsync(() => ImportCoreAsync(options, progress, cancellationToken), "import");
        progress?.Report(new VmTransferProgress(100, "Import complete"));
        return name;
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
    /// Removes the trailing path separators. A drive root (for example "D:\") keeps its separator.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The path without trailing separators.</returns>
    public static string TrimSeparators(string path)
    {
        string trimmed = path.Trim().TrimEnd('\\', '/');
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }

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

    /// <summary>
    /// Runs an operation. Keeps <see cref="HyperVServiceException"/> and <see cref="OperationCanceledException"/>,
    /// and changes all other errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <param name="operation">The operation to run.</param>
    /// <param name="verb">The name of the operation for the message, for example "export".</param>
    /// <returns>The result of the operation.</returns>
    private static async Task<string> RunAsync(Func<Task<string>> operation, string verb)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex) when (ex is not HyperVServiceException and not OperationCanceledException)
        {
            throw new HyperVServiceException($"The {verb} failed: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Makes sure that a value is a full path, for example "D:\Exports".
    /// A path on the host must be full, because the host has a different current folder.
    /// </summary>
    /// <param name="path">The path to check.</param>
    /// <param name="what">The name of the field for the message.</param>
    /// <exception cref="HyperVServiceException">The path is empty or not full.</exception>
    private static void RequireRootedPath(string? path, string what)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new HyperVServiceException($"Type the {what}.");
        }

        string p = path.Trim();
        bool driveRooted = p.Length >= 3 && char.IsAsciiLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/');
        bool uncRooted = p.StartsWith(@"\\", StringComparison.Ordinal) && p.Length > 2;
        if (!driveRooted && !uncRooted)
        {
            throw new HyperVServiceException($"The {what} must be a full path on the host, for example D:\\Hyper-V\\Exports.");
        }
    }

    /// <summary>
    /// Gives true when <paramref name="candidate"/> is the same folder as <paramref name="folder"/> or a folder in it.
    /// The compare ignores case, because Windows paths ignore case.
    /// </summary>
    /// <param name="candidate">The folder to test.</param>
    /// <param name="folder">The parent folder.</param>
    /// <returns>True when the candidate is the folder or inside it.</returns>
    private static bool IsSameOrInside(string candidate, string folder)
    {
        string a = TrimSeparators(candidate).Replace('/', '\\');
        string b = TrimSeparators(folder).Replace('/', '\\');
        return a.Equals(b, StringComparison.OrdinalIgnoreCase)
            || a.StartsWith(b.EndsWith('\\') ? b : b + "\\", StringComparison.OrdinalIgnoreCase);
    }
}
