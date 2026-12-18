namespace HyperVmware.Preferences;

/// <summary>
/// The rules for the icon in the notification area and for the close button of the main window.
/// </summary>
public static class TrayPolicy
{
    /// <summary>
    /// Tells if the icon must show.
    /// </summary>
    /// <param name="preferences">The preferences.</param>
    /// <param name="anyVmRunning">True when one or more virtual machines are on.</param>
    /// <param name="windowHidden">True when the main window is hidden in the background.</param>
    /// <returns>True when the icon must show.</returns>
    /// <remarks>
    /// The icon always shows while the window is hidden, so that the user can open the window again.
    /// </remarks>
    public static bool ShowIcon(AppPreferences preferences, bool anyVmRunning, bool windowHidden) =>
        windowHidden || ModeAllowsIcon(preferences.TrayIcon, anyVmRunning);

    /// <summary>
    /// Tells if the close button must hide the main window instead of closing the application.
    /// </summary>
    /// <param name="preferences">The preferences.</param>
    /// <param name="anyVmRunning">True when one or more virtual machines are on.</param>
    /// <returns>
    /// True when <see cref="AppPreferences.KeepRunningInBackground"/> is set and the icon mode lets the icon show.
    /// With <see cref="TrayIconMode.WhenVmsRunning"/>, the application stays only while a virtual machine is on.
    /// </returns>
    public static bool HideOnClose(AppPreferences preferences, bool anyVmRunning) =>
        preferences.KeepRunningInBackground && ModeAllowsIcon(preferences.TrayIcon, anyVmRunning);

    /// <summary>
    /// Tells if an icon mode lets the icon show now.
    /// </summary>
    /// <param name="mode">The icon mode.</param>
    /// <param name="anyVmRunning">True when one or more virtual machines are on.</param>
    /// <returns>True for <see cref="TrayIconMode.Always"/>, and for <see cref="TrayIconMode.WhenVmsRunning"/> while a virtual machine is on.</returns>
    private static bool ModeAllowsIcon(TrayIconMode mode, bool anyVmRunning) => mode switch
    {
        TrayIconMode.Always => true,
        TrayIconMode.WhenVmsRunning => anyVmRunning,
        _ => false,
    };
}
