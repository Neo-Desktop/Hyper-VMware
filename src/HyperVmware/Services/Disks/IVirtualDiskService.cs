using HyperVmware.Models;
using HyperVmware.Models.Disks;

namespace HyperVmware.Services.Disks;

/// <summary>
/// The disk utilities of one host: read the disk data, compact, convert, and mount on the host.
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
