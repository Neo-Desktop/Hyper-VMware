using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Forms.Integration;
using HyperVmware.Displays;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// A live console that uses the Hyper-V Virtual Machine Connection protocol: Remote Desktop to
/// port 2179 of the host, with the virtual machine GUID as the pre-connection blob (PCB).
/// This is the same protocol as VMConnect.exe. The console has full keyboard and mouse input.
/// </summary>
/// <remarks>
/// The tab uses a basic session, which works with each guest. Full screen on more than one monitor uses an
/// enhanced session, because only the Remote Desktop server of the guest can show more than one monitor.
/// When the user leaves that full-screen mode, the console goes back to a basic session.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class RdpVmConsole : VmConsoleBase
{
    /// <summary>The TCP port of the Hyper-V Virtual Machine Management service console.</summary>
    public const int ConsolePort = RdpEndpoint.VmConnectPort;

    private const string MultiMonitorFailedText =
        "Full screen on more than one monitor needs an enhanced session. Make sure that the guest supports enhanced sessions and that a user can sign in.";

    private readonly HostConnection _connection;
    private readonly RdpClientDriver _driver;
    private readonly WindowsFormsHost _host;
    private string? _notice;
    private int _monitorCount = 1;
    private bool _switching;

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
        _driver.Control.AllowDrop = true;
        _driver.Control.DragEnter += OnDragEnter;
        _driver.Control.DragDrop += OnDragDrop;
        _host = new WindowsFormsHost { Child = _driver.Control };
        _host.Loaded += (_, _) => _driver.TryConnectPending();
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
    public override string KindText => IsMultiMonitorSession
        ? $"enhanced session, {_monitorCount} monitors"
        : "Virtual Machine Connection";

    /// <summary>True while the console shows an enhanced session on more than one monitor.</summary>
    public bool IsMultiMonitorSession => _driver.Endpoint.Kind == RdpSessionKind.Enhanced;

    /// <inheritdoc />
    public override void Connect()
    {
        _notice = null;
        ConnectBasic();
    }

    /// <inheritdoc />
    public override void Disconnect() => _driver.Disconnect();

    /// <inheritdoc />
    /// <remarks>
    /// The Remote Desktop control has its own full-screen mode with a connection bar.
    /// Use the restore button on the bar, or push Ctrl+Alt+Break, to go back.
    /// </remarks>
    protected override void EnterFullScreen() => _driver.EnterFullScreen(FullScreenTitle);

    /// <inheritdoc />
    /// <remarks>
    /// The console connects again with an enhanced session in full screen. The Remote Desktop property
    /// "SelectedMonitors" gives the monitors of the layout to the guest.
    /// </remarks>
    protected override void EnterMultiMonitorFullScreen(MonitorLayout layout, IReadOnlyList<HostMonitor> monitors)
    {
        _notice = null;
        _monitorCount = monitors.Count;
        if (_driver.Control.Ocx is { } ocx)
        {
            ((dynamic)ocx).FullScreenTitle = FullScreenTitle;
        }

        Reconnect(
            RdpEndpoint.VmConnect(_connection, VmId, enhanced: true),
            new RdpSessionOptions(Stretch, layout, StartFullScreen: true));
    }

    /// <inheritdoc />
    protected override void SendCtrlAltDel() => _driver.SendCtrlAltDel();

    /// <inheritdoc />
    protected override void ApplyStretch(bool stretch) => _driver.SetSmartSizing(stretch);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _host.Child = null;
            _driver.Dispose();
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
    /// Connects a basic session in the tab, on one monitor.
    /// </summary>
    private void ConnectBasic()
        => Reconnect(RdpEndpoint.VmConnect(_connection, VmId, enhanced: false), new RdpSessionOptions(Stretch));

    /// <summary>
    /// Stops the current session and starts a new session with other settings. The state events of the
    /// disconnect are ignored, so that the console does not show a short "Disconnected" state.
    /// </summary>
    /// <param name="endpoint">The endpoint of the new session.</param>
    /// <param name="options">The settings of the new session.</param>
    private void Reconnect(RdpEndpoint endpoint, RdpSessionOptions options)
    {
        _switching = true;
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
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>
    /// Copies the state of the driver to the console. When an enhanced session fails, the console goes back to
    /// a basic session and keeps a notice for the status text.
    /// </summary>
    private void OnDriverStateChanged()
    {
        if (_switching)
        {
            return;
        }

        if (IsMultiMonitorSession && _driver.State == ConsoleState.Disconnected)
        {
            _notice = _driver.ErrorText is null ? null : MultiMonitorFailedText;
            string? notice = _notice;
            ConnectBasic();
            _notice = notice;
            return;
        }

        State = _driver.State;
        ErrorText = _driver.ErrorText ?? _notice;
    }

    /// <summary>
    /// Goes back to a basic session in the tab when the user leaves the full screen on more than one monitor.
    /// </summary>
    private void OnFullScreenExited()
    {
        if (IsMultiMonitorSession)
        {
            ConnectBasic();
        }
    }
}
