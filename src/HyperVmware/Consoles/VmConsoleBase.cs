using System.Windows;
using HyperVmware.Displays;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Consoles;

/// <summary>
/// The connection state of a virtual machine console.
/// </summary>
public enum ConsoleState
{
    /// <summary>The console is not connected.</summary>
    Disconnected,

    /// <summary>The console connects.</summary>
    Connecting,

    /// <summary>The console is connected and shows the live display.</summary>
    Connected,
}

/// <summary>
/// The base class for a live console of one virtual machine. A subclass supplies the view and the
/// connection. This class supplies the state, the status text and the commands for the console toolbar.
/// </summary>
public abstract class VmConsoleBase : ObservableObject, IDisposable
{
    private ConsoleState _state;
    private DisplayScaleMode _lastStretch = DisplayScaleMode.KeepAspectRatio;
    private string? _errorText;
    private MonitorLayout? _monitorLayout;
    private VmDisplaySettings _sessionSettings = new();
    private bool _disposed;

    /// <summary>
    /// Makes the console base for one virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    protected VmConsoleBase(string vmId, string vmName)
    {
        VmId = vmId;
        VmName = vmName;

        CtrlAltDelCommand = new RelayCommand(_ => SendCtrlAltDel(), _ => State == ConsoleState.Connected && SupportsCtrlAltDel);
        FullScreenCommand = new RelayCommand(_ => EnterFullScreen(), _ => State == ConsoleState.Connected);
        ReconnectCommand = new RelayCommand(_ => Connect(), _ => State == ConsoleState.Disconnected);
        ToggleStretchCommand = new RelayCommand(_ => ScaleMode = IsStretched ? DisplayScaleMode.RealSize : _lastStretch);
        ScaleModeCommand = new RelayCommand(mode => ScaleMode = (DisplayScaleMode)mode!, mode => mode is DisplayScaleMode);
        MultiMonitorCommand = new RelayCommand(_ => EnterLayoutFullScreen(), _ => State == ConsoleState.Connected);
        CycleMonitorsCommand = new RelayCommand(_ => CycleMonitors(), _ => State == ConsoleState.Connected);
        ToggleEnhancedSessionCommand = new RelayCommand(
            _ => ChangeSessionSettings(_sessionSettings with { EnhancedSession = !_sessionSettings.EnhancedSession }),
            _ => SupportsEnhancedSession);
    }

    /// <summary>
    /// Occurs when the console changes <see cref="MonitorLayout"/> itself, for example with
    /// <see cref="CycleMonitorsCommand"/>. The owner can then keep the new layout.
    /// </summary>
    public event EventHandler? MonitorLayoutChanged;

    /// <summary>
    /// Occurs when the console changes <see cref="SessionSettings"/> itself, for example with
    /// <see cref="ToggleEnhancedSessionCommand"/>. The owner can then keep the new settings.
    /// </summary>
    public event EventHandler? SessionSettingsChanged;

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine display name.</summary>
    public string VmName { get; }

    /// <summary>The element that shows the console. The same element stays for the life of the console.</summary>
    public abstract FrameworkElement View { get; }

    /// <summary>A short name of the console type, for example "Remote Desktop" or "Snapshot view".</summary>
    public abstract string KindText { get; }

    /// <summary>
    /// The host monitors for <see cref="MultiMonitorCommand"/>. Null to use each monitor of the host.
    /// </summary>
    public MonitorLayout? MonitorLayout
    {
        get => _monitorLayout;
        set => SetProperty(ref _monitorLayout, value);
    }

    /// <summary>True when the console can send Ctrl+Alt+Del to the guest.</summary>
    public virtual bool SupportsCtrlAltDel => true;

    /// <summary>True when the console can show an enhanced session (View > Enhanced Session of VMConnect.exe).</summary>
    public virtual bool SupportsEnhancedSession => false;

    /// <summary>
    /// The session settings of the virtual machine: basic or enhanced session, the local resources, the resolution
    /// and Autofit Guest. Use <see cref="UseSessionSettings"/> to change them.
    /// </summary>
    public VmDisplaySettings SessionSettings => _sessionSettings;

    /// <summary>True when the user wants an enhanced session in the tab.</summary>
    public bool WantsEnhancedSession => _sessionSettings.EnhancedSession;

    /// <summary>Switches the tab between a basic session and an enhanced session.</summary>
    public RelayCommand ToggleEnhancedSessionCommand { get; }

    /// <summary>The connection state.</summary>
    public ConsoleState State
    {
        get => _state;
        protected set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StateText));
                OnPropertyChanged(nameof(IsDisconnected));
                if (value == ConsoleState.Connected)
                {
                    // The errors of the last connection are not true now.
                    Notices.RemoveAll(NoticeSeverity.Error);
                }
            }
        }
    }

    /// <summary>
    /// The short state for the console bar: "Connected", "Connecting..." or "Disconnected".
    /// <see cref="StatusText"/> gives the full text, for the tooltip.
    /// </summary>
    public string StateText => _state switch
    {
        ConsoleState.Connected => "Connected",
        ConsoleState.Connecting => "Connecting...",
        _ => "Disconnected",
    };

    /// <summary>
    /// The messages in the bottom-right corner of the console, newest first. A new <see cref="ErrorText"/> adds a message.
    /// </summary>
    public ConsoleNoticeList Notices { get; } = new();

    /// <summary>True when the console is not connected. The toolbar then shows the Reconnect button.</summary>
    public bool IsDisconnected => _state == ConsoleState.Disconnected;

    /// <summary>The last connection error. Null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        protected set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(StatusText));
                ShowNotice(value, _state == ConsoleState.Disconnected ? NoticeSeverity.Error : NoticeSeverity.Warning);
            }
        }
    }

    /// <summary>The status text for the console toolbar.</summary>
    public string StatusText => _state switch
    {
        ConsoleState.Connected => _errorText is null ? $"Connected ({KindText})" : $"Connected ({KindText}). {_errorText}",
        ConsoleState.Connecting => "Connecting...",
        _ => _errorText is null ? "Disconnected" : $"Disconnected: {_errorText}",
    };

    /// <summary>
    /// How the console scales the guest display. It is a part of <see cref="SessionSettings"/>, and a change keeps it for the virtual machine.
    /// </summary>
    public DisplayScaleMode ScaleMode
    {
        get => _sessionSettings.ScaleMode;
        set
        {
            if (value != ScaleMode)
            {
                ChangeSessionSettings(_sessionSettings with { ScaleMode = value });
            }
        }
    }

    /// <summary>True when the display scales to fit the console area. False shows it at its real size.</summary>
    public bool IsStretched => ScaleMode != DisplayScaleMode.RealSize;

    /// <summary>Sends Ctrl+Alt+Del to the guest.</summary>
    public RelayCommand CtrlAltDelCommand { get; }

    /// <summary>
    /// Occurs when the user drops files or folders from the host on the console. The argument is the list of paths.
    /// A subclass whose view is not a WPF element (for example an ActiveX control) raises it with <see cref="OnFilesDropped"/>.
    /// For WPF views, the drop behavior of the tab handles the drop.
    /// </summary>
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;

    /// <summary>Shows the console in full screen.</summary>
    public RelayCommand FullScreenCommand { get; }

    /// <summary>Shows the console in full screen on the monitors of <see cref="MonitorLayout"/>.</summary>
    public RelayCommand MultiMonitorCommand { get; }

    /// <summary>
    /// Adds the next host monitor to <see cref="MonitorLayout"/> and shows the console in full screen on the new layout.
    /// After the layout with all monitors, the cycle goes back to one monitor. This is the
    /// "Cycle multiple monitors" command of VMware Workstation.
    /// </summary>
    public RelayCommand CycleMonitorsCommand { get; }

    /// <summary>Connects again after a disconnect.</summary>
    public RelayCommand ReconnectCommand { get; }

    /// <summary>Switches between the last stretch mode and the real size.</summary>
    public RelayCommand ToggleStretchCommand { get; }

    /// <summary>Selects a scale mode. The command parameter is the <see cref="DisplayScaleMode"/>.</summary>
    public RelayCommand ScaleModeCommand { get; }

    /// <summary>
    /// Starts the connection. The method returns at once. <see cref="State"/> tells the progress.
    /// </summary>
    public abstract void Connect();

    /// <summary>
    /// Stops the connection. The view stays, so <see cref="Connect"/> can start again.
    /// </summary>
    public abstract void Disconnect();

    /// <summary>
    /// Shows a message in the bottom-right corner of the console. An empty text shows nothing.
    /// </summary>
    /// <param name="text">The message text.</param>
    /// <param name="severity">The importance. An information message closes after a short time.</param>
    public void ShowNotice(string? text, NoticeSeverity severity) => Notices.Show(text, severity, DateTime.UtcNow);

    /// <summary>
    /// Changes the session settings. A connected console uses the new settings at once: it can connect again.
    /// The method does not raise <see cref="SessionSettingsChanged"/>, because the owner gave the settings.
    /// </summary>
    /// <param name="settings">The new settings.</param>
    public void UseSessionSettings(VmDisplaySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        VmDisplaySettings previous = _sessionSettings;
        _sessionSettings = settings;
        if (previous.EnhancedSession != settings.EnhancedSession)
        {
            OnPropertyChanged(nameof(WantsEnhancedSession));
        }

        if (previous.ScaleMode != settings.ScaleMode)
        {
            if (IsStretched)
            {
                _lastStretch = settings.ScaleMode;
            }

            OnPropertyChanged(nameof(ScaleMode));
            OnPropertyChanged(nameof(IsStretched));
            ApplyScaleMode(settings.ScaleMode);
        }

        OnPropertyChanged(nameof(SessionSettings));
        OnSessionSettingsChanged(previous);
    }

    /// <summary>
    /// Is called after <see cref="SessionSettings"/> changes. The default does nothing.
    /// </summary>
    /// <param name="previous">The settings before the change.</param>
    protected virtual void OnSessionSettingsChanged(VmDisplaySettings previous)
    {
    }

    /// <summary>
    /// Changes the session settings from a command of the console, and tells the owner with <see cref="SessionSettingsChanged"/>.
    /// </summary>
    /// <param name="settings">The new settings.</param>
    private void ChangeSessionSettings(VmDisplaySettings settings)
    {
        UseSessionSettings(settings);
        SessionSettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Raises <see cref="FilesDropped"/>. Empty lists are ignored.
    /// </summary>
    /// <param name="paths">The dropped paths.</param>
    protected void OnFilesDropped(IReadOnlyList<string> paths)
    {
        if (paths.Count > 0)
        {
            FilesDropped?.Invoke(this, paths);
        }
    }

    /// <summary>
    /// Sends Ctrl+Alt+Del to the guest. The default does nothing.
    /// </summary>
    protected virtual void SendCtrlAltDel()
    {
    }

    /// <summary>
    /// Shows the console in full screen. The default opens a full-screen window
    /// with the view that <see cref="CreateFullScreenView"/> gives. Push Ctrl+Alt+Enter or Esc to go back.
    /// </summary>
    protected virtual void EnterFullScreen()
    {
        var window = new HyperVmware.Views.FullScreenWindow(CreateFullScreenView(), VmName);
        window.Show();
    }

    /// <summary>
    /// Shows the console in full screen on more than one host monitor. The default opens one full-screen window
    /// over the bounding box of the monitors, with the view that <see cref="CreateFullScreenView"/> gives.
    /// </summary>
    /// <param name="layout">The layout. It has more than one monitor.</param>
    /// <param name="monitors">The monitors of the layout, in layout order.</param>
    protected virtual void EnterMultiMonitorFullScreen(MonitorLayout layout, IReadOnlyList<HostMonitor> monitors)
    {
        var window = new HyperVmware.Views.FullScreenWindow(CreateFullScreenView(), VmName);
        window.ShowOver(Displays.MonitorLayout.BoundsOf(monitors));
    }

    /// <summary>
    /// Gives a new element that shows the same display, for the full-screen window.
    /// Subclasses that override <see cref="EnterFullScreen"/> do not need this.
    /// </summary>
    /// <returns>The element for the full-screen window.</returns>
    protected virtual FrameworkElement CreateFullScreenView() => throw new NotSupportedException();

    /// <summary>
    /// Shows the console in full screen on the monitors of <see cref="MonitorLayout"/>. When the layout has
    /// one usable monitor, this is the same as <see cref="FullScreenCommand"/>.
    /// </summary>
    private void EnterLayoutFullScreen()
    {
        IReadOnlyList<HostMonitor> all = HostMonitors.GetAll();
        if (all.Count == 0)
        {
            EnterFullScreen();
            return;
        }

        MonitorLayout layout = (_monitorLayout ?? Displays.MonitorLayout.AllOf(all)).Normalize(all);
        if (layout.IsMultiMonitor)
        {
            EnterMultiMonitorFullScreen(layout, layout.Resolve(all));
        }
        else
        {
            EnterFullScreen();
        }
    }

    /// <summary>
    /// Changes <see cref="MonitorLayout"/> to the next step of the cycle, then shows the console in full screen.
    /// </summary>
    private void CycleMonitors()
    {
        IReadOnlyList<HostMonitor> all = HostMonitors.GetAll();
        if (all.Count == 0)
        {
            return;
        }

        MonitorLayout start = _monitorLayout ?? Displays.MonitorLayout.Single(all.FirstOrDefault(m => m.IsPrimary)?.Id ?? all[0].Id);
        MonitorLayout = start.Cycle(all);
        MonitorLayoutChanged?.Invoke(this, EventArgs.Empty);
        EnterLayoutFullScreen();
    }

    /// <summary>
    /// Changes the scale mode of the view. A new view must start with the default mode of <see cref="VmDisplaySettings"/>.
    /// </summary>
    /// <param name="mode">The new mode.</param>
    protected abstract void ApplyScaleMode(DisplayScaleMode mode);

    /// <summary>
    /// Releases the resources of the console. Subclasses release their own resources.
    /// </summary>
    /// <param name="disposing">True when called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
    }

    /// <summary>
    /// Disconnects and releases the console. Call this once when the console is not necessary.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
