using System.Runtime.Versioning;
using HyperVmware.Displays;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Consoles;

/// <summary>
/// A Unity mode session: a RemoteApp (RAIL) session to the guest. The guest programs show on the host
/// desktop as separate windows, without the guest desktop. The Remote Desktop control makes those windows itself.
/// </summary>
/// <remarks>
/// The session uses an enhanced Virtual Machine Connection session, so it does not need a network
/// connection to the guest. The guest must permit RemoteApp programs that are not in its allow list.
/// The Guest Additions script <c>windows\enable-unity.ps1</c> sets this permission.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SeamlessSession : ObservableObject, IDisposable
{
    private readonly RdpClientDriver _driver;
    private SeamlessProgram? _firstProgram;
    private ConsoleState _state;
    private string? _errorText;
    private bool _wasConnected;
    private bool _active;
    private bool _disposed;

    /// <summary>
    /// Makes the session. It does not connect.
    /// </summary>
    /// <param name="connection">The Hyper-V host and its credentials.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    public SeamlessSession(HostConnection connection, string vmId, string vmName)
    {
        VmId = vmId;
        VmName = vmName;
        _driver = new RdpClientDriver(connection, RdpEndpoint.VmConnect(connection, vmId, enhanced: true))
        {
            Options = new RdpSessionOptions(SmartSizing: false, RemoteProgramMode: true),
        };
        _driver.StateChanged += (_, _) => OnDriverStateChanged();
        _driver.Connected += (_, _) => OnConnected();
    }

    /// <summary>
    /// Occurs once for each <see cref="Start"/>: when the session ends after it was connected, when it cannot
    /// connect, or when <see cref="Stop"/> is called.
    /// </summary>
    public event EventHandler? Ended;

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine display name.</summary>
    public string VmName { get; }

    /// <summary>
    /// The Windows Forms control that holds the Remote Desktop control. It must be in a window, because the
    /// ActiveX control exists only when it has a window handle. In RemoteApp mode it shows nothing.
    /// </summary>
    public System.Windows.Forms.Control Control => _driver.Control;

    /// <summary>
    /// The local resources that the session gives to the guest. Set them before <see cref="Start"/>.
    /// </summary>
    public ConsoleResources Resources
    {
        get => _driver.Options.Resources ?? ConsoleResources.Default;
        set => _driver.Options = _driver.Options with { Resources = value };
    }

    /// <summary>The connection state.</summary>
    public ConsoleState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsConnected));
            }
        }
    }

    /// <summary>True when the session is connected and can start programs.</summary>
    public bool IsConnected => _state == ConsoleState.Connected;

    /// <summary>The last error, or null.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    /// <summary>The status text for the Unity bar.</summary>
    public string StatusText => _state switch
    {
        ConsoleState.Connected => _errorText ?? "Unity",
        ConsoleState.Connecting => "Starting Unity...",
        _ => _errorText ?? "Unity ended",
    };

    /// <summary>
    /// Connects, then starts the first program. The method returns at once.
    /// </summary>
    /// <param name="firstProgram">The first program, usually <see cref="SeamlessProgram.Shell"/>.</param>
    public void Start(SeamlessProgram firstProgram)
    {
        _firstProgram = firstProgram;
        _wasConnected = false;
        _active = true;
        ErrorText = null;
        _driver.Connect();
    }

    /// <summary>
    /// Tries to start the pending connection again, after the control is in a window.
    /// </summary>
    public void TryConnectPending() => _driver.TryConnectPending();

    /// <summary>
    /// Starts one more program in the session.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <returns>True when the request is sent to the guest.</returns>
    public bool Launch(SeamlessProgram program)
    {
        string? error = _driver.StartRemoteProgram(program);
        ErrorText = error is null ? null : $"Cannot start {program.DisplayName}: {error}";
        return error is null;
    }

    /// <summary>
    /// Ends the session. The guest programs stay open in the disconnected guest session.
    /// </summary>
    public void Stop()
    {
        _driver.Disconnect();
        RaiseEnded();
    }

    /// <summary>
    /// Ends the session and releases the control.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _driver.Dispose();
    }

    /// <summary>
    /// Starts the first program when the session connects. A RemoteApp session ends after a time-out
    /// when no program starts.
    /// </summary>
    private void OnConnected()
    {
        _wasConnected = true;
        if (_firstProgram is { } program)
        {
            _firstProgram = null;
            Launch(program);
        }
    }

    /// <summary>
    /// Copies the state of the driver, and raises <see cref="Ended"/> when the session stops.
    /// </summary>
    private void OnDriverStateChanged()
    {
        State = _driver.State;
        if (_driver.ErrorText is { } error)
        {
            ErrorText = _wasConnected
                ? error
                : $"{error} Unity needs an enhanced session and a guest that permits RemoteApp programs.";
        }

        if (_driver.State == ConsoleState.Disconnected && (_wasConnected || _driver.ErrorText is not null))
        {
            RaiseEnded();
        }
    }

    /// <summary>
    /// Raises <see cref="Ended"/> once for each <see cref="Start"/>.
    /// </summary>
    private void RaiseEnded()
    {
        if (!_active)
        {
            return;
        }

        _active = false;
        _wasConnected = false;
        Ended?.Invoke(this, EventArgs.Empty);
    }
}
