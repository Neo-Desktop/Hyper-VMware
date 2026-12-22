using HyperVmware.Manage;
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
                await RequireNewFileAsync(request.TargetPath, cancellationToken);
                await ConvertCoreAsync(info, request, progress, cancellationToken);
                return await GetInfoCoreAsync(request.TargetPath, cancellationToken);
            },
            "convert the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskUse> GetUseAsync(string path, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(() => GetUseCoreAsync(disk, cancellationToken), "find the virtual machines that use the disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskInfo> CreateAsync(VirtualDiskCreation creation, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(creation);
        VirtualDiskCreation request = creation with
        {
            Path = creation.Path.Trim(),
            ParentPath = creation.Type == VirtualDiskType.Differencing ? creation.ParentPath?.Trim() : null,
        };

        return ServiceGuard.RunAsync(
            async () =>
            {
                Refuse(VirtualDiskRules.CreateProblem(request));
                if (request.ParentPath is { } parent)
                {
                    // Gives a clear error when the parent is not there.
                    await GetInfoCoreAsync(parent, cancellationToken);
                }

                await RequireNewFileAsync(request.Path, cancellationToken);
                await CreateCoreAsync(request, progress, cancellationToken);
                return await GetInfoCoreAsync(request.Path, cancellationToken);
            },
            "make the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskInfo> ResizeAsync(string path, long sizeBytes, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(
            async () =>
            {
                VirtualDiskInfo info = await GetInfoCoreAsync(disk, cancellationToken);
                Refuse(info.ReadProblem ?? VirtualDiskRules.ResizeProblem(info, sizeBytes));
                Refuse(VirtualDiskRules.ParentUseProblem(await GetUseCoreAsync(disk, cancellationToken)));
                await ResizeCoreAsync(info, sizeBytes, progress, cancellationToken);
                return await GetInfoCoreAsync(disk, cancellationToken);
            },
            "change the size of the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskInfo> MergeAsync(string path, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(
            async () =>
            {
                VirtualDiskInfo child = await GetInfoCoreAsync(disk, cancellationToken);
                Refuse(child.ReadProblem ?? VirtualDiskRules.MergeProblem(child));
                VirtualDiskInfo parent = await GetInfoCoreAsync(child.ParentPath!, cancellationToken);
                Refuse(parent.IsMounted ? "Disconnect the parent disk from the host before you merge." : null);
                Refuse(VirtualDiskRules.MergeUseProblem(
                    await GetUseCoreAsync(disk, cancellationToken), await GetUseCoreAsync(parent.Path, cancellationToken)));
                await MergeCoreAsync(child, parent, progress, cancellationToken);
                return await GetInfoCoreAsync(parent.Path, cancellationToken);
            },
            "merge the virtual disk");
    }

    /// <inheritdoc />
    public Task<VirtualDiskInfo> ReconnectAsync(string path, string parentPath, bool ignoreMismatch, CancellationToken cancellationToken = default)
    {
        string disk = RequireDiskPath(path);
        return ServiceGuard.RunAsync(
            async () =>
            {
                Refuse(VirtualDiskRules.ParentPathProblem(disk, parentPath));
                string parent = parentPath.Trim();

                // The disk itself can be impossible to read before the operation, but the new parent must be good.
                VirtualDiskInfo? ancestor = await GetInfoCoreAsync(parent, cancellationToken);
                Refuse(ancestor.ReadProblem);
                var seen = new HashSet<string>(VmDiskCleanupPlan.PathComparer);
                while (ancestor?.ParentPath is { } next && seen.Add(next))
                {
                    Refuse(VmDiskCleanupPlan.PathComparer.Equals(next, disk) ? "The new parent is a child of this disk." : null);
                    ancestor = await GetInfoCoreAsync(next, cancellationToken);
                }

                await ReconnectCoreAsync(disk, parent, ignoreMismatch, cancellationToken);
                return await GetInfoCoreAsync(disk, cancellationToken);
            },
            "connect the parent disk");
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
    /// Throws when a new file would write over a file.
    /// </summary>
    /// <param name="path">The path of the new file.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes after the check.</returns>
    /// <exception cref="HyperVServiceException">The file exists.</exception>
    private async Task RequireNewFileAsync(string path, CancellationToken cancellationToken)
    {
        if (await ExistsCoreAsync(path, cancellationToken))
        {
            throw new HyperVServiceException($"The file {path} exists. Type a different name.");
        }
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

    /// <summary>Finds the virtual machines that use a disk.</summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The virtual machines.</returns>
    protected abstract Task<VirtualDiskUse> GetUseCoreAsync(string path, CancellationToken cancellationToken);

    /// <summary>Makes a new disk. <see cref="VirtualDiskRules.CreateProblem"/> permits the request, and the file does not exist.</summary>
    /// <param name="creation">The request, with trimmed paths.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the file is complete.</returns>
    protected abstract Task CreateCoreAsync(VirtualDiskCreation creation, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Changes the virtual size. <see cref="VirtualDiskRules.ResizeProblem"/> permits the size, and no child disk needs the disk.</summary>
    /// <param name="disk">The disk data.</param>
    /// <param name="sizeBytes">The new virtual size in bytes.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the size is changed.</returns>
    protected abstract Task ResizeCoreAsync(VirtualDiskInfo disk, long sizeBytes, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Merges a disk into its parent. No virtual machine uses the two disks.</summary>
    /// <param name="child">The differencing disk.</param>
    /// <param name="parent">Its parent.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the parent has the data.</returns>
    protected abstract Task MergeCoreAsync(VirtualDiskInfo child, VirtualDiskInfo parent, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Sets the parent of a differencing disk.</summary>
    /// <param name="path">The differencing disk.</param>
    /// <param name="parentPath">The new parent. It is not a child of the disk.</param>
    /// <param name="ignoreMismatch">True to accept a parent with a different identifier.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the parent is set.</returns>
    protected abstract Task ReconnectCoreAsync(string path, string parentPath, bool ignoreMismatch, CancellationToken cancellationToken);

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
