using HyperVmware.Models;

namespace HyperVmware.ViewModels.Snapshots;

/// <summary>
/// The operations of the snapshot manager that make a new virtual machine from one checkpoint.
/// The WPF application opens the Clone wizard and the Export dialog; the unit tests record the calls.
/// </summary>
public interface ISnapshotTransfers
{
    /// <summary>
    /// Opens the Clone Virtual Machine Wizard with the checkpoint selected as the clone source.
    /// </summary>
    /// <param name="snapshot">The checkpoint. Its <see cref="VmSnapshotInfo.Id"/> is the InstanceID.</param>
    void Clone(VmSnapshotInfo snapshot);

    /// <summary>
    /// Opens the Export dialog to export the checkpoint as a new virtual machine.
    /// </summary>
    /// <param name="snapshot">The checkpoint. Its <see cref="VmSnapshotInfo.Id"/> is the InstanceID.</param>
    void Export(VmSnapshotInfo snapshot);
}
