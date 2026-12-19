using HyperVmware.Displays;

namespace HyperVmware.ViewModels;

/// <summary>
/// One choice of a list in the console session settings dialog.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="Value">The value.</param>
/// <param name="Text">The text that the list shows.</param>
public sealed record SettingChoice<T>(T Value, string Text)
{
    /// <summary>Gives the text that the list shows.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Text;
}

/// <summary>
/// The view model of the Console Session Settings dialog: basic or enhanced session, the display resolution and the
/// local resources of an enhanced session. These are the "Display" and "Local Resources" tabs that
/// Virtual Machine Connection shows before it connects an enhanced session.
/// </summary>
public sealed class ConsoleSessionSettingsViewModel : ObservableObject
{
    private readonly VmDisplaySettings _original;
    private bool _enhancedSession;
    private bool _fitToWindow;
    private SessionResolution _resolution;
    private bool _autofitGuest;
    private bool _hostMouseInput;
    private bool _clipboard;
    private bool _printers;
    private bool _smartCards;
    private bool _drives;
    private AudioPlayback _audio;
    private bool _audioRecording;
    private WindowsKeyTarget _windowsKeys;

    /// <summary>
    /// Makes the view model with the current settings of a virtual machine.
    /// </summary>
    /// <param name="vmName">The virtual machine display name.</param>
    /// <param name="settings">The current display settings.</param>
    public ConsoleSessionSettingsViewModel(string vmName, VmDisplaySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        VmName = vmName;
        _original = settings;
        _enhancedSession = settings.EnhancedSession;
        SessionResolution? fixedSize = settings.GetResolution();
        _fitToWindow = fixedSize is null;
        _resolution = fixedSize ?? DefaultResolution;
        if (!Resolutions.Contains(_resolution))
        {
            Resolutions = [.. Resolutions, _resolution];
        }

        _autofitGuest = settings.AutofitGuest;
        _hostMouseInput = settings.HostMouseInput;
        ConsoleResources resources = settings.GetResources();
        _clipboard = resources.Clipboard;
        _printers = resources.Printers;
        _smartCards = resources.SmartCards;
        _drives = resources.Drives;
        _audio = resources.Audio;
        _audioRecording = resources.AudioRecording;
        _windowsKeys = resources.WindowsKeys;
    }

    /// <summary>The resolution that the list selects when the settings have no fixed resolution.</summary>
    public static SessionResolution DefaultResolution { get; } = new(1920, 1080);

    /// <summary>The choices for the sound of the guest.</summary>
    public static IReadOnlyList<SettingChoice<AudioPlayback>> AudioChoices { get; } =
    [
        new(AudioPlayback.ThisComputer, "Play on this computer"),
        new(AudioPlayback.RemoteComputer, "Play in the virtual machine"),
        new(AudioPlayback.DoNotPlay, "Do not play"),
    ];

    /// <summary>The choices for Windows key combinations.</summary>
    public static IReadOnlyList<SettingChoice<WindowsKeyTarget>> WindowsKeyChoices { get; } =
    [
        new(WindowsKeyTarget.ThisComputer, "On this computer"),
        new(WindowsKeyTarget.VirtualMachine, "On the virtual machine"),
        new(WindowsKeyTarget.FullScreenOnly, "Only when using the full screen"),
    ];

    /// <summary>The virtual machine display name.</summary>
    public string VmName { get; }

    /// <summary>The fixed resolutions that the list shows.</summary>
    public IReadOnlyList<SessionResolution> Resolutions { get; } = SessionResolution.Presets;

    /// <summary>True for an enhanced session in the tab. False for a basic session.</summary>
    public bool EnhancedSession
    {
        get => _enhancedSession;
        set => SetProperty(ref _enhancedSession, value);
    }

    /// <summary>True to fit the resolution of an enhanced session to the console area. False for <see cref="Resolution"/>.</summary>
    public bool FitToWindow
    {
        get => _fitToWindow;
        set
        {
            if (SetProperty(ref _fitToWindow, value))
            {
                OnPropertyChanged(nameof(UseFixedResolution));
            }
        }
    }

    /// <summary>True to use <see cref="Resolution"/>. The opposite of <see cref="FitToWindow"/>, for the radio buttons.</summary>
    public bool UseFixedResolution
    {
        get => !_fitToWindow;
        set => FitToWindow = !value;
    }

    /// <summary>The fixed resolution of an enhanced session.</summary>
    public SessionResolution Resolution
    {
        get => _resolution;
        set => SetProperty(ref _resolution, value);
    }

    /// <summary>True to change the guest resolution when the console area changes size (VMware: Autofit Guest).</summary>
    public bool AutofitGuest
    {
        get => _autofitGuest;
        set => SetProperty(ref _autofitGuest, value);
    }

    /// <summary>True to send the mouse of a basic session through the emulated PS/2 mouse of the host.</summary>
    public bool HostMouseInput
    {
        get => _hostMouseInput;
        set => SetProperty(ref _hostMouseInput, value);
    }

    /// <summary>True to share the clipboard.</summary>
    public bool Clipboard
    {
        get => _clipboard;
        set => SetProperty(ref _clipboard, value);
    }

    /// <summary>True to give the printers of this computer to the guest.</summary>
    public bool Printers
    {
        get => _printers;
        set => SetProperty(ref _printers, value);
    }

    /// <summary>True to give the smart cards of this computer to the guest.</summary>
    public bool SmartCards
    {
        get => _smartCards;
        set => SetProperty(ref _smartCards, value);
    }

    /// <summary>True to give the drives of this computer to the guest.</summary>
    public bool Drives
    {
        get => _drives;
        set => SetProperty(ref _drives, value);
    }

    /// <summary>Where the sound of the guest plays.</summary>
    public AudioPlayback Audio
    {
        get => _audio;
        set => SetProperty(ref _audio, value);
    }

    /// <summary>True to give the microphone of this computer to the guest.</summary>
    public bool AudioRecording
    {
        get => _audioRecording;
        set => SetProperty(ref _audioRecording, value);
    }

    /// <summary>Where Windows key combinations go.</summary>
    public WindowsKeyTarget WindowsKeys
    {
        get => _windowsKeys;
        set => SetProperty(ref _windowsKeys, value);
    }

    /// <summary>
    /// Gives the display settings with the values of the dialog. The monitor layout and the Unity programs do not change.
    /// When the resources are the defaults, the settings keep no resources, so that a later change of the defaults applies.
    /// </summary>
    /// <returns>The new settings.</returns>
    public VmDisplaySettings ToSettings()
    {
        var resources = new ConsoleResources(_clipboard, _printers, _smartCards, _drives, _audio, _audioRecording, _windowsKeys);
        return _original with
        {
            EnhancedSession = _enhancedSession,
            Resolution = _fitToWindow ? null : _resolution.ToString(),
            AutofitGuest = _autofitGuest,
            HostMouseInput = _hostMouseInput,
            Resources = resources == ConsoleResources.Default ? null : resources,
        };
    }
}
