using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using HyperVmware.Displays;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// A live console that uses the Hyper-V Virtual Machine Connection protocol: Remote Desktop to
/// port 2179 of the host, with the virtual machine GUID as the pre-connection blob (PCB).
/// This is the same protocol as VMConnect.exe. The console has full keyboard and mouse input.
/// </summary>
/// <remarks>
/// By default the tab uses a basic session, which works with each guest. The user can switch the tab to an enhanced session
/// (<see cref="VmConsoleBase.ToggleEnhancedSessionCommand"/>), which gives the local resources of
/// <see cref="VmDisplaySettings.GetResources"/> to the guest and can fit the guest resolution to the tab.
/// When an enhanced session fails, the tab goes back to a basic session.
/// Full screen on more than one monitor always uses an enhanced session, because only the Remote Desktop server of the
/// guest can show more than one monitor. When the user leaves that full-screen mode, the console goes back to the session of the tab.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class RdpVmConsole : VmConsoleBase
{
    /// <summary>The TCP port of the Hyper-V Virtual Machine Management service console.</summary>
    public const int ConsolePort = RdpEndpoint.VmConnectPort;

    private const string MultiMonitorFailedText =
        "Full screen on more than one monitor needs an enhanced session. Make sure that the guest supports enhanced sessions and that a user can sign in.";

    private const string EnhancedFailedText =
        "The enhanced session is not available, so the console uses a basic session. Make sure that the guest supports enhanced sessions and that a user can sign in.";

    /// <summary>The time to wait after the last size change before the guest resolution changes.</summary>
    private static readonly TimeSpan AutofitDelay = TimeSpan.FromMilliseconds(600);

    private readonly HostConnection _connection;
    private readonly RdpClientDriver _driver;
    private readonly RdpConsoleSurface _surface;

    /// <summary>The place of the surface in the tab. The surface moves to <see cref="_fullScreen"/> and back.</summary>
    private readonly System.Windows.Forms.Panel _tabFrame;
    private readonly WindowsFormsHost _host;
    private readonly WmiVmInputService _input;
    private readonly HostMouseCapture _hostMouse;
    private string? _notice;
    private readonly DispatcherTimer _autofit;
    private int _monitorCount = 1;
    private bool _switching;
    private bool _disconnecting;
    private bool _multiMonitor;
    private SessionResolution? _lastAutofit;
    private RdpFullScreenForm? _fullScreen;

    /// <summary>
    /// Makes a Remote Desktop console. The ActiveX control is made at once, so this
    /// constructor throws when mstscax.dll is not available (for example, on Server Core).
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    public RdpVmConsole(HostConnection connection, string vmId, string vmName)
        : base(vmId, vmName)
    {
        _connection = connection;
        _driver = new RdpClientDriver(connection, RdpEndpoint.VmConnect(connection, vmId, enhanced: false));
        _driver.StateChanged += (_, _) => OnDriverStateChanged();
        _driver.FullScreenExited += (_, _) => OnFullScreenExited();
        _driver.FullScreenRequested += OnFullScreenRequested;

        // AxHost throws NotSupportedException when a handler is added to its drag-and-drop events.
        // Thus a panel holds the ActiveX host and gets the drag-and-drop events and the size changes.
        _surface = new RdpConsoleSurface(_driver.Control);
        _surface.DragEnter += OnDragEnter;
        _surface.DragDrop += OnDragDrop;
        _surface.SizeChanged += (_, _) => ScheduleAutofit();
        _autofit = new DispatcherTimer { Interval = AutofitDelay };
        _autofit.Tick += (_, _) => Autofit();
        _driver.RemoteSizeChanged += size => _surface.GuestSize = size;
        _tabFrame = new System.Windows.Forms.Panel { BackColor = System.Drawing.Color.Black };
        _tabFrame.Controls.Add(_surface);
        _host = new WindowsFormsHost { Child = _tabFrame };
        _host.Loaded += (_, _) => _driver.TryConnectPending();

        // The service connects to the host only when the capture sends the first input.
        _input = new WmiVmInputService(connection);
        _hostMouse = new HostMouseCapture(_driver.Control, _input, vmId);
        _hostMouse.CaptureChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(KindText));
            OnPropertyChanged(nameof(StatusText));
        };
    }

    /// <summary>
    /// Gives true when the Remote Desktop ActiveX control (version 9 or later) is registered on this computer.
    /// </summary>
    public static bool IsAvailable
    {
        get
        {
            using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(
                @"CLSID\{8B918B82-7985-4C24-89DF-C33AD2BBFBCD}\InprocServer32");
            return key is not null;
        }
    }

    /// <inheritdoc />
    public override FrameworkElement View => _host;

    /// <inheritdoc />
    public override string KindText => (IsMultiMonitorSession, IsEnhancedSession) switch
    {
        (true, _) => $"enhanced session, {_monitorCount} monitors",
        (false, true) => "enhanced session",
        _ when _hostMouse.IsCaptured => "Virtual Machine Connection, PS/2 mouse captured: push Ctrl+Alt to release",
        _ when _hostMouse.Enabled => "Virtual Machine Connection, PS/2 mouse: click to capture",
        _ => "Virtual Machine Connection",
    };

    /// <inheritdoc />
    public override bool SupportsEnhancedSession => true;

    /// <summary>True while the console shows an enhanced session on more than one monitor.</summary>
    public bool IsMultiMonitorSession => _multiMonitor && IsEnhancedSession;

    /// <summary>True while the console shows an enhanced session, in the tab or on more than one monitor.</summary>
    public bool IsEnhancedSession => _driver.Endpoint.Kind == RdpSessionKind.Enhanced;

    /// <inheritdoc />
    public override void Connect()
    {
        _notice = null;
        ConnectTab();
    }

    /// <inheritdoc />
    public override void Disconnect()
    {
        _disconnecting = true;
        try
        {
            _autofit.Stop();
            CloseFullScreen();
            _driver.Disconnect();
        }
        finally
        {
            _disconnecting = false;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The console surface moves to a <see cref="RdpFullScreenForm"/>, so that the scale mode also applies in full screen.
    /// Use the button on the bar, or push Ctrl+Alt+Break, to go back.
    /// </remarks>
    protected override void EnterFullScreen() => _driver.SetFullScreen(true);

    /// <inheritdoc />
    /// <remarks>
    /// The console connects again with an enhanced session in full screen. The Remote Desktop property
    /// "SelectedMonitors" gives the monitors of the layout to the guest.
    /// </remarks>
    protected override void EnterMultiMonitorFullScreen(MonitorLayout layout, IReadOnlyList<HostMonitor> monitors)
    {
        _notice = null;
        _monitorCount = monitors.Count;
        _multiMonitor = true;
        if (_driver.Control.Ocx is { } ocx)
        {
            ((dynamic)ocx).FullScreenTitle = FullScreenTitle;
        }

        Reconnect(
            RdpEndpoint.VmConnect(_connection, VmId, enhanced: true),
            new RdpSessionOptions(IsStretched, layout, StartFullScreen: true, Resources: SessionSettings.GetResources()));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A change between basic and enhanced session, or a change of the resources or the resolution of an enhanced session,
    /// connects the tab again. A change of Autofit Guest only changes the resolution. During full screen on more than one monitor,
    /// the new settings apply when the console goes back to the tab.
    /// </remarks>
    protected override void OnSessionSettingsChanged(VmDisplaySettings previous)
    {
        VmDisplaySettings current = SessionSettings;
        if (_multiMonitor || State == ConsoleState.Disconnected)
        {
            return;
        }

        bool reconnect = previous.EnhancedSession != current.EnhancedSession
            || (current.EnhancedSession && (previous.GetResources() != current.GetResources() || previous.Resolution != current.Resolution))
            || previous.GetResources().WindowsKeys != current.GetResources().WindowsKeys
            || (!current.EnhancedSession && previous.HostMouseInput != current.HostMouseInput);
        if (reconnect)
        {
            _notice = null;
            ConnectTab();
        }

        UpdateHostMouse();
        if (!reconnect && current.AutofitGuest && !previous.AutofitGuest)
        {
            ScheduleAutofit();
        }
    }

    /// <inheritdoc />
    protected override void SendCtrlAltDel() => _driver.SendCtrlAltDel();

    /// <inheritdoc />
    protected override void ApplyScaleMode(DisplayScaleMode mode)
    {
        _driver.SetSmartSizing(mode != DisplayScaleMode.RealSize);
        _surface.ScaleMode = mode;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseFullScreen();
            _autofit.Stop();
            _hostMouse.Dispose();
            _input.Dispose();
            _host.Child = null;
            _driver.Dispose();
            _tabFrame.Dispose();
            _host.Dispose();
        }
        else
        {
            _driver.Disconnect();
        }
    }

    /// <summary>The title of the full-screen window.</summary>
    private string FullScreenTitle => $"{VmName} - Hyper-VMware";

    /// <summary>
    /// Shows the copy cursor when the user drags files from the host over the console.
    /// The WPF drop events do not reach a Windows Forms control, so the console handles the drop itself.
    /// The panel that holds the ActiveX host gets the drop, because OLE gives a drop to the nearest parent window that accepts drops.
    /// </summary>
    /// <param name="sender">The panel that holds the ActiveX host.</param>
    /// <param name="e">The drag data.</param>
    private void OnDragEnter(object? sender, System.Windows.Forms.DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(System.Windows.Forms.DataFormats.FileDrop) == true
            ? System.Windows.Forms.DragDropEffects.Copy
            : System.Windows.Forms.DragDropEffects.None;
    }

    /// <summary>
    /// Raises <see cref="VmConsoleBase.FilesDropped"/> with the dropped paths.
    /// </summary>
    /// <param name="sender">The panel that holds the ActiveX host.</param>
    /// <param name="e">The drop data.</param>
    private void OnDragDrop(object? sender, System.Windows.Forms.DragEventArgs e)
    {
        if (e.Data?.GetData(System.Windows.Forms.DataFormats.FileDrop) is string[] paths)
        {
            OnFilesDropped(paths);
        }
    }

    /// <summary>
    /// Connects the session of the tab, on one monitor: an enhanced session when <see cref="VmConsoleBase.WantsEnhancedSession"/>
    /// is true, otherwise a basic session.
    /// </summary>
    private void ConnectTab()
    {
        if (WantsEnhancedSession)
        {
            ConnectEnhanced();
        }
        else
        {
            ConnectBasic();
        }
    }

    /// <summary>
    /// Connects a basic session in the tab, on one monitor.
    /// </summary>
    private void ConnectBasic()
    {
        _multiMonitor = false;
        Reconnect(
            RdpEndpoint.VmConnect(_connection, VmId, enhanced: false),
            new RdpSessionOptions(IsStretched, Resources: SessionSettings.GetResources(), HostMouseInput: SessionSettings.HostMouseInput));
    }

    /// <summary>
    /// Connects an enhanced session in the tab, on one monitor. The resolution is the fixed resolution of the settings,
    /// or else the size of the console area.
    /// </summary>
    private void ConnectEnhanced()
    {
        _multiMonitor = false;
        SessionResolution? size = SessionSettings.GetResolution() ?? ControlResolution();
        _lastAutofit = size;
        Reconnect(
            RdpEndpoint.VmConnect(_connection, VmId, enhanced: true),
            new RdpSessionOptions(IsStretched, Resources: SessionSettings.GetResources(), DesktopSize: size));
    }

    /// <summary>
    /// Gives the resolution that fills the console area.
    /// </summary>
    /// <returns>The resolution, or null when the area is too small or not shown yet.</returns>
    private SessionResolution? ControlResolution()
        => SessionResolution.Fit(_surface.ClientSize.Width, _surface.ClientSize.Height);

    /// <summary>
    /// Starts the wait before Autofit Guest changes the guest resolution. Each size change starts the wait again,
    /// so that a drag of the window border gives one change only.
    /// </summary>
    private void ScheduleAutofit()
    {
        _autofit.Stop();
        if (CanAutofit)
        {
            _autofit.Start();
        }
    }

    /// <summary>
    /// True when Autofit Guest can change the guest resolution: an enhanced session in the tab, with Autofit Guest on and no fixed resolution.
    /// </summary>
    private bool CanAutofit => IsEnhancedSession && !_multiMonitor && SessionSettings.AutofitGuest && SessionSettings.GetResolution() is null;

    /// <summary>
    /// Changes the guest resolution to the size of the console area (VMware: Autofit Guest).
    /// </summary>
    private void Autofit()
    {
        _autofit.Stop();
        if (!CanAutofit || State != ConsoleState.Connected || ControlResolution() is not { } size || size == _lastAutofit)
        {
            return;
        }

        if (_driver.UpdateDesktopSize(size))
        {
            _lastAutofit = size;
        }
    }

    /// <summary>
    /// Stops the current session and starts a new session with other settings. The state events of the
    /// disconnect are ignored, so that the console does not show a short "Disconnected" state.
    /// </summary>
    /// <param name="endpoint">The endpoint of the new session.</param>
    /// <param name="options">The settings of the new session.</param>
    private void Reconnect(RdpEndpoint endpoint, RdpSessionOptions options)
    {
        _switching = true;
        CloseFullScreen();
        try
        {
            _driver.Disconnect();
            _driver.Endpoint = endpoint;
            _driver.Options = options;
        }
        finally
        {
            _switching = false;
        }

        _driver.Connect();
        OnPropertyChanged(nameof(IsMultiMonitorSession));
        OnPropertyChanged(nameof(IsEnhancedSession));
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>
    /// Copies the state of the driver to the console. When an enhanced session fails, the console goes back to
    /// the session of the tab (or a basic session when the tab session is the one that failed) and keeps a notice for the status text.
    /// </summary>
    private void OnDriverStateChanged()
    {
        if (_switching || _disconnecting)
        {
            if (_disconnecting)
            {
                State = _driver.State;
            }

            return;
        }

        if (IsEnhancedSession && _driver.State == ConsoleState.Disconnected)
        {
            bool failed = _driver.ErrorText is not null;
            if (IsMultiMonitorSession)
            {
                _notice = failed ? MultiMonitorFailedText : null;
                ConnectTab();
                return;
            }

            if (failed)
            {
                _notice = EnhancedFailedText;
                ConnectBasic();
                return;
            }
        }

        bool newConnection = State != ConsoleState.Connected && _driver.State == ConsoleState.Connected;
        State = _driver.State;
        ErrorText = _driver.ErrorText ?? _notice;
        UpdateHostMouse();
        if (State == ConsoleState.Disconnected)
        {
            CloseFullScreen();
        }

        // The driver reports its state two times each second. A new wait for each report would never end.
        if (newConnection)
        {
            ScheduleAutofit();
        }
    }

    /// <summary>
    /// Turns the PS/2 mouse capture on for a connected basic session in the tab when the settings ask for it, and off otherwise.
    /// </summary>
    private void UpdateHostMouse()
    {
        bool enabled = SessionSettings.HostMouseInput && !IsEnhancedSession && State == ConsoleState.Connected;
        if (enabled != _hostMouse.Enabled)
        {
            _hostMouse.Enabled = enabled;
            OnPropertyChanged(nameof(KindText));
            OnPropertyChanged(nameof(StatusText));
        }
    }

    /// <summary>
    /// Opens or closes the full-screen window when the session asks for it: from <see cref="EnterFullScreen"/>, or when the user
    /// pushes Ctrl+Alt+Break.
    /// </summary>
    /// <param name="enter">True to enter full screen, false to leave it.</param>
    private void OnFullScreenRequested(bool enter)
    {
        if (!enter)
        {
            CloseFullScreen();
        }
        else if (_fullScreen is null && State == ConsoleState.Connected)
        {
            _fullScreen = new RdpFullScreenForm(_surface, FullScreenTitle);
            _fullScreen.FormClosed += (_, _) => OnFullScreenClosed();
            _fullScreen.Show();
            OnSurfaceMoved();
        }
    }

    /// <summary>
    /// Closes the full-screen window, if it is open. The surface goes back to the tab.
    /// </summary>
    private void CloseFullScreen() => _fullScreen?.Close();

    /// <summary>
    /// Sets the session back to the tab after the full-screen window closes, also when the user closes it with its button.
    /// </summary>
    private void OnFullScreenClosed()
    {
        _fullScreen = null;
        _driver.SetFullScreen(false);
        OnSurfaceMoved();
    }

    /// <summary>
    /// Gives the keyboard to the console after its surface moves to another window. The PS/2 mouse capture starts again,
    /// because it keeps the window that holds the console.
    /// </summary>
    private void OnSurfaceMoved()
    {
        _hostMouse.Enabled = false;
        UpdateHostMouse();
        if (State == ConsoleState.Connected)
        {
            _driver.Control.Focus();
        }
    }

    /// <summary>
    /// Goes back to the session of the tab when the user leaves the full screen on more than one monitor.
    /// </summary>
    private void OnFullScreenExited()
    {
        if (IsMultiMonitorSession)
        {
            ConnectTab();
        }
    }
}
