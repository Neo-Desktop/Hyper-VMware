namespace HyperVmware.Models;

/// <summary>
/// Tells how a clone gets its virtual hard disks. The names are the same as the names in VMware Workstation.
/// </summary>
public enum VmCloneType
{
    /// <summary>
    /// Make a differencing disk for each disk of the source. The parent of each differencing disk is
    /// the disk of a snapshot of the source. The clone is fast and small, but it needs the source and its snapshot.
    /// </summary>
    Linked,

    /// <summary>Copy each disk to a new single disk. The clone does not need the source.</summary>
    Full,
}

/// <summary>
/// One snapshot (checkpoint) of a virtual machine.
/// </summary>
/// <param name="Id">The InstanceID of the snapshot settings, for example "Microsoft:&lt;snapshot GUID&gt;".</param>
/// <param name="Name">The display name of the snapshot.</param>
/// <param name="Created">The time when the snapshot was made, in local time.</param>
/// <param name="ParentId">The <see cref="Id"/> of the parent snapshot, or null for the first snapshot in a tree.</param>
public sealed record VmSnapshotInfo(string Id, string Name, DateTime Created, string? ParentId);

/// <summary>
/// The settings of one clone.
/// </summary>
/// <param name="Name">The display name of the new virtual machine.</param>
/// <param name="DestinationFolder">
/// The folder on the host for the new virtual machine. It gets the configuration and the subfolder "Virtual Hard Disks".
/// </param>
/// <param name="Type">A linked clone or a full clone.</param>
/// <param name="SnapshotId">
/// The <see cref="VmSnapshotInfo.Id"/> of the snapshot to clone. Null clones the current state.
/// </param>
public sealed record VmCloneOptions(
    string Name,
    string DestinationFolder,
    VmCloneType Type = VmCloneType.Full,
    string? SnapshotId = null)
{
    /// <summary>True when the clone uses the current state of the source, not an existing snapshot.</summary>
    public bool FromCurrentState => SnapshotId is null;
}

/// <summary>
/// Tells how the clone service gets a stable source for the disks.
/// </summary>
public enum CloneSourcePlan
{
    /// <summary>Use the current disks of the virtual machine. Only for a full clone of a virtual machine that is off.</summary>
    CurrentDisks,

    /// <summary>Use the existing snapshot that the user selected.</summary>
    ExistingSnapshot,

    /// <summary>Make a new snapshot and keep it. A linked clone needs the snapshot for all its life.</summary>
    NewSnapshotKept,

    /// <summary>Make a temporary snapshot, copy its disks, then remove it. For a full clone of a virtual machine that is not off.</summary>
    TemporarySnapshot,
}

/// <summary>
/// The result of a clone.
/// </summary>
/// <param name="Name">The display name of the new virtual machine.</param>
/// <param name="SnapshotName">The name of the snapshot that the service made for a linked clone, or null when it made none.</param>
/// <param name="Warning">A problem that did not stop the clone, for example a temporary snapshot that stays. Null when there is none.</param>
public sealed record VmCloneResult(string Name, string? SnapshotName, string? Warning = null);
