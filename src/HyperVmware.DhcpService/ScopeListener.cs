using System.Net;
using System.Net.Sockets;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.DhcpService;

/// <summary>
/// Receives the DHCP messages of one network and sends the replies. The socket is bound to the address of the
/// host adapter, so that Windows gives it only the broadcasts of that network.
/// </summary>
internal sealed class ScopeListener : IAsyncDisposable
{
    /// <summary>The wait before the listener tries to open the socket again, for example when the adapter is not there yet.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    private readonly DhcpScopeConfig _config;
    private readonly DhcpHostOptions _options;
    private readonly ServiceLog _log;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    /// <summary>
    /// Makes a listener. Call <see cref="Start"/> to start it.
    /// </summary>
    /// <param name="config">The configuration of the network.</param>
    /// <param name="server">The server logic of the network.</param>
    /// <param name="options">The ports and the broadcast address.</param>
    /// <param name="log">The log.</param>
    public ScopeListener(DhcpScopeConfig config, DhcpScopeServer server, DhcpHostOptions options, ServiceLog log)
    {
        _config = config;
        Server = server;
        _options = options;
        _log = log;
    }

    /// <summary>The server logic of the network.</summary>
    public DhcpScopeServer Server { get; }

    /// <summary>The configuration of the network.</summary>
    public DhcpScopeConfig Config => _config;

    /// <summary>True when the socket is open and the listener receives messages.</summary>
    public bool IsListening { get; private set; }

    /// <summary>
    /// Starts the receive loop on a background task.
    /// </summary>
    public void Start() => _loop = Task.Run(() => RunAsync(_stop.Token));

    /// <summary>
    /// Stops the receive loop and closes the socket.
    /// </summary>
    /// <returns>A task that completes when the loop ended.</returns>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The normal end of the loop.
            }
        }

        _stop.Dispose();
    }

    /// <summary>
    /// Opens the socket, then receives and answers messages until the token stops. When the socket cannot open,
    /// the method tries again after <see cref="RetryDelay"/>.
    /// </summary>
    /// <param name="token">Stops the loop.</param>
    /// <returns>A task that completes when the token stops.</returns>
    private async Task RunAsync(CancellationToken token)
    {
        string name = $"\"{_config.SwitchName}\" ({_config.Server.AddressText})";
        while (!token.IsCancellationRequested)
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                socket.EnableBroadcast = true;
                socket.Bind(new IPEndPoint(ToIp(_config.Server.Address), _options.ServerPort));
            }
            catch (SocketException ex)
            {
                IsListening = false;
                _log.Write($"Cannot listen on {name}: {ex.Message}. The service tries again in {RetryDelay.TotalSeconds:0} seconds.");
                await Task.Delay(RetryDelay, token).ConfigureAwait(false);
                continue;
            }

            IsListening = true;
            _log.Write($"Listening on {name}.");
            await ReceiveAsync(socket, name, token).ConfigureAwait(false);
            IsListening = false;
        }
    }

    /// <summary>
    /// Receives and answers messages on an open socket.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="name">The network name for the log.</param>
    /// <param name="token">Stops the loop.</param>
    /// <returns>A task that completes when the token stops or the socket fails.</returns>
    private async Task ReceiveAsync(Socket socket, string name, CancellationToken token)
    {
        byte[] buffer = new byte[1500];
        EndPoint any = new IPEndPoint(IPAddress.Any, 0);
        while (!token.IsCancellationRequested)
        {
            int length;
            try
            {
                SocketReceiveFromResult received = await socket.ReceiveFromAsync(buffer, SocketFlags.None, any, token).ConfigureAwait(false);
                length = received.ReceivedBytes;
            }
            catch (SocketException ex)
            {
                // The adapter went away, for example when the switch was removed. Open the socket again.
                _log.Write($"The socket of {name} failed: {ex.Message}.");
                return;
            }

            DhcpReply? reply = Server.Handle(buffer.AsSpan(0, length));
            if (reply is null)
            {
                continue;
            }

            IPAddress destination = reply.Destination == DhcpScopeServer.LimitedBroadcast
                ? _options.BroadcastAddress
                : ToIp(reply.Destination);
            try
            {
                await socket.SendToAsync(reply.Payload, SocketFlags.None, new IPEndPoint(destination, _options.ClientPort), token).ConfigureAwait(false);
            }
            catch (SocketException ex)
            {
                _log.Write($"Cannot send a reply on {name}: {ex.Message}.");
            }
        }
    }

    /// <summary>
    /// Changes a 32-bit address to an <see cref="IPAddress"/>.
    /// </summary>
    /// <param name="address">The address in host byte order.</param>
    /// <returns>The address.</returns>
    internal static IPAddress ToIp(uint address) =>
        new([(byte)(address >> 24), (byte)(address >> 16), (byte)(address >> 8), (byte)address]);
}

/// <summary>
/// The ports and the broadcast address of the service. The tests change them, so that they can run without
/// administrator rights and on the loopback adapter.
/// </summary>
/// <param name="ServerPort">The server port. 67 for DHCP.</param>
/// <param name="ClientPort">The client port. 68 for DHCP.</param>
/// <param name="BroadcastAddress">The destination of a broadcast reply. 255.255.255.255 for DHCP.</param>
internal sealed record DhcpHostOptions(int ServerPort, int ClientPort, IPAddress BroadcastAddress)
{
    /// <summary>The DHCP ports and the limited broadcast address.</summary>
    public static DhcpHostOptions Default { get; } = new(67, 68, IPAddress.Broadcast);
}
