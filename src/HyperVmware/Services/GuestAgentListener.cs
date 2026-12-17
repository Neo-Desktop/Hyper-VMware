using System.IO;
using System.Net.Sockets;
using System.Runtime.Versioning;
using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Services;

/// <summary>
/// Accepts the Hyper-V socket connections of the guest agents and runs a <see cref="GuestSession"/> for each one.
/// The listener works only for virtual machines on this computer, because Hyper-V sockets do not leave the host.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GuestAgentListener : IDisposable
{
    /// <summary>The most connections at the same time. More connections wait in the backlog.</summary>
    private const int MaxSessions = 64;

    private readonly IGuestBroker _broker;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _sessions = new(MaxSessions);
    private Socket? _socket;

    /// <summary>
    /// Makes a listener. Call <see cref="Start"/> to accept connections.
    /// </summary>
    /// <param name="broker">The host functions for the sessions.</param>
    public GuestAgentListener(IGuestBroker broker)
    {
        _broker = broker;
    }

    /// <summary>The reason why the listener does not run, or null when it runs.</summary>
    public string? Problem { get; private set; } = "The guest agent listener did not start.";

    /// <summary>
    /// Opens the Hyper-V socket and starts to accept connections. A failure is kept in <see cref="Problem"/>.
    /// </summary>
    /// <returns>True when the listener runs.</returns>
    public bool Start()
    {
        if (_socket is not null)
        {
            return true;
        }

        try
        {
            var socket = new Socket(HvSocket.AddressFamilyHyperV, SocketType.Stream, HvSocket.ProtocolRaw);
            socket.Bind(new HvSocketEndPoint(HvSocket.WildcardVmId, HvSocket.ServiceId));
            socket.Listen(MaxSessions);
            _socket = socket;
        }
        catch (SocketException ex)
        {
            Problem = $"Hyper-V sockets are not available ({ex.Message}). Drag and drop to the host and shared folders in the guest need Windows 10, Windows Server 2016 or later.";
            return false;
        }

        Problem = ShareProvisioner.IsAgentServiceRegistered
            ? null
            : "The guest agent service is not registered on this host. Turn on shared folders once (this needs administrator rights) to register it.";
        _ = AcceptLoopAsync(_socket, _stop.Token);
        return true;
    }

    /// <summary>
    /// Accepts connections until the listener stops.
    /// </summary>
    /// <param name="socket">The listening socket.</param>
    /// <param name="cancellationToken">Token that stops the loop.</param>
    /// <returns>A task that completes when the loop stops.</returns>
    private async Task AcceptLoopAsync(Socket socket, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Socket client;
            try
            {
                await _sessions.WaitAsync(cancellationToken).ConfigureAwait(false);
                client = await socket.AcceptAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                _sessions.Release();
                continue;
            }

            _ = RunSessionAsync(client, cancellationToken);
        }
    }

    /// <summary>
    /// Runs one session and closes the connection at the end. Errors end only this session.
    /// </summary>
    /// <param name="client">The accepted socket.</param>
    /// <param name="cancellationToken">Token that stops the session.</param>
    /// <returns>A task that completes when the session ends.</returns>
    private async Task RunSessionAsync(Socket client, CancellationToken cancellationToken)
    {
        try
        {
            if (client.RemoteEndPoint is not HvSocketEndPoint remote)
            {
                return;
            }

            await using var stream = new NetworkStream(client, ownsSocket: false);
            await new GuestSession(remote.VmId, _broker).RunAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or SocketException
            or OperationCanceledException or UnauthorizedAccessException)
        {
            // The guest sent bad data, closed the connection, or the host cannot write a file. The next connection starts clean.
        }
        finally
        {
            client.Dispose();
            _sessions.Release();
        }
    }

    /// <summary>Stops the listener and all sessions.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        _socket?.Dispose();
        _stop.Dispose();
    }
}
