using HyperVmware.Sharing;

namespace HyperVmware.ViewModels;

/// <summary>
/// The dialogs of the sharing commands. View models use this interface, so that they do not use WPF windows directly.
/// </summary>
public interface ISharingDialogs
{
    /// <summary>
    /// Shows the shared folders settings of a virtual machine.
    /// </summary>
    /// <param name="model">The dialog view model. It has the current settings.</param>
    /// <returns>True when the user clicked OK.</returns>
    bool EditSharedFolders(SharedFoldersDialogViewModel model);

    /// <summary>
    /// Asks the user for a host folder.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <returns>The full folder path, or null when the user cancelled.</returns>
    string? PickFolder(string title);

    /// <summary>
    /// Asks the user for one or more host files.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <returns>The full file paths, or null when the user cancelled.</returns>
    IReadOnlyList<string>? PickFiles(string title);

    /// <summary>
    /// Opens a folder in File Explorer. The method makes the folder when necessary.
    /// </summary>
    /// <param name="path">The folder.</param>
    void OpenFolder(string path);
}
