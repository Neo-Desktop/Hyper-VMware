namespace HyperVmware.ViewModels.Library;

/// <summary>
/// The dialogs that the library operations show. The view gives the implementation, so that the view model does not use windows.
/// </summary>
public interface ILibraryDialogs
{
    /// <summary>
    /// Asks the user to type a line of text.
    /// </summary>
    /// <param name="title">The window title.</param>
    /// <param name="message">The text above the box.</param>
    /// <param name="initialText">The text in the box at the start. All of it is selected.</param>
    /// <returns>The text, or null when the user cancels.</returns>
    string? AskText(string title, string message, string initialText);

    /// <summary>
    /// Shows an error to the user.
    /// </summary>
    /// <param name="title">The window title.</param>
    /// <param name="message">The error text.</param>
    void ShowError(string title, string message);

    /// <summary>
    /// Shows the Team Settings dialog of a folder. The default implementation shows no dialog.
    /// </summary>
    /// <param name="settings">The view model of the dialog.</param>
    /// <returns>True when the user pushes OK, false when the user cancels.</returns>
    bool ShowTeamSettings(TeamSettingsViewModel settings) => false;
}
