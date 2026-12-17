namespace HyperVmware.ViewModels;

/// <summary>
/// Shows questions and messages to the user. View models use this interface, so that they do not use WPF windows directly.
/// </summary>
public interface IUserPrompt
{
    /// <summary>
    /// Asks the user a yes or no question.
    /// </summary>
    /// <param name="title">The title of the question.</param>
    /// <param name="text">The question.</param>
    /// <returns>True when the user agrees.</returns>
    bool Confirm(string title, string text);

    /// <summary>
    /// Shows information to the user.
    /// </summary>
    /// <param name="title">The title of the message.</param>
    /// <param name="text">The message.</param>
    void Inform(string title, string text);

    /// <summary>
    /// Shows an error to the user.
    /// </summary>
    /// <param name="title">The title of the message.</param>
    /// <param name="text">The error message.</param>
    void ShowError(string title, string text);
}
