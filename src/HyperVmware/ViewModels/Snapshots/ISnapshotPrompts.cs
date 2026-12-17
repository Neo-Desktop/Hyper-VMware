namespace HyperVmware.ViewModels.Snapshots;

/// <summary>
/// The name and the description of a checkpoint, as the user types them.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Notes">The description. Can be empty.</param>
public sealed record SnapshotDetails(string Name, string Notes);

/// <summary>
/// The questions that the snapshot manager asks the user. The WPF application shows dialogs;
/// the unit tests give fixed answers.
/// </summary>
public interface ISnapshotPrompts
{
    /// <summary>
    /// Asks for the name and the description of a new checkpoint.
    /// </summary>
    /// <param name="title">The dialog title, for example "Take Snapshot".</param>
    /// <param name="message">The text above the fields.</param>
    /// <param name="defaultName">The name to show first.</param>
    /// <returns>The name and the description, or null when the user cancels.</returns>
    SnapshotDetails? AskNewSnapshot(string title, string message, string defaultName);

    /// <summary>
    /// Asks the user to confirm an operation that cannot be undone.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The question.</param>
    /// <returns>True when the user confirms.</returns>
    bool Confirm(string title, string message);
}
