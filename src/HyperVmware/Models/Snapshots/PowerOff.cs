using System.Globalization;

namespace HyperVmware.Models.Snapshots;

/// <summary>
/// What the application does with the snapshots of a virtual machine after it powers off, as in VMware Workstation.
/// </summary>
public enum PowerOffAction
{
    /// <summary>Nothing. The virtual machine keeps its state.</summary>
    None,

    /// <summary>Go back to the parent snapshot. All the changes after that snapshot are lost.</summary>
    Revert,

    /// <summary>Take a new snapshot of the virtual machine after it is off.</summary>
    TakeSnapshot,

    /// <summary>Ask the user each time.</summary>
    Ask,
}

/// <summary>
/// The "When powering off" setting of one virtual machine. Hyper-V has no such setting, so the application keeps it on this computer.
/// </summary>
public sealed record PowerOffSettings
{
    /// <summary>The setting of a virtual machine that has no saved setting: do nothing.</summary>
    public static PowerOffSettings Default { get; } = new();

    /// <summary>What to do after the virtual machine powers off.</summary>
    public PowerOffAction Action { get; init; }
}

/// <summary>
/// The memory of the power-off monitor for one virtual machine. The monitor uses it to find a power off that occurred while the application was closed.
/// </summary>
public sealed record PowerOffWatch
{
    /// <summary>True when the virtual machine was on when the application last saw it, and its power off is not processed.</summary>
    public bool WasOn { get; init; }
}

/// <summary>
/// The rules for the snapshot actions at power off. The class has no WPF or WMI code, so the unit tests run on each platform.
/// </summary>
public static class PowerOffRules
{
    /// <summary>
    /// Gives the display text of an action, with the words of VMware Workstation.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>The text, for example "Revert to snapshot".</returns>
    public static string TextOf(PowerOffAction action) => action switch
    {
        PowerOffAction.Revert => "Revert to snapshot",
        PowerOffAction.TakeSnapshot => "Take a new snapshot",
        PowerOffAction.Ask => "Ask me",
        _ => "Just power off",
    };

    /// <summary>
    /// Finds the snapshot that a revert at power off goes to: the nearest ancestor of the current state that the user made.
    /// AutoProtect snapshots, automatic checkpoints (Hyper-V makes one at each start) and recovery checkpoints are not used,
    /// because they contain changes that the user expects the revert to remove.
    /// </summary>
    /// <param name="list">The snapshots of the virtual machine.</param>
    /// <returns>The snapshot, or null when there is none.</returns>
    public static VmSnapshot? FindRevertTarget(VmSnapshotList list)
    {
        Dictionary<string, VmSnapshot> byId = list.Snapshots.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        string? id = list.CurrentSnapshotId;

        // Remove each visited snapshot, so that a loop in bad host data ends.
        while (id is not null && byId.Remove(id, out VmSnapshot? snapshot))
        {
            if (snapshot is { Kind: SnapshotKind.Standard, IsAutomatic: false } && !AutoProtectRules.IsAutoProtect(snapshot))
            {
                return snapshot;
            }

            id = snapshot.ParentId;
        }

        return null;
    }

    /// <summary>
    /// Makes the name of a snapshot that is taken at power off.
    /// </summary>
    /// <param name="now">The time, in local time.</param>
    /// <returns>The name, for example "Power off 2026-12-22 14:30".</returns>
    public static string MakeName(DateTime now) =>
        $"Power off {now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
}
