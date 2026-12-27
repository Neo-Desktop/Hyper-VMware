using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Threading;
using Microsoft.CSharp.RuntimeBinder;
using HyperVmware.Displays;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// The settings of one Remote Desktop connection that can change from one connection to the next.
/// </summary>
/// <param name="SmartSizing">True to scale the remote display, up or down, to the size of the control.</param>
/// <param name="Monitors">
/// The client monitors for a full-screen session with more than one monitor, or null for one monitor.
/// The endpoint must support Remote Desktop features (see <see cref="RdpEndpoint.SupportsRemoteDesktopFeatures"/>).
/// </param>
/// <param name="StartFullScreen">True to start the session in full screen.</param>
/// <param name="RemoteProgramMode">True for a RemoteApp session: the control shows no desktop, only the windows of the programs.</param>
/// <param name="Resources">The local resources for an enhanced session. Null for <see cref="ConsoleResources.Default"/>.</param>
/// <param name="DesktopSize">
/// The resolution of an enhanced session on one monitor. Null to let the control use the size of its window.
/// A basic session ignores it: the guest sets the resolution.
/// </param>
/// <param name="HostMouseInput">
/// True when the console sends the mouse through the emulated PS/2 mouse of the host (<see cref="HostMouseCapture"/>).
/// A basic session then uses absolute mouse mode, so that a mouse event that reaches the control does not move the pointer of
/// a guest with no Hyper-V mouse driver in the reversed direction.
/// </param>
public sealed record RdpSessionOptions(
    bool SmartSizing = true,
    MonitorLayout? Monitors = null,
    bool StartFullScreen = false,
    bool RemoteProgramMode = false,
    ConsoleResources? Resources = null,
    SessionResolution? DesktopSize = null,
    bool HostMouseInput = false);

/// <summary>
/// Drives one Remote Desktop ActiveX control (mstscax.dll): it sets the properties, connects, disconnects
/// and reads the connection state. The live console and the Unity mode session both use this class,
/// so that the settings of the control are in one location.
/// </summary>
/// <remarks>
/// The application calls the scriptable members of the control through <c>dynamic</c> (IDispatch) and the
/// non-scriptable members through the declarations in <c>RdpInterop.cs</c>.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class RdpClientDriver : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly HostConnection _connection;
    private readonly DispatcherTimer _poll;
    private ConsoleState _state;
    private bool _connectPending;
    private bool _wasConnected;
    private bool _wasFullScreen;
    private bool _disposed;

    /// <summary>
    /// Makes the driver and its control. The ActiveX control is made when the control gets a window handle.
    /// </summary>
    /// <param name="connection">The Hyper-V host and its credentials.</param>
    /// <param name="endpoint">The first endpoint. <see cref="Endpoint"/> can change it before each connection.</param>
    public RdpClientDriver(HostConnection connection, RdpEndpoint endpoint)
    {
        _connection = connection;
        Endpoint = endpoint;
        Control = new RdpAxHost { Dock = System.Windows.Forms.DockStyle.Fill };
        Control.RemoteSizeChanged += size => RemoteSizeChanged?.Invoke(size);
        Control.FullScreenRequested += enter => FullScreenRequested?.Invoke(enter);
        Control.HandleCreated += (_, _) => Control.BeginInvoke((Action)TryConnectPending);
        _poll = new DispatcherTimer { Interval = PollInterval };
        _poll.Tick += (_, _) => Poll();
    }

    /// <summary>Occurs when <see cref="State"/> or <see cref="ErrorText"/> changes.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Occurs once for each connection, when the session is connected.</summary>
    public event EventHandler? Connected;

    /// <summary>Occurs when the control leaves its own full-screen mode.</summary>
    public event EventHandler? FullScreenExited;

    /// <summary>
    /// Occurs when a session on one monitor asks for full screen (true) or asks to leave it (false).
    /// The owner shows the full-screen window. A session on more than one monitor uses the window of the control.
    /// </summary>
    public event Action<bool>? FullScreenRequested;

    /// <summary>Occurs when the resolution of the remote display changes, and once for each new connection.</summary>
    public event Action<System.Drawing.Size>? RemoteSizeChanged;

    /// <summary>The Windows Forms control that hosts the ActiveX control.</summary>
    public RdpAxHost Control { get; }

    /// <summary>The address and the protocol of the next connection.</summary>
    public RdpEndpoint Endpoint { get; set; }

    /// <summary>The settings of the next connection.</summary>
    public RdpSessionOptions Options { get; set; } = new();

    /// <summary>The connection state.</summary>
    public ConsoleState State => _state;

    /// <summary>The last connection error, or null.</summary>
    public string? ErrorText { get; private set; }

    /// <summary>
    /// Starts the connection with <see cref="Endpoint"/> and <see cref="Options"/>. When the ActiveX control
    /// does not exist yet, the connection starts when it exists. The method returns at once.
    /// </summary>
    public void Connect()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ErrorText = null;
        SetState(ConsoleState.Connecting);
        _connectPending = true;
        TryConnectPending();
    }

    /// <summary>
    /// Stops the connection. The control stays, so <see cref="Connect"/> can start again.
    /// </summary>
    public void Disconnect()
    {
        _connectPending = false;
        _poll.Stop();
        try
        {
            if (Control.Ocx is { } ocx)
            {
                dynamic client = ocx;
                if ((int)client.Connected != 0)
                {
                    client.Disconnect();
                }
            }
        }
        catch (COMException)
        {
        }

        SetState(ConsoleState.Disconnected);
    }

    /// <summary>
    /// Starts a pending connection when the ActiveX control exists. The control exists only after the
    /// host element is in a window, so the first try can be too early. The caller tries again later.
    /// </summary>
    public void TryConnectPending()
    {
        if (!_connectPending || _disposed || Control.Ocx is not { } ocx)
        {
            return;
        }

        _connectPending = false;
        try
        {
            Configure(ocx);
            _wasConnected = false;
            _wasFullScreen = Options.StartFullScreen;
            ((dynamic)ocx).Connect();
            _poll.Start();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
        {
            ErrorText = ex.Message;
            SetState(ConsoleState.Disconnected);
        }
    }

    /// <summary>
    /// Sends Ctrl+Alt+Del to the guest: the scan codes for Ctrl, Alt and Delete, down in that order,
    /// then up in the opposite order.
    /// </summary>
    public void SendCtrlAltDel()
    {
        if (Control.Ocx is not IMsRdpClientNonScriptable5 keys)
        {
            return;
        }

        const int Ctrl = 0x1D, Alt = 0x38, Delete = 0x53;
        const short Down = 0, Up = -1;
        Control.Focus();
        keys.SendKeys(6, [Down, Down, Down, Up, Up, Up], [Ctrl, Alt, Delete, Delete, Alt, Ctrl]);
    }

    /// <summary>
    /// Changes the scale mode of a connected session.
    /// </summary>
    /// <param name="stretch">True to fit the control, false for the real size.</param>
    public void SetSmartSizing(bool stretch)
    {
        Options = Options with { SmartSizing = stretch };
        if (Control.Ocx is { } ocx)
        {
            ((dynamic)ocx).AdvancedSettings9.SmartSizing = stretch;
        }
    }

    /// <summary>
    /// Changes the resolution of a connected enhanced session, without a new connection (VMware: Autofit Guest).
    /// The guest must support the Remote Desktop display control channel (Windows 8.1, Windows Server 2012 R2 and later).
    /// </summary>
    /// <param name="size">The new resolution.</param>
    /// <returns>True when the control accepted the request.</returns>
    public bool UpdateDesktopSize(SessionResolution size)
    {
        if (_state != ConsoleState.Connected || !Endpoint.SupportsRemoteDesktopFeatures || Control.Ocx is not { } ocx)
        {
            return false;
        }

        Options = Options with { DesktopSize = size };
        try
        {
            // Physical size 0: the guest keeps its DPI. Scale 100 percent for the desktop and the device.
            ((dynamic)ocx).UpdateSessionDisplaySettings((uint)size.Width, (uint)size.Height, 0u, 0u, 0u, 100u, 100u);
            return true;
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Changes the full-screen state of a connected session on one monitor. The control then raises <see cref="FullScreenRequested"/>
    /// when the state changes. In this state, the control also gives the Windows key combinations to the guest.
    /// </summary>
    /// <param name="fullScreen">True for full screen.</param>
    public void SetFullScreen(bool fullScreen)
    {
        if (_state == ConsoleState.Connected && Control.Ocx is { } ocx && (bool)((dynamic)ocx).FullScreen != fullScreen)
        {
            ((dynamic)ocx).FullScreen = fullScreen;
        }
    }

    /// <summary>
    /// Starts a program in a connected RemoteApp session.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <returns>Null when the request is sent, otherwise the error text.</returns>
    public string? StartRemoteProgram(SeamlessProgram program)
    {
        if (Control.Ocx is not { } ocx || _state != ConsoleState.Connected)
        {
            return "The Unity session is not connected.";
        }

        try
        {
            dynamic remote = ((dynamic)ocx).RemoteProgram;
            remote.ServerStartProgram(
                program.ExecutablePath,
                string.Empty,
                program.WorkingDirectory,
                program.ExpandPath,
                program.Arguments,
                program.ExpandArguments);
            return null;
        }
        catch (COMException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Disconnects and releases the control.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Disconnect();
        _disposed = true;
        Control.Dispose();
    }

    /// <summary>
    /// Sets the properties of the control for <see cref="Endpoint"/> and <see cref="Options"/>.
    /// For the Hyper-V console, these are the same settings as VMConnect.exe uses.
    /// </summary>
    /// <param name="ocx">The ActiveX control object.</param>
    private void Configure(object ocx)
    {
        RdpEndpoint endpoint = Endpoint;
        RdpSessionOptions options = Options;
        dynamic client = ocx;
        client.Server = endpoint.Server;
        client.ConnectingText = "Connecting to the virtual machine...";
        client.DisconnectedText = "Disconnected.";

        dynamic advanced = client.AdvancedSettings9;
        advanced.RDPPort = endpoint.Port;
        advanced.PCB = endpoint.Pcb ?? string.Empty;
        if (endpoint.AuthenticationServiceClass is { } serviceClass)
        {
            advanced.AuthenticationServiceClass = serviceClass;
        }

        advanced.AuthenticationLevel = endpoint.Kind == RdpSessionKind.GuestNetwork ? 2 : 0;
        advanced.SmartSizing = options.SmartSizing && !options.RemoteProgramMode;
        advanced.RelativeMouseMode = endpoint.Kind == RdpSessionKind.Basic && !options.HostMouseInput;
        advanced.EnableAutoReconnect = true;

        // The window of the control always stretches the picture to the full monitor. Thus the console shows a session on one
        // monitor in its own window. Only the window of the control can use more than one monitor.
        bool multimon = UsesMultimon(endpoint, options);
        advanced.ContainerHandledFullScreen = multimon || options.RemoteProgramMode ? 0 : 1;
        advanced.DisplayConnectionBar = multimon;
        advanced.ConnectionBarShowRestoreButton = true;

        ConfigureResources(client, advanced, endpoint, options);
        if (endpoint.SupportsRemoteDesktopFeatures && !options.RemoteProgramMode && options.DesktopSize is { } size)
        {
            client.DesktopWidth = size.Width;
            client.DesktopHeight = size.Height;
        }

        var nonScriptable = (IMsRdpClientNonScriptable5)ocx;
        nonScriptable.SetEnableCredSspSupport(true);
        nonScriptable.SetNegotiateSecurityLayer(endpoint.NegotiateSecurityLayer);

        var extended = (IMsRdpExtendedSettings)ocx;
        object disableDelegation = endpoint.UsesHostCredentials;
        extended.SetProperty("DisableCredentialsDelegation", ref disableDelegation);

        // SmartSizing makes a picture only smaller. EnableZoom lets it also make the picture larger than the guest resolution.
        TrySet(() =>
        {
            object enableZoom = !multimon && !options.RemoteProgramMode;
            extended.SetProperty("EnableZoom", ref enableZoom);
        });

        ConfigureMonitors(client, nonScriptable, extended, multimon, options);
        ((dynamic)client.RemoteProgram).RemoteProgramMode = options.RemoteProgramMode;
        ConfigureCredentials(client, nonScriptable, endpoint);
    }

    /// <summary>
    /// Sets the local resources of the next connection, as the "Local Resources" tab of VMConnect.exe does.
    /// Only an enhanced session can give resources to the guest. A basic session uses only the Windows key setting.
    /// An older control that does not have a property skips that property.
    /// </summary>
    /// <param name="client">The control, through IDispatch.</param>
    /// <param name="advanced">The advanced settings of the control, through IDispatch.</param>
    /// <param name="endpoint">The endpoint.</param>
    /// <param name="options">The session settings.</param>
    private static void ConfigureResources(dynamic client, dynamic advanced, RdpEndpoint endpoint, RdpSessionOptions options)
    {
        ConsoleResources resources = options.Resources ?? ConsoleResources.Default;
        bool redirect = endpoint.SupportsRemoteDesktopFeatures;
        advanced.RedirectClipboard = redirect && resources.Clipboard;
        advanced.RedirectPrinters = redirect && resources.Printers;
        advanced.RedirectSmartCards = redirect && resources.SmartCards;
        advanced.RedirectDrives = redirect && resources.Drives;
        TrySet(() => advanced.AudioCaptureRedirectionMode = redirect && resources.AudioRecording);
        TrySet(() => client.SecuredSettings2.KeyboardHookMode = (int)resources.WindowsKeys);
        if (redirect)
        {
            TrySet(() => client.SecuredSettings2.AudioRedirectionMode = (int)resources.Audio);
        }
    }

    /// <summary>
    /// Sets one optional property of the control. An error is ignored, because the session works without the property.
    /// </summary>
    /// <param name="set">The action that sets the property.</param>
    private static void TrySet(Action set)
    {
        try
        {
            set();
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException or ArgumentException)
        {
        }
    }

    /// <summary>
    /// Gives true when a session uses more than one client monitor.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <param name="options">The session settings.</param>
    /// <returns>True for more than one monitor.</returns>
    private static bool UsesMultimon(RdpEndpoint endpoint, RdpSessionOptions options)
        => options.Monitors is { IsMultiMonitor: true } && endpoint.SupportsRemoteDesktopFeatures;

    /// <summary>
    /// Sets the monitors and the full-screen mode of the next connection.
    /// </summary>
    /// <param name="client">The control, through IDispatch.</param>
    /// <param name="nonScriptable">The non-scriptable interface of the control.</param>
    /// <param name="extended">The extended settings of the control.</param>
    /// <param name="multimon">True to use more than one monitor.</param>
    /// <param name="options">The session settings.</param>
    private static void ConfigureMonitors(
        dynamic client,
        IMsRdpClientNonScriptable5 nonScriptable,
        IMsRdpExtendedSettings extended,
        bool multimon,
        RdpSessionOptions options)
    {
        nonScriptable.SetUseMultimon(multimon);
        if (multimon)
        {
            object selected = options.Monitors!.ToSelectedMonitorsText();
            extended.SetProperty("SelectedMonitors", ref selected);
        }

        client.FullScreen = options.StartFullScreen;
    }

    /// <summary>
    /// Sets the credentials. A remote Hyper-V host with explicit credentials uses them. A local host uses the
    /// current Windows account. A connection to the guest network address asks the user for guest credentials.
    /// </summary>
    /// <param name="client">The control, through IDispatch.</param>
    /// <param name="nonScriptable">The non-scriptable interface of the control.</param>
    /// <param name="endpoint">The endpoint.</param>
    private void ConfigureCredentials(dynamic client, IMsRdpClientNonScriptable5 nonScriptable, RdpEndpoint endpoint)
    {
        if (!endpoint.UsesHostCredentials || _connection.IsLocal || string.IsNullOrEmpty(_connection.UserName))
        {
            nonScriptable.SetPromptForCredentials(!endpoint.UsesHostCredentials);
            return;
        }

        string user = _connection.UserName;
        int slash = user.IndexOf('\\');
        if (slash > 0)
        {
            client.Domain = user[..slash];
            user = user[(slash + 1)..];
        }

        client.UserName = user;
        nonScriptable.SetPromptForCredentials(false);
        if (!string.IsNullOrEmpty(_connection.Password))
        {
            nonScriptable.SetClearTextPassword(_connection.Password);
        }
    }

    /// <summary>
    /// Reads the state of the control and raises the events. The control property Connected is
    /// 0 (no), 1 (yes) or 2 (connecting).
    /// </summary>
    private void Poll()
    {
        if (Control.Ocx is not { } ocx)
        {
            return;
        }

        try
        {
            dynamic client = ocx;
            int connected = (int)client.Connected;
            ConsoleState state = connected switch
            {
                1 => ConsoleState.Connected,
                2 => ConsoleState.Connecting,
                _ => ConsoleState.Disconnected,
            };

            if (state == ConsoleState.Disconnected)
            {
                _poll.Stop();
                int reason = (int)client.ExtendedDisconnectReason;
                if (reason != 0)
                {
                    ErrorText = $"Remote Desktop disconnect reason {reason}.";
                }
            }

            SetState(state);
            if (state == ConsoleState.Connected && !_wasConnected)
            {
                _wasConnected = true;
                Connected?.Invoke(this, EventArgs.Empty);
            }

            bool fullScreen = state == ConsoleState.Connected && (bool)client.FullScreen;
            if (_wasFullScreen && !fullScreen && state == ConsoleState.Connected)
            {
                _wasFullScreen = false;
                FullScreenExited?.Invoke(this, EventArgs.Empty);
            }
            else if (fullScreen)
            {
                _wasFullScreen = true;
            }
        }
        catch (COMException ex)
        {
            ErrorText = ex.Message;
            _poll.Stop();
            SetState(ConsoleState.Disconnected);
        }
    }

    /// <summary>
    /// Changes the state and raises <see cref="StateChanged"/>. The event also occurs for the same state,
    /// because <see cref="ErrorText"/> can change.
    /// </summary>
    /// <param name="state">The new state.</param>
    private void SetState(ConsoleState state)
    {
        _state = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
