namespace HyperVmware.Sharing.Protocol;

/// <summary>
/// The host functions that a guest session uses. The application gives the implementation.
/// </summary>
/// <remarks>The session calls these members on a background thread.</remarks>
public interface IGuestBroker
{
    /// <summary>
    /// Gives the name of a virtual machine of the host.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID from the socket address.</param>
    /// <returns>The name, or null when the host has no such virtual machine. The session then stops.</returns>
    string? GetVmName(Guid vmId);

    /// <summary>
    /// Gets the sharing settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings.</returns>
    VmSharingSettings GetSettings(Guid vmId);

    /// <summary>
    /// Gives the shared folders and the credentials for a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The grant. <see cref="ShareGrant.None"/> when the virtual machine has no active shared folders.</returns>
    ShareGrant GetShareGrant(Guid vmId);

    /// <summary>
    /// Gives the host folder for the files that a virtual machine sends.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The full folder path.</returns>
    string GetReceiveFolder(Guid vmId);

    /// <summary>The largest file that a guest can send, in bytes.</summary>
    long MaxReceiveBytes { get; }

    /// <summary>
    /// Tells the application that a guest agent said hello.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="info">The guest data.</param>
    void OnAgentHello(Guid vmId, GuestAgentInfo info);

    /// <summary>
    /// Tells the application that a file came from a guest.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="hostPath">The path of the file on the host.</param>
    /// <param name="size">The file size in bytes.</param>
    void OnFileReceived(Guid vmId, string hostPath, long size);
}

/// <summary>
/// Runs the host side of one guest agent connection.
/// </summary>
/// <remarks>
/// <para>The protocol is a list of requests and responses. Each one is a line of JSON. After a "put"
/// request and a "ready" response, the guest sends the file data, and the host sends one more response.</para>
/// <para>The host knows the virtual machine from the socket address. Hyper-V sets that address, so a guest
/// cannot act as a different virtual machine. The guest must send "hello" first.</para>
/// </remarks>
public sealed class GuestSession
{
    /// <summary>The protocol version of this host.</summary>
    public const int ProtocolVersion = 1;

    /// <summary>The longest time between two requests. After it, the host closes the connection.</summary>
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(5);

    private readonly Guid _vmId;
    private readonly IGuestBroker _broker;
    private ReceivedFileWriter? _writer;
    private bool _helloDone;

    /// <summary>
    /// Makes a session for one connection.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID from the socket address.</param>
    /// <param name="broker">The host functions.</param>
    public GuestSession(Guid vmId, IGuestBroker broker)
    {
        _vmId = vmId;
        _broker = broker;
    }

    /// <summary>
    /// Runs the session until the guest closes the connection, a protocol error occurs, or the token is cancelled.
    /// </summary>
    /// <param name="stream">The connected stream.</param>
    /// <param name="cancellationToken">Token to stop the session.</param>
    /// <returns>A task that completes when the session ends.</returns>
    /// <exception cref="InvalidDataException">The guest sent data that is not correct.</exception>
    /// <exception cref="IOException">The connection failed.</exception>
    public async Task RunAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        string? vmName = _broker.GetVmName(_vmId);
        if (vmName is null)
        {
            return;
        }

        await using var frames = new FrameStream(stream, leaveOpen: true);
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        while (true)
        {
            idle.CancelAfter(IdleTimeout);
            AgentRequest? request = await frames.ReadMessageAsync(AgentJsonContext.Default.AgentRequest, idle.Token).ConfigureAwait(false);
            if (request is null)
            {
                return;
            }

            if (!_helloDone && request.Op != AgentOps.Hello)
            {
                await SendAsync(frames, AgentResponse.Fail("Send \"hello\" first."), idle.Token).ConfigureAwait(false);
                return;
            }

            AgentResponse response = request.Op switch
            {
                AgentOps.Hello => Hello(request, vmName),
                AgentOps.Shares => new AgentResponse { Ok = true, Shares = _broker.GetShareGrant(_vmId) },
                AgentOps.Ping => new AgentResponse { Ok = true },
                AgentOps.Put => await PutAsync(frames, request, idle.Token).ConfigureAwait(false),
                _ => AgentResponse.Fail($"The operation \"{request.Op}\" is not known."),
            };

            await SendAsync(frames, response, idle.Token).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Handles "hello": keeps the guest data and gives the host options.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="vmName">The virtual machine name.</param>
    /// <returns>The response.</returns>
    private AgentResponse Hello(AgentRequest request, string vmName)
    {
        if (request.Version is not { } version || version < 1)
        {
            return AgentResponse.Fail("The agent protocol version is not supported.");
        }

        _helloDone = true;
        var info = new GuestAgentInfo(request.Os ?? "unknown", request.OsName, request.User, request.DropFolder, request.AgentVersion);
        _broker.OnAgentHello(_vmId, info);
        return new AgentResponse
        {
            Ok = true,
            Version = ProtocolVersion,
            VmName = vmName,
            GuestToHost = _broker.GetSettings(_vmId).GuestToHostCopyEnabled,
        };
    }

    /// <summary>
    /// Handles "put": checks the request, sends "ready", receives the data and gives the final response.
    /// When the request is refused, the guest does not send the data.
    /// </summary>
    /// <param name="frames">The protocol stream.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Token to stop the transfer.</param>
    /// <returns>The final response.</returns>
    private async Task<AgentResponse> PutAsync(FrameStream frames, AgentRequest request, CancellationToken cancellationToken)
    {
        if (!_broker.GetSettings(_vmId).GuestToHostCopyEnabled)
        {
            return AgentResponse.Fail("File copy from this guest to the host is off in the virtual machine settings.");
        }

        if (request.Size is not { } size || size < 0)
        {
            return AgentResponse.Fail("The file size is missing.");
        }

        if (size > _broker.MaxReceiveBytes)
        {
            return AgentResponse.Fail($"The file is larger than the limit of {_broker.MaxReceiveBytes} bytes.");
        }

        _writer ??= new ReceivedFileWriter(_broker.GetReceiveFolder(_vmId));
        string target;
        try
        {
            target = _writer.ResolvePath(request.Path);
        }
        catch (InvalidDataException ex)
        {
            return AgentResponse.Fail(ex.Message);
        }

        await SendAsync(frames, new AgentResponse { Ok = true, Ready = true }, cancellationToken).ConfigureAwait(false);

        // After "ready", the data comes. When the write fails, the rest of the data is not read, so the
        // stream is out of step. The exception then ends the session, and the guest sees a closed connection.
        string saved = await _writer.ReceiveAsync(frames, target, size, cancellationToken).ConfigureAwait(false);
        _broker.OnFileReceived(_vmId, saved, size);
        return new AgentResponse { Ok = true, SavedPath = saved };
    }

    /// <summary>Sends one response.</summary>
    /// <param name="frames">The protocol stream.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">Token to stop the write.</param>
    /// <returns>A task that completes when the response is sent.</returns>
    private static ValueTask SendAsync(FrameStream frames, AgentResponse response, CancellationToken cancellationToken) =>
        frames.WriteMessageAsync(response, AgentJsonContext.Default.AgentResponse, cancellationToken);
}
