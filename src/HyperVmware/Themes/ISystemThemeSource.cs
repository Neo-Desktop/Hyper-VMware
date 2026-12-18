namespace HyperVmware.Themes;

/// <summary>
/// Tells the theme that the operating system uses for applications, and tells when it changes.
/// </summary>
public interface ISystemThemeSource
{
    /// <summary>The theme that the operating system uses now.</summary>
    AppTheme Current { get; }

    /// <summary>
    /// Occurs when <see cref="Current"/> changes. The event can occur on a thread that is not the UI thread.
    /// </summary>
    event EventHandler? Changed;
}
