using HyperVmware.Models;
using HyperVmware.Models.Disks;

namespace HyperVmware.Services.Disks;

/// <summary>
/// The base class of the disk services. It checks the paths, applies <see cref="VirtualDiskRules"/> before each change,
/// gives the same error texts for all hosts and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the host work in the "Core" methods.
/// </summary>
public abstract class VirtualDiskServiceBase : IVirtualDiskService
{
    /// <inheritdoc />
    public Task<VirtualDiskInfo> GetInfoAsync(string path, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(() => GetInfoCoreAsync(disk, cancellationToken), "read the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskInfo> CompactAsync(string path, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(
            async () =>
            {
                VirtualDiskInfo info = await GetInfoCoreAsync(disk, cancellationToken);
                Refuse(VirtualDiskRules.CompactProblem(info));
                await CompactCoreAsync(info, progress, cancellationToken);
                return await GetInfoCoreAsync(disk, cancellationToken);
            },
            "compact the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskInfo> ConvertAsync(VirtualDiskConversion conversion, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conversion);
        VirtualDiskConversion request = conversion with
        {
            SourcePath = RequireDiskPath(conversion.SourcePath),
            TargetPath = conversion.TargetPath?.Trim() ?? string.Empty,
        };

        return ServiceGuard.RunAsync(
            async () =>
            {
                VirtualDiskInfo info = await GetInfoCoreAsync(request.SourcePath, cancellationToken);
                Refuse(VirtualDiskRules.ConvertProblem(info, request));
                if (await ExistsCoreAsync(request.TargetPath, cancellationToken))
                {
                    throw new HyperVServiceException($"The file {request.TargetPath} exists. Type a different name.");
                }

                await ConvertCoreAsync(info, request, progress, cancellationToken);
                return await GetInfoCoreAsync(request.TargetPath, cancellationToken);
            },
            "convert the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskMount> MountAsync(string path, bool readOnly, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(
            async () =>
            {
                VirtualDiskInfo info = await GetInfoCoreAsync(disk, cancellationToken);
                Refuse(VirtualDiskRules.MountProblem(info));
                return await MountCoreAsync(disk, readOnly, cancellationToken);
            },
            "mount the virtual disk");
    }

    /// <inheritdoc />
    public Task UnmountAsync(string path, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(() => UnmountCoreAsync(disk, cancellationToken), "disconnect the virtual disk");
    }

    /// <summary>
    /// Checks that a path is a virtual hard disk file and removes the spaces at the two ends.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The trimmed path.</returns>
    /// <exception cref="HyperVServiceException">The path is empty or is not a VHD, VHDX or VHD Set file.</exception>
    protected static string RequireDiskPath(string? path)
    {
        string trimmed = path?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new HyperVServiceException("Select a virtual disk.");
        }

        if (VirtualDiskRules.FormatOf(trimmed) == VirtualDiskFormat.Unknown)
        {
            throw new HyperVServiceException($"{trimmed} is not a virtual hard disk file (.vhd, .vhdx, .avhd, .avhdx or .vhds).");
        }

        return trimmed;
    }

    /// <summary>
    /// Throws when a rule gave a problem text.
    /// </summary>
    /// <param name="problem">The problem text, or null.</param>
    /// <exception cref="HyperVServiceException">The problem text is not null.</exception>
    private static void Refuse(string? problem)
    {
        if (problem is not null)
        {
            throw new HyperVServiceException(problem);
        }
    }

    /// <summary>Reads the disk data. The path is a disk path.</summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The disk data.</returns>
    protected abstract Task<VirtualDiskInfo> GetInfoCoreAsync(string path, CancellationToken cancellationToken);

    /// <summary>Tells if a file exists on the host.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>True when the file exists.</returns>
    protected abstract Task<bool> ExistsCoreAsync(string path, CancellationToken cancellationToken);

    /// <summary>Compacts the disk. <see cref="VirtualDiskRules.CompactProblem"/> permits the operation.</summary>
    /// <param name="disk">The disk data.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the disk is compact.</returns>
    protected abstract Task CompactCoreAsync(VirtualDiskInfo disk, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Makes the converted file. <see cref="VirtualDiskRules.ConvertProblem"/> permits the request, and the target does not exist.</summary>
    /// <param name="disk">The source disk data.</param>
    /// <param name="conversion">The request, with trimmed paths.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the new file is complete.</returns>
    protected abstract Task ConvertCoreAsync(VirtualDiskInfo disk, VirtualDiskConversion conversion, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Mounts the disk on the host. <see cref="VirtualDiskRules.MountProblem"/> permits the operation.</summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="readOnly">True to prevent changes.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The mount data.</returns>
    protected abstract Task<VirtualDiskMount> MountCoreAsync(string path, bool readOnly, CancellationToken cancellationToken);

    /// <summary>Removes the mounted disk from the host.</summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the disk is removed.</returns>
    protected abstract Task UnmountCoreAsync(string path, CancellationToken cancellationToken);
}
