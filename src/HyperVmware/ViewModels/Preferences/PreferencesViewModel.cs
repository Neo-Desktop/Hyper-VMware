using HyperVmware.Preferences;

namespace HyperVmware.ViewModels.Preferences;

/// <summary>
/// One choice in a list of the preferences dialog.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="Value">The value.</param>
/// <param name="Text">The text to show.</param>
public sealed record Choice<T>(T Value, string Text);

/// <summary>
/// The Edit > Preferences dialog, as in VMware Workstation: a list of pages on the left and the page on the right.
/// The pages are Workspace, Hotkeys and Updates. The dialog edits a copy. <see cref="Apply"/> keeps the changes.
/// </summary>
public sealed class PreferencesViewModel : ObservableObject
{
    /// <summary>The page numbers.</summary>
    public const int WorkspacePage = 0, HotkeysPage = 1, UpdatesPage = 2;

    private readonly PreferencesController _controller;
    private int _selectedPage;
    private string _defaultVmFolder;
    private TrayIconMode _trayIcon;
    private bool _keepRunningInBackground;
    private bool _notifyStateChanges;
    private HotkeyModifiers _hotkeyModifiers;
    private bool _checkForUpdates;
    private UpdateChannel _channel;
    private bool _writeErrorLog;

    /// <summary>
    /// Makes the dialog data from the current preferences.
    /// </summary>
    /// <param name="controller">The preferences of the application.</param>
    /// <param name="page">The page to show first.</param>
    public PreferencesViewModel(PreferencesController controller, int page = WorkspacePage)
    {
        _controller = controller;
        AppPreferences current = controller.Current;
        _selectedPage = page;
        _defaultVmFolder = current.DefaultVmFolder ?? string.Empty;
        _trayIcon = current.TrayIcon;
        _keepRunningInBackground = current.KeepRunningInBackground;
        _notifyStateChanges = current.NotifyStateChanges;
        _hotkeyModifiers = current.HotkeyModifiers;
        _checkForUpdates = current.CheckForUpdates;
        _channel = controller.Channel;
        _writeErrorLog = controller.WritesErrorLog;
        Updates = new UpdateCheckViewModel(controller, () => _channel);
    }

    /// <summary>The names of the pages, in page number order.</summary>
    public IReadOnlyList<string> Pages { get; } = new[] { "Workspace", "Hotkeys", "Updates" };

    /// <summary>The page that shows.</summary>
    public int SelectedPage
    {
        get => _selectedPage;
        set => SetProperty(ref _selectedPage, value);
    }

    /// <summary>The default folder for new virtual machines on this computer. Empty uses the folder of the Hyper-V host.</summary>
    public string DefaultVmFolder
    {
        get => _defaultVmFolder;
        set => SetProperty(ref _defaultVmFolder, value ?? string.Empty);
    }

    /// <summary>The choices for the icon in the notification area.</summary>
    public IReadOnlyList<Choice<TrayIconMode>> TrayIconChoices { get; } = new[]
    {
        new Choice<TrayIconMode>(TrayIconMode.Always, "Always"),
        new Choice<TrayIconMode>(TrayIconMode.WhenVmsRunning, "When a virtual machine is powered on"),
        new Choice<TrayIconMode>(TrayIconMode.Never, "Never"),
    };

    /// <summary>When the icon shows in the notification area.</summary>
    public TrayIconMode TrayIcon
    {
        get => _trayIcon;
        set
        {
            if (SetProperty(ref _trayIcon, value))
            {
                OnPropertyChanged(nameof(CanKeepRunning));
                OnPropertyChanged(nameof(BackgroundHint));
            }
        }
    }

    /// <summary>True when the icon mode lets the application continue in the background.</summary>
    public bool CanKeepRunning => TrayIcon != TrayIconMode.Never;

    /// <summary>True to hide the window in the notification area when the user closes it.</summary>
    public bool KeepRunningInBackground
    {
        get => _keepRunningInBackground;
        set
        {
            if (SetProperty(ref _keepRunningInBackground, value))
            {
                OnPropertyChanged(nameof(BackgroundHint));
            }
        }
    }

    /// <summary>The text under the background check box. It tells what the close button does with the current values.</summary>
    public string BackgroundHint => (KeepRunningInBackground, TrayIcon) switch
    {
        (true, TrayIconMode.Always) => "The close button hides the window. To close the application, use File > Exit or Exit on the icon menu.",
        (true, TrayIconMode.WhenVmsRunning) => "The close button hides the window while a virtual machine is powered on. Otherwise it closes the application.",
        _ => "The close button closes the application. The virtual machines continue to run in Hyper-V.",
    };

    /// <summary>True to show a notification when a virtual machine changes its power state while the window is hidden.</summary>
    public bool NotifyStateChanges
    {
        get => _notifyStateChanges;
        set => SetProperty(ref _notifyStateChanges, value);
    }

    /// <summary>True to write unexpected errors, with their stack traces, to the error log.</summary>
    public bool WriteErrorLog
    {
        get => _writeErrorLog;
        set => SetProperty(ref _writeErrorLog, value);
    }

    /// <summary>The folder of the error log, for the hint under the check box.</summary>
    public string ErrorLogFolder => Services.ErrorLog.DefaultFolder;

    /// <summary>The hotkey combinations that the user can select.</summary>
    public IReadOnlyList<Choice<HotkeyModifiers>> HotkeyChoices { get; } =
        Hotkeys.Presets.Select(p => new Choice<HotkeyModifiers>(p, Hotkeys.ToText(p))).ToArray();

    /// <summary>The selected hotkey combination.</summary>
    public HotkeyModifiers HotkeyModifiers
    {
        get => _hotkeyModifiers;
        set
        {
            if (SetProperty(ref _hotkeyModifiers, value))
            {
                OnPropertyChanged(nameof(Shortcuts));
            }
        }
    }

    /// <summary>All the keyboard shortcuts with the selected hotkey combination.</summary>
    public IReadOnlyList<KeyboardShortcut> Shortcuts => Hotkeys.Shortcuts(HotkeyModifiers);

    /// <summary>True to look for a new version when the application starts.</summary>
    public bool CheckForUpdates
    {
        get => _checkForUpdates;
        set => SetProperty(ref _checkForUpdates, value);
    }

    /// <summary>True to look only for stable releases.</summary>
    public bool IsStableChannel
    {
        get => _channel == UpdateChannel.Stable;
        set => SetChannel(value ? UpdateChannel.Stable : UpdateChannel.Nightly);
    }

    /// <summary>True to look also for release candidates and nightly builds.</summary>
    public bool IsNightlyChannel
    {
        get => _channel == UpdateChannel.Nightly;
        set => SetChannel(value ? UpdateChannel.Nightly : UpdateChannel.Stable);
    }

    /// <summary>The update check of the Updates page. It uses the channel that the page shows.</summary>
    public UpdateCheckViewModel Updates { get; }

    /// <summary>
    /// Gives the preferences with the values of the dialog. The values that the dialog does not show do not change.
    /// </summary>
    /// <returns>The preferences.</returns>
    public AppPreferences ToPreferences()
    {
        AppPreferences current = _controller.Current;

        // Keep "no channel" (follow the running build) when the user did not change the channel.
        UpdateChannel? channel = current.UpdateChannel is null && _channel == _controller.Channel ? null : _channel;

        // Keep "no value" (follow the running build) when the user did not change the error log setting.
        bool? writeErrorLog = current.WriteErrorLog is null && WriteErrorLog == _controller.WritesErrorLog ? null : WriteErrorLog;
        AppPreferences edited = current with
        {
            DefaultVmFolder = DefaultVmFolder,
            TrayIcon = TrayIcon,
            KeepRunningInBackground = KeepRunningInBackground,
            NotifyStateChanges = NotifyStateChanges,
            HotkeyModifiers = HotkeyModifiers,
            CheckForUpdates = CheckForUpdates,
            UpdateChannel = channel,
            WriteErrorLog = writeErrorLog,
        };
        return edited.Normalize();
    }

    /// <summary>
    /// Keeps the values of the dialog.
    /// </summary>
    /// <returns>False when the preferences file could not be written.</returns>
    public bool Apply() => _controller.Update(ToPreferences());

    /// <summary>
    /// Sets the update channel and tells both radio buttons.
    /// </summary>
    /// <param name="channel">The channel.</param>
    private void SetChannel(UpdateChannel channel)
    {
        if (_channel != channel)
        {
            _channel = channel;
            OnPropertyChanged(nameof(IsStableChannel));
            OnPropertyChanged(nameof(IsNightlyChannel));
        }
    }
}
