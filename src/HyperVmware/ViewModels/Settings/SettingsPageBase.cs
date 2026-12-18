using System.Runtime.CompilerServices;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The base class of all the pages of the settings dialogs: the "Virtual Machine Settings" dialog and the "Hyper-V Settings" dialog.
/// A page shows one item of a settings list. It has a title, an icon and a summary, and it validates its values after each change.
/// </summary>
public abstract class SettingsPageBase : ObservableObject
{
    private string? _error;

    /// <summary>The text in the Device, Item or Setting column, for example "Memory".</summary>
    public abstract string Title { get; }

    /// <summary>The Segoe icon glyph of the page.</summary>
    public abstract string Glyph { get; }

    /// <summary>The text in the Summary column, for example "4 GB".</summary>
    public abstract string Summary { get; }

    /// <summary>True when the page is read-only. Pages override this value.</summary>
    public virtual bool IsLocked => false;

    /// <summary>True when the user can change the page.</summary>
    public bool IsEditable => !IsLocked;

    /// <summary>The validation error of the page. Null when all the values are correct.</summary>
    public string? Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True when <see cref="Error"/> has a value.</summary>
    public bool HasError => _error is not null;

    /// <summary>
    /// Validates the values again and sends change events for <see cref="Title"/> and <see cref="Summary"/>.
    /// </summary>
    public void Refresh()
    {
        Error = Validate();
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>
    /// Checks the values of the page.
    /// </summary>
    /// <returns>The first error, or null when all the values are correct.</returns>
    protected virtual string? Validate() => null;

    /// <summary>
    /// Sets a field of the page. When the value changes, the page validates again and updates its summary.
    /// </summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="field">The field to set.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The property name. The compiler supplies it.</param>
    /// <returns>True when the value changed.</returns>
    protected bool Edit<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(ref field, value, propertyName))
        {
            return false;
        }

        Refresh();
        return true;
    }

    /// <summary>
    /// Gives a message when a number is out of its range.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="min">The minimum.</param>
    /// <param name="max">The maximum.</param>
    /// <param name="name">The name of the value, for the message.</param>
    /// <returns>The message, or null when the number is in the range.</returns>
    protected static string? Range(double value, double min, double max, string name) =>
        value < min || value > max ? $"{name} must be from {min:0.##} to {max:0.##}." : null;

    /// <summary>
    /// Validates pages and gives their errors, each with the title of its page.
    /// </summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The errors. Empty when all the values are correct.</returns>
    public static IReadOnlyList<string> ValidateAll(IEnumerable<SettingsPageBase> pages)
    {
        var errors = new List<string>();
        foreach (SettingsPageBase page in pages)
        {
            page.Refresh();
            if (page.Error is { } error)
            {
                errors.Add($"{page.Title}: {error}");
            }
        }

        return errors;
    }
}
