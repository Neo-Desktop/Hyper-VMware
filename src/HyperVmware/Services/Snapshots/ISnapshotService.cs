using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Reads and changes the checkpoints (VMware: snapshots) of virtual machines.
/// </summary>
public interface ISnapshotService
{
    /// <summary>
    /// Reads all the checkpoints of a virtual machine and the checkpoint that its current state comes from.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The checkpoints.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VmSnapshotList> GetSnapshotsAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a checkpoint of the current state. The new checkpoint becomes the parent of the current state.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="name">The name of the checkpoint.</param>
    /// <param name="notes">The description of the checkpoint. Can be empty.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The GUID of the new checkpoint.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task<string> TakeAsync(string vmId, string name, string notes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Goes to a checkpoint (VMware: Revert or Go To). The current state is lost.
    /// When the virtual machine is on, the service turns it off first.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task ApplyAsync(string vmId, string snapshotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Goes to a checkpoint only when the virtual machine is off. The current state is lost.
    /// Unlike <see cref="ApplyAsync"/>, this method never turns off a virtual machine.
    /// The automatic revert at power off uses it, so that a virtual machine that started again keeps its state.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine is not off, or the operation failed.</exception>
    Task ApplyWhenOffAsync(string vmId, string snapshotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Goes to a checkpoint and makes a new checkpoint there. The new checkpoint starts a new branch of the tree.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The GUID of the checkpoint where the branch starts.</param>
    /// <param name="name">The name of the new checkpoint.</param>
    /// <param name="notes">The description of the new checkpoint. Can be empty.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The GUID of the new checkpoint.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task<string> BranchAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a checkpoint. Without <paramref name="includeChildren"/>, the host merges the checkpoint into
    /// its children and the children stay. With it, the host also deletes all the checkpoints below it.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="includeChildren">True to also delete the checkpoints below this checkpoint.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task DeleteAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the name and the description of a checkpoint.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="name">The new name.</param>
    /// <param name="notes">The new description. Can be empty.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task UpdateAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a picture of the desktop that a checkpoint keeps.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The picture, or null when the checkpoint has no picture (for example, the virtual machine was off).</returns>
    Task<VmThumbnail?> GetThumbnailAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken = default);
}
