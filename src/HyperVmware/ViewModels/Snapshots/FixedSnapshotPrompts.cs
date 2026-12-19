namespace HyperVmware.ViewModels.Snapshots;

/// <summary>
/// Snapshot questions with answers that the user gave one time for a group of virtual machines,
/// so that a snapshot operation on a multiple selection does not ask again for each virtual machine.
/// </summary>
/// <param name="details">The name and the description of each new checkpoint. Null to cancel each new checkpoint.</param>
public sealed class FixedSnapshotPrompts(SnapshotDetails? details = null) : ISnapshotPrompts
{
    /// <summary>
    /// Gives the name and the description that the user typed one time.
    /// </summary>
    /// <param name="title">Not used.</param>
    /// <param name="message">Not used.</param>
    /// <param name="defaultName">Not used.</param>
    /// <returns>The fixed details, or null.</returns>
    public SnapshotDetails? AskNewSnapshot(string title, string message, string defaultName) => details;

    /// <summary>
    /// Confirms the operation, because the user confirmed it one time for the group.
    /// </summary>
    /// <param name="title">Not used.</param>
    /// <param name="message">Not used.</param>
    /// <returns>Always true.</returns>
    public bool Confirm(string title, string message) => true;
}
