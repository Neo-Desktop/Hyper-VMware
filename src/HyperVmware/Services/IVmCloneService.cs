using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Makes full clones and linked clones of virtual machines, as the "Clone Virtual Machine Wizard"
/// of VMware Workstation does. All paths are paths on the Hyper-V host.
/// </summary>
public interface IVmCloneService
{
    /// <summary>
    /// Reads the snapshots (checkpoints) of a virtual machine. The clone wizard shows them as clone sources.
    /// </summary>
    /// <param name="vmId">The unique ID (GUID) of the virtual machine.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The snapshots, oldest first.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<VmSnapshotInfo>> GetSnapshotsAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a new virtual machine from the current state or from a snapshot of a virtual machine.
    /// The new virtual machine has a new unique ID and new dynamic MAC addresses.
    /// </summary>
    /// <param name="vmId">The unique ID (GUID) of the source virtual machine.</param>
    /// <param name="isOff">True when the source is off. A full clone of the current state then needs no snapshot.</param>
    /// <param name="options">The clone settings.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result: the name of the new virtual machine and the snapshot that the service made, if any.</returns>
    /// <exception cref="HyperVServiceException">The clone failed.</exception>
    Task<VmCloneResult> CloneAsync(
        string vmId,
        bool isOff,
        VmCloneOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
