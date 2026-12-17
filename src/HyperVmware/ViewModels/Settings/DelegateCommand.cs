using System.Windows.Input;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// An <see cref="ICommand"/> that calls delegates. Unlike RelayCommand, it does not use the WPF
/// command manager, so the settings view models also work without WPF (for example in unit tests).
/// Call <see cref="RaiseCanExecuteChanged"/> when the result of the check can change.
/// </summary>
public sealed class DelegateCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    /// <summary>
    /// Makes a new command.
    /// </summary>
    /// <param name="execute">The action to do when the command runs.</param>
    /// <param name="canExecute">The check that tells if the command can run. Null means always.</param>
    public DelegateCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            _execute(parameter);
        }
    }

    /// <summary>
    /// Tells the bound controls to do the check again.
    /// </summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// One item in a list of choices: a value and the text to show.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="Value">The value.</param>
/// <param name="Text">The text to show.</param>
public sealed record Choice<T>(T Value, string Text)
{
    /// <summary>
    /// Gives the text, so that a control without a template shows it.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => Text;
}

/// <summary>
/// Formats sizes for the settings pages.
/// </summary>
public static class SizeText
{
    /// <summary>
    /// Formats a size in megabytes, for example "512 MB", "4 GB" or "1.5 GB".
    /// </summary>
    /// <param name="megabytes">The size in megabytes.</param>
    /// <returns>The text.</returns>
    public static string FromMegabytes(long megabytes) =>
        megabytes >= 1024
            ? (megabytes % 1024 == 0 ? $"{megabytes / 1024} GB" : $"{megabytes / 1024.0:0.##} GB")
            : $"{megabytes} MB";

    /// <summary>
    /// Formats a size in bytes, for example "127 GB" or "1.5 TB".
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The text.</returns>
    public static string FromBytes(long bytes)
    {
        const double Gb = 1024.0 * 1024 * 1024;
        double gb = bytes / Gb;
        return gb >= 1024 ? $"{gb / 1024:0.##} TB" : $"{gb:0.##} GB";
    }
}
