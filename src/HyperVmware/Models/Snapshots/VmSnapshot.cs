namespace HyperVmware.Models.Snapshots;

/// <summary>
/// The type of a Hyper-V checkpoint.
/// </summary>
public enum SnapshotKind
{
    /// <summary>A checkpoint that a user or a program made. The tree shows it.</summary>
    Standard,

    /// <summary>
    /// A recovery checkpoint that backup software makes. The tree does not show it.
    /// Its children move up to the nearest shown ancestor.
    /// </summary>
    Recovery,
}

/// <summary>
/// One checkpoint (VMware: snapshot) of a virtual machine, as the host gives it.
/// </summary>
/// <param name="Id">The checkpoint GUID.</param>
/// <param name="ParentId">The GUID of the parent checkpoint. Null for a checkpoint at the base of the tree.</param>
/// <param name="Name">The display name.</param>
/// <param name="Notes">The description text.</param>
/// <param name="Created">The time when the checkpoint was made, in local time.</param>
/// <param name="Kind">The type of the checkpoint.</param>
/// <param name="IsAutomatic">True for an automatic checkpoint: Hyper-V makes one each time the virtual machine starts, when that setting is on.</param>
public sealed record VmSnapshot(
    string Id,
    string? ParentId,
    string Name,
    string Notes,
    DateTime Created,
    SnapshotKind Kind = SnapshotKind.Standard,
    bool IsAutomatic = false);

/// <summary>
/// All the checkpoints of one virtual machine and the position of its current state.
/// </summary>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="Snapshots">The checkpoints, in no specific order.</param>
/// <param name="CurrentSnapshotId">
/// The checkpoint that the current state comes from (VMware: the parent of "You Are Here").
/// Null when the current state is not based on a checkpoint.
/// </param>
public sealed record VmSnapshotList(string VmId, IReadOnlyList<VmSnapshot> Snapshots, string? CurrentSnapshotId);
