using System.Net;
using System.Net.Sockets;
using HyperVmware.Services;

namespace HyperVmware.Vnc;

/// <summary>
/// A VNC server for the console of one virtual machine. It listens on one TCP port and runs one
/// <see cref="RfbClientSession"/> for each client. All clients share one <see cref="VmFrameSource"/>.
/// </summary>
public sealed class VncServer : IDisposable
{
    private readonly IVmInputService _input;
    private readonly string _vmId;
    private readonly string _name;
    private readonly VncSettings _settings;
    private readonly VmFrameSource _frames;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<RfbClientSession> _sessions = new();
    private TcpListener? _listener;

    /// <summary>
    /// Makes a server. It does not listen until <see cref="Start"/> is called.
    /// </summary>
    /// <param name="service">The service that gives the display pictures.</param>
    /// <param name="input">The service that sends input.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="name">The desktop name for the clients.</param>
    /// <param name="settings">The port, the password and the listen address.</param>
    public VncServer(IHyperVService service, IVmInputService input, string vmId, string name, VncSettings settings)
    {
        _input = input;
        _vmId = vmId;
        _name = name;
        _settings = settings;
        _frames = new VmFrameSource(service, input, vmId);
    }

    /// <summary>Occurs when a client connects or disconnects. It can occur on any thread.</summary>
    public event EventHandler? ClientsChanged;

    /// <summary>The settings of this server.</summary>
    public VncSettings Settings => _settings;

    /// <summary>The number of connected clients.</summary>
    public int ClientCount
    {
        get
        {
            lock (_sessions)
            {
                return _sessions.Count;
            }
        }
    }

    /// <summary>
    /// Starts to listen. The accept loop runs in the background.
    /// </summary>
    /// <exception cref="SocketException">The port is in use or not permitted.</exception>
    public void Start()
    {
        IPAddress address = _settings.LocalOnly ? IPAddress.Loopback : IPAddress.Any;
        _listener = new TcpListener(address, _settings.Port);
        _listener.Start();
        _ = AcceptLoopAsync(_listener, _stop.Token);
    }

    /// <summary>
    /// Stops the server and disconnects all clients.
    /// </summary>
    public void Dispose()
    {
        _stop.Cancel();
        _listener?.Stop();
        _frames.Dispose();
    }

    /// <summary>
    /// Accepts clients until the server stops.
    /// </summary>
    /// <param name="listener">The listener.</param>
    /// <param name="ct">Token to stop the loop.</param>
    /// <returns>A task that completes when the loop ends.</returns>
    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            string? password = string.IsNullOrEmpty(_settings.Password) ? null : _settings.Password;
            var session = new RfbClientSession(client, _frames, _input, _vmId, _name, password);
            lock (_sessions)
            {
                _sessions.Add(session);
            }

            ClientsChanged?.Invoke(this, EventArgs.Empty);
            _ = RunSessionAsync(session, ct);
        }
    }

    /// <summary>
    /// Runs one session and removes it from the list when it ends.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="ct">Token to stop the session.</param>
    /// <returns>A task that completes when the session ends.</returns>
    private async Task RunSessionAsync(RfbClientSession session, CancellationToken ct)
    {
        try
        {
            await session.RunAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_sessions)
            {
                _sessions.Remove(session);
            }

            ClientsChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
