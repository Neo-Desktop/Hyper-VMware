using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Models.Disks;

namespace HyperVmware.Services.Disks;

/// <summary>
/// The disk utilities of one host: read the disk data, create, resize, merge, compact, convert, and mount on the host.
/// All paths are paths on the host.
/// </summary>
public interface IVirtualDiskService
{
    /// <summary>
    /// Reads the format, type, sizes and mount state of a disk file.
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The disk data.</returns>
    /// <exception cref="HyperVServiceException">The read failed, for example because the file does not exist.</exception>
    Task<VirtualDiskInfo> GetInfoAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the disk file smaller: the host gives the unused blocks back to the host storage.
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The disk data after the operation.</returns>
    /// <exception cref="HyperVServiceException">The disk cannot be compacted, or the operation failed.</exception>
    Task<VirtualDiskInfo> CompactAsync(string path, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies a disk to a new file with a different format or type. The source file does not change.
    /// The data of all the parents of a differencing disk goes into the new file.
    /// </summary>
    /// <param name="conversion">The source, the new file and its format and type.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The data of the new disk.</returns>
    /// <exception cref="HyperVServiceException">The request is not permitted, or the operation failed.</exception>
    Task<VirtualDiskInfo> ConvertAsync(VirtualDiskConversion conversion, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the virtual machines that use a disk directly, or as a parent of a snapshot or a linked clone.
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The virtual machines.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VirtualDiskUse> GetUseAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a new disk file. No virtual machine uses it.
    /// </summary>
    /// <param name="creation">The path, the type, and the size or the parent.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The data of the new disk.</returns>
    /// <exception cref="HyperVServiceException">The request is not permitted, or the operation failed.</exception>
    Task<VirtualDiskInfo> CreateAsync(VirtualDiskCreation creation, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the virtual size of a disk. The partitions in the disk do not change.
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="sizeBytes">The new virtual size in bytes.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The disk data after the operation.</returns>
    /// <exception cref="HyperVServiceException">The size is not permitted, a child disk needs the disk, or the operation failed.</exception>
    Task<VirtualDiskInfo> ResizeAsync(string path, long sizeBytes, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the changes of a differencing disk into its parent. After this, the child file is not a valid disk.
    /// The method cannot find the child disks of the parent that no virtual machine uses. They are damaged.
    /// </summary>
    /// <param name="path">The path of the differencing disk.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The data of the parent after the operation.</returns>
    /// <exception cref="HyperVServiceException">A virtual machine uses one of the disks, or the operation failed.</exception>
    Task<VirtualDiskInfo> MergeAsync(string path, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Connects a differencing disk to its parent at a new path, for example after a move of the parent.
    /// </summary>
    /// <param name="path">The path of the differencing disk.</param>
    /// <param name="parentPath">The path of the parent.</param>
    /// <param name="ignoreMismatch">
    /// True to accept a parent with a different identifier. The disk data is damaged when the content of the parent is different.
    /// </param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The disk data after the operation.</returns>
    /// <exception cref="HyperVServiceException">The parent is not correct, or the operation failed.</exception>
    Task<VirtualDiskInfo> ReconnectAsync(string path, string parentPath, bool ignoreMismatch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Mounts a disk on the host and gives its volumes drive letters (VMware: Map Virtual Disk).
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="readOnly">True to prevent changes to the disk.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The mount data.</returns>
    /// <exception cref="HyperVServiceException">The disk cannot be mounted.</exception>
    Task<VirtualDiskMount> MountAsync(string path, bool readOnly, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a mounted disk from the host (VMware: Disconnect Virtual Disk).
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the disk is removed.</returns>
    /// <exception cref="HyperVServiceException">The disk is not mounted, or the operation failed.</exception>
    Task UnmountAsync(string path, CancellationToken cancellationToken = default);
}
