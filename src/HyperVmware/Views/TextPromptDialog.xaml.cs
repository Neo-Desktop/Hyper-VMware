using System.Windows;
using HyperVmware.ViewModels.Library;

namespace HyperVmware.Views;

/// <summary>
/// A small dialog that asks for one line of text, for example a folder name or a tag list.
/// </summary>
public partial class TextPromptDialog : Window
{
    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="title">The window title.</param>
    /// <param name="message">The text above the box.</param>
    /// <param name="initialText">The text in the box at the start. All of it is selected.</param>
    public TextPromptDialog(string title, string message, string initialText)
    {
        InitializeComponent();
        Title = title;
        MessageLabel.Text = message;
        InputBox.Text = initialText;
        InputBox.SelectAll();
    }

    /// <summary>The text in the box.</summary>
    public string Text => InputBox.Text;

    /// <summary>
    /// Closes the dialog with the result "OK".
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}

/// <summary>
/// Shows the library dialogs as windows that belong to an owner window.
/// </summary>
public sealed class WindowLibraryDialogs : ILibraryDialogs
{
    private readonly Window _owner;

    /// <summary>
    /// Makes the dialog service.
    /// </summary>
    /// <param name="owner">The owner window of the dialogs.</param>
    public WindowLibraryDialogs(Window owner)
    {
        _owner = owner;
    }

    /// <inheritdoc />
    public string? AskText(string title, string message, string initialText)
    {
        var dialog = new TextPromptDialog(title, message, initialText) { Owner = _owner };
        return dialog.ShowDialog() == true ? dialog.Text : null;
    }

    /// <inheritdoc />
    public bool ShowTeamSettings(TeamSettingsViewModel settings) =>
        new TeamSettingsDialog(settings) { Owner = _owner }.ShowDialog() == true;

    /// <inheritdoc />
    public void ShowError(string title, string message)
    {
        MessageBox.Show(_owner, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
