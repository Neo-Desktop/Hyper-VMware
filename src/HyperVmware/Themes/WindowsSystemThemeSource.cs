using Microsoft.Win32;

namespace HyperVmware.Themes;

/// <summary>
/// Reads the application theme of Windows ("Choose your default app mode" in the Windows settings) and follows its changes.
/// </summary>
/// <remarks>
/// Windows keeps the setting in the DWORD value <c>AppsUseLightTheme</c> of the key
/// <c>HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize</c>: 0 is dark, 1 is light.
/// When the setting changes, Windows sends WM_SETTINGCHANGE with "ImmersiveColorSet".
/// <see cref="SystemEvents.UserPreferenceChanged"/> gives this message with the category <see cref="UserPreferenceCategory.General"/>.
/// The class reads the value again only for that category, and raises <see cref="Changed"/> only when the theme is different.
/// </remarks>
public sealed class WindowsSystemThemeSource : ISystemThemeSource, IDisposable
{
    /// <summary>The registry key of the personalization settings of the current user.</summary>
    public const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>The registry value of the application theme.</summary>
    public const string AppsUseLightThemeValue = "AppsUseLightTheme";

    private volatile int _current;
    private bool _disposed;

    /// <summary>
    /// Reads the theme and starts to listen for changes of the Windows settings.
    /// </summary>
    public WindowsSystemThemeSource()
    {
        _current = (int)Read();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <inheritdoc />
    public AppTheme Current => (AppTheme)_current;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <summary>
    /// Changes the registry value of the application theme to a theme. A missing or unknown value is the light theme,
    /// because that is the default of Windows and the only theme of versions before Windows 10 1809.
    /// </summary>
    /// <param name="appsUseLightTheme">The value of <c>AppsUseLightTheme</c>, or null when it is missing.</param>
    /// <returns>The theme.</returns>
    public static AppTheme FromRegistryValue(object? appsUseLightTheme) =>
        appsUseLightTheme is int value && value == 0 ? AppTheme.Dark : AppTheme.Light;

    /// <summary>
    /// Stops to listen for changes. The static <see cref="SystemEvents"/> class would keep this object alive otherwise.
    /// </summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
    }

    /// <summary>
    /// Reads the application theme from the registry.
    /// </summary>
    /// <returns>The theme. The light theme when the value cannot be read.</returns>
    private static AppTheme Read()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return FromRegistryValue(key?.GetValue(AppsUseLightThemeValue));
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return AppTheme.Light;
        }
    }

    /// <summary>
    /// Reads the theme again after a change of the general settings, and raises <see cref="Changed"/> when the theme is different.
    /// </summary>
    /// <param name="sender">Not used.</param>
    /// <param name="e">The category of the change.</param>
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General)
        {
            return;
        }

        int theme = (int)Read();
        if (Interlocked.Exchange(ref _current, theme) != theme)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
