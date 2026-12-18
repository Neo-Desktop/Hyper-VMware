using System.Collections.ObjectModel;

namespace HyperVmware.Displays;

/// <summary>
/// The importance of a console notice. It sets the colors of the notice box and how long the box stays.
/// </summary>
public enum NoticeSeverity
{
    /// <summary>Information, for example "12 characters were not typed". The box closes after a short time.</summary>
    Info,

    /// <summary>A warning, for example "The console uses a basic session". The box stays until the user closes it.</summary>
    Warning,

    /// <summary>An error, for example a disconnect. The box stays until the user closes it or the console connects again.</summary>
    Error,
}

/// <summary>
/// One message in the bottom-right corner of the console, as the information boxes of VMware Workstation.
/// </summary>
/// <param name="Text">The full message text.</param>
/// <param name="Severity">The importance.</param>
/// <param name="ExpiresAt">The time when the box closes by itself, or null when it stays until the user closes it.</param>
public sealed record ConsoleNotice(string Text, NoticeSeverity Severity, DateTime? ExpiresAt)
{
    /// <summary>The icon of the box (Segoe Fluent Icons): information, warning or error.</summary>
    public string Glyph => Severity switch
    {
        NoticeSeverity.Error => "\uE783",
        NoticeSeverity.Warning => "\uE7BA",
        _ => "\uE946",
    };
}

/// <summary>
/// The notices of one console, newest first. The list keeps one box for each text and at most <see cref="MaxCount"/> boxes,
/// so that a repeated error does not fill the console. The view binds to the list and calls <see cref="RemoveExpired"/> with a timer.
/// </summary>
public sealed class ConsoleNoticeList : ObservableCollection<ConsoleNotice>
{
    /// <summary>The most boxes that the list keeps. An older box goes away when a new one comes.</summary>
    public const int MaxCount = 3;

    /// <summary>The time that an information box stays.</summary>
    public static readonly TimeSpan InfoLifetime = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Adds a notice at the start of the list. A notice with the same text moves to the start with the new severity and time.
    /// An empty text adds nothing.
    /// </summary>
    /// <param name="text">The message text.</param>
    /// <param name="severity">The importance.</param>
    /// <param name="now">The current time, in UTC.</param>
    /// <returns>The notice, or null when the text is empty.</returns>
    public ConsoleNotice? Show(string? text, NoticeSeverity severity, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string trimmed = text.Trim();
        for (int i = Count - 1; i >= 0; i--)
        {
            if (string.Equals(this[i].Text, trimmed, StringComparison.Ordinal))
            {
                RemoveAt(i);
            }
        }

        var notice = new ConsoleNotice(trimmed, severity, severity == NoticeSeverity.Info ? now + InfoLifetime : null);
        Insert(0, notice);
        while (Count > MaxCount)
        {
            RemoveAt(Count - 1);
        }

        return notice;
    }

    /// <summary>
    /// Removes the information boxes whose time is over.
    /// </summary>
    /// <param name="now">The current time, in UTC.</param>
    /// <returns>True when the method removed a box.</returns>
    public bool RemoveExpired(DateTime now)
    {
        bool removed = false;
        for (int i = Count - 1; i >= 0; i--)
        {
            if (this[i].ExpiresAt is { } end && end <= now)
            {
                RemoveAt(i);
                removed = true;
            }
        }

        return removed;
    }

    /// <summary>
    /// Removes all boxes of one severity, for example the errors when the console connects again.
    /// </summary>
    /// <param name="severity">The severity to remove.</param>
    public void RemoveAll(NoticeSeverity severity)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            if (this[i].Severity == severity)
            {
                RemoveAt(i);
            }
        }
    }
}
