namespace HyperVmware.Preferences;

/// <summary>
/// When the application shows its icon in the notification area of the taskbar.
/// The values are the same as the "Show tray icon" values of VMware Workstation.
/// </summary>
public enum TrayIconMode
{
    /// <summary>The icon shows while the application runs.</summary>
    Always,

    /// <summary>The icon shows only while one or more virtual machines are on.</summary>
    WhenVmsRunning,

    /// <summary>The icon does not show.</summary>
    Never,
}

/// <summary>
/// The releases that the update check looks for.
/// </summary>
public enum UpdateChannel
{
    /// <summary>Only tagged releases without a pre-release part, for example v1.2.0.</summary>
    Stable,

    /// <summary>Tagged releases, release candidates and the rolling "nightly" prerelease.</summary>
    Nightly,
}

/// <summary>
/// The modifier keys of a hotkey. The values can be combined.
/// The values do not use WPF types, so that the unit tests run on Linux.
/// </summary>
[Flags]
public enum HotkeyModifiers
{
    /// <summary>No modifier key.</summary>
    None = 0,

    /// <summary>The Alt key.</summary>
    Alt = 1,

    /// <summary>The Ctrl key.</summary>
    Control = 2,

    /// <summary>The Shift key.</summary>
    Shift = 4,

    /// <summary>The Windows logo key.</summary>
    Windows = 8,
}

/// <summary>
/// The preferences of the user, as in the Edit > Preferences dialog of VMware Workstation.
/// The application keeps one copy in <c>%LOCALAPPDATA%\HyperVmware\preferences.json</c>.
/// </summary>
/// <remarks>
/// The record is immutable. The dialog edits a copy and the application replaces the old record when the user clicks OK.
/// Use <see cref="Normalize"/> after you read a file, because a file that a person edited can contain bad values.
/// </remarks>
public sealed record AppPreferences
{
    /// <summary>The modifier keys that the application uses when the file does not set them: Ctrl+Alt, as in VMware Workstation.</summary>
    public const HotkeyModifiers DefaultHotkeyModifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt;

    /// <summary>
    /// The default folder for new virtual machines and clones on this computer.
    /// Null or empty uses the default folder of the Hyper-V host. Remote hosts always use their own default folder.
    /// </summary>
    public string? DefaultVmFolder { get; init; }

    /// <summary>When the icon shows in the notification area.</summary>
    public TrayIconMode TrayIcon { get; init; } = TrayIconMode.Always;

    /// <summary>
    /// True to keep the application in the notification area when the user closes the main window.
    /// The application continues to run only when the icon can show. See <see cref="TrayPolicy"/>.
    /// </summary>
    public bool KeepRunningInBackground { get; init; } = true;

    /// <summary>True to show a notification when a virtual machine changes its power state while the main window is hidden.</summary>
    public bool NotifyStateChanges { get; init; } = true;

    /// <summary>The modifier keys of the hotkeys, for example Ctrl+Alt for Ctrl+Alt+Enter (full screen).</summary>
    public HotkeyModifiers HotkeyModifiers { get; init; } = DefaultHotkeyModifiers;

    /// <summary>True to look for a new version when the application starts, at most one time each day.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>
    /// The releases that the update check looks for. Null uses the channel of the running build:
    /// a nightly build looks for nightly builds, and other builds look for stable releases.
    /// </summary>
    public UpdateChannel? UpdateChannel { get; init; }

    /// <summary>The version that the user told the update check to skip. Null when the user skipped no version.</summary>
    public string? SkippedVersion { get; init; }

    /// <summary>The time of the last update check, in UTC. Null before the first check.</summary>
    public DateTimeOffset? LastUpdateCheck { get; init; }

    /// <summary>
    /// True to write unexpected errors, with their stack traces, to the error log in <c>%LOCALAPPDATA%\HyperVmware\Logs</c>.
    /// Null uses the default of the running build: a Debug build writes the log, and other builds do not.
    /// The error handler shows a message for each unexpected error, with or without the log.
    /// </summary>
    public bool? WriteErrorLog { get; init; }

    /// <summary>
    /// Gives the update channel to use.
    /// </summary>
    /// <param name="runningIsNightly">True when the running build is a nightly build.</param>
    /// <returns><see cref="UpdateChannel"/>, or the channel of the running build when it is null.</returns>
    public UpdateChannel EffectiveChannel(bool runningIsNightly) =>
        UpdateChannel ?? (runningIsNightly ? Preferences.UpdateChannel.Nightly : Preferences.UpdateChannel.Stable);

    /// <summary>
    /// Tells if the application writes the error log.
    /// </summary>
    /// <param name="isDebugBuild">True when the running build is a Debug build.</param>
    /// <returns><see cref="WriteErrorLog"/>, or <paramref name="isDebugBuild"/> when it is null.</returns>
    public bool EffectiveWriteErrorLog(bool isDebugBuild) => WriteErrorLog ?? isDebugBuild;

    /// <summary>
    /// Gives a copy with good values. Unknown enum values go back to their defaults, a hotkey without both Ctrl and
    /// another modifier goes back to Ctrl+Alt, and blank text becomes null.
    /// </summary>
    /// <returns>The clean copy.</returns>
    public AppPreferences Normalize() => this with
    {
        DefaultVmFolder = string.IsNullOrWhiteSpace(DefaultVmFolder) ? null : DefaultVmFolder.Trim(),
        TrayIcon = Enum.IsDefined(TrayIcon) ? TrayIcon : TrayIconMode.Always,
        HotkeyModifiers = Hotkeys.IsValid(HotkeyModifiers) ? HotkeyModifiers : DefaultHotkeyModifiers,
        UpdateChannel = UpdateChannel is { } channel && !Enum.IsDefined(channel) ? null : UpdateChannel,
        SkippedVersion = string.IsNullOrWhiteSpace(SkippedVersion) ? null : SkippedVersion.Trim(),
    };
}
