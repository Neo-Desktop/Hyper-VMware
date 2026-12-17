using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// A live console that uses the Hyper-V Virtual Machine Connection protocol: Remote Desktop to
/// port 2179 of the host, with the virtual machine GUID as the pre-connection blob (PCB).
/// This is the same protocol as VMConnect.exe. The console has full keyboard and mouse input.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RdpVmConsole : VmConsoleBase
{
    /// <summary>The TCP port of the Hyper-V Virtual Machine Management service console.</summary>
    public const int ConsolePort = 2179;

    private const string AuthenticationServiceClass = "Microsoft Virtual Console Service";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly HostConnection _connection;
    private readonly RdpAxHost _ax;
    private readonly WindowsFormsHost _host;
    private readonly DispatcherTimer _poll;
    private bool _configured;
    private bool _connectPending;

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
        _ax = new RdpAxHost { Dock = System.Windows.Forms.DockStyle.Fill, AllowDrop = true };
        _ax.DragEnter += OnDragEnter;
        _ax.DragDrop += OnDragDrop;
        _host = new WindowsFormsHost { Child = _ax };
        _host.Loaded += (_, _) => TryConnectPending();

        _poll = new DispatcherTimer { Interval = PollInterval };
        _poll.Tick += (_, _) => PollState();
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
    public override string KindText => "Virtual Machine Connection";

    /// <inheritdoc />
    public override void Connect()
    {
        ErrorText = null;
        State = ConsoleState.Connecting;
        _connectPending = true;
        TryConnectPending();
    }

    /// <inheritdoc />
    public override void Disconnect()
    {
        _connectPending = false;
        _poll.Stop();
        try
        {
            if (_ax.Ocx is { } ocx)
            {
                dynamic client = ocx;
                if ((int)client.Connected != 0)
                {
                    client.Disconnect();
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }

        State = ConsoleState.Disconnected;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The Remote Desktop control has its own full-screen mode with a connection bar.
    /// Use the restore button on the bar, or push Ctrl+Alt+Break, to go back.
    /// </remarks>
    protected override void EnterFullScreen()
    {
        if (_ax.Ocx is not { } ocx)
        {
            return;
        }

        dynamic client = ocx;
        client.FullScreenTitle = $"{VmName} - Hyper-VMware";
        client.FullScreen = true;
    }

    /// <inheritdoc />
    /// <remarks>Sends the scan codes for Ctrl, Alt and Delete: down in that order, then up in the opposite order.</remarks>
    protected override void SendCtrlAltDel()
    {
        if (_ax.Ocx is not IMsRdpClientNonScriptable3 keys)
        {
            return;
        }

        const int Ctrl = 0x1D, Alt = 0x38, Delete = 0x53;
        const short Down = 0, Up = -1;
        _ax.Focus();
        keys.SendKeys(6, new[] { Down, Down, Down, Up, Up, Up }, new[] { Ctrl, Alt, Delete, Delete, Alt, Ctrl });
    }

    /// <inheritdoc />
    protected override void ApplyStretch(bool stretch)
    {
        if (_ax.Ocx is { } ocx)
        {
            ((dynamic)ocx).AdvancedSettings9.SmartSizing = stretch;
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        Disconnect();
        if (disposing)
        {
            _host.Child = null;
            _ax.Dispose();
            _host.Dispose();
        }
    }

    /// <summary>
    /// Shows the copy cursor when the user drags files from the host over the console.
    /// The WPF drop events do not reach a Windows Forms control, so the console handles the drop itself.
    /// </summary>
    /// <param name="sender">The ActiveX host.</param>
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
    /// <param name="sender">The ActiveX host.</param>
    /// <param name="e">The drop data.</param>
    private void OnDragDrop(object? sender, System.Windows.Forms.DragEventArgs e)
    {
        if (e.Data?.GetData(System.Windows.Forms.DataFormats.FileDrop) is string[] paths)
        {
            OnFilesDropped(paths);
        }
    }

    /// <summary>
    /// Starts a pending connection when the ActiveX control exists. The control exists only after
    /// the host element is in a window, so the first try can be too early. The Loaded event tries again.
    /// </summary>
    private void TryConnectPending()
    {
        if (!_connectPending || _ax.Ocx is not { } ocx)
        {
            return;
        }

        _connectPending = false;
        try
        {
            if (!_configured)
            {
                Configure(ocx);
                _configured = true;
            }

            ((dynamic)ocx).Connect();
            _poll.Start();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException)
        {
            ErrorText = ex.Message;
            State = ConsoleState.Disconnected;
        }
    }

    /// <summary>
    /// Sets the properties of the Remote Desktop control for the Hyper-V console.
    /// These are the same settings as VMConnect.exe uses.
    /// </summary>
    /// <param name="ocx">The ActiveX control object.</param>
    private void Configure(object ocx)
    {
        dynamic client = ocx;
        client.Server = _connection.IsLocal ? "localhost" : _connection.Host;
        client.ConnectingText = "Connecting to the virtual machine...";
        client.DisconnectedText = "Disconnected.";

        dynamic advanced = client.AdvancedSettings9;
        advanced.RDPPort = ConsolePort;
        advanced.PCB = VmId;
        advanced.AuthenticationServiceClass = AuthenticationServiceClass;
        advanced.AuthenticationLevel = 0;
        advanced.SmartSizing = Stretch;
        advanced.RelativeMouseMode = true;
        advanced.EnableAutoReconnect = true;
        advanced.ContainerHandledFullScreen = 0;
        advanced.DisplayConnectionBar = true;
        advanced.ConnectionBarShowRestoreButton = true;

        var security = (IMsRdpClientNonScriptable3)ocx;
        security.SetEnableCredSspSupport(true);
        security.SetNegotiateSecurityLayer(false);

        object disable = true;
        ((IMsRdpExtendedSettings)ocx).SetProperty("DisableCredentialsDelegation", ref disable);

        // A remote host with explicit credentials. A local connection uses the current Windows account.
        if (!_connection.IsLocal && !string.IsNullOrEmpty(_connection.UserName))
        {
            string user = _connection.UserName;
            int slash = user.IndexOf('\\');
            if (slash > 0)
            {
                client.Domain = user[..slash];
                user = user[(slash + 1)..];
            }

            client.UserName = user;
            security.SetPromptForCredentials(false);
            if (!string.IsNullOrEmpty(_connection.Password))
            {
                security.SetClearTextPassword(_connection.Password);
            }
        }
    }

    /// <summary>
    /// Reads the connection state of the control and updates <see cref="VmConsoleBase.State"/>.
    /// The control property Connected is 0 (no), 1 (yes) or 2 (connecting).
    /// </summary>
    private void PollState()
    {
        if (_ax.Ocx is not { } ocx)
        {
            return;
        }

        try
        {
            dynamic client = ocx;
            int connected = (int)client.Connected;
            State = connected switch
            {
                1 => ConsoleState.Connected,
                2 => ConsoleState.Connecting,
                _ => ConsoleState.Disconnected,
            };

            if (State == ConsoleState.Disconnected)
            {
                _poll.Stop();
                int reason = (int)client.ExtendedDisconnectReason;
                if (reason != 0)
                {
                    ErrorText = $"Remote Desktop disconnect reason {reason}.";
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            ErrorText = ex.Message;
            State = ConsoleState.Disconnected;
            _poll.Stop();
        }
    }
}
