using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// Shows questions and messages in WPF message boxes that belong to a window.
/// </summary>
public sealed class MessageBoxPrompt : IUserPrompt
{
    private readonly Func<Window?> _owner;

    /// <summary>
    /// Makes a prompt.
    /// </summary>
    /// <param name="owner">Gives the window that owns the message boxes.</param>
    public MessageBoxPrompt(Func<Window?> owner)
    {
        _owner = owner;
    }

    /// <inheritdoc />
    public bool Confirm(string title, string text) =>
        Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    /// <inheritdoc />
    public void Inform(string title, string text) =>
        Show(text, title, MessageBoxButton.OK, MessageBoxImage.Information);

    /// <inheritdoc />
    public void ShowError(string title, string text) =>
        Show(text, title, MessageBoxButton.OK, MessageBoxImage.Error);

    /// <summary>
    /// Shows a message box. The box has an owner when the owner window is available.
    /// </summary>
    /// <param name="text">The message.</param>
    /// <param name="title">The title.</param>
    /// <param name="buttons">The buttons.</param>
    /// <param name="image">The icon.</param>
    /// <returns>The button that the user clicked.</returns>
    private MessageBoxResult Show(string text, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        Window? owner = _owner();
        return owner is null
            ? MessageBox.Show(text, title, buttons, image)
            : MessageBox.Show(owner, text, title, buttons, image);
    }
}
