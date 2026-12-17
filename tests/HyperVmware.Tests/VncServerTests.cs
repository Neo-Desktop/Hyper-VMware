using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using HyperVmware.Services;
using HyperVmware.Vnc;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// End-to-end tests: a real <see cref="VncServer"/> on the loopback address with the demo services,
/// and a minimal RFB 3.8 client.
/// </summary>
public class VncServerTests
{
    private const string Password = "secret";
    private const string VmId = "6B0E3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Connects, authenticates and gets a full Raw frame of the demo display.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task RawFrameAfterAuthentication()
    {
        using var server = StartServer(out int port);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        NetworkStream stream = client.GetStream();
        using var cts = new CancellationTokenSource(Timeout);

        (int width, int height) = await HandshakeAsync(stream, Password, cts.Token);
        Assert.Equal(1024, width);
        Assert.Equal(768, height);

        await SendEncodingsAsync(stream, new[] { 0 }, cts.Token);
        await RequestFullAsync(stream, width, height, cts.Token);

        (int x, int y, int w, int h, int encoding) = await ReadSingleRectHeaderAsync(stream, cts.Token);
        Assert.Equal((0, 0, width, height, 0), (x, y, w, h, encoding));
        byte[] pixels = new byte[w * h * 4];
        await stream.ReadExactlyAsync(pixels, cts.Token);
        Assert.Contains(pixels, b => b != 0);
    }

    /// <summary>
    /// Gets a full frame with the Zlib encoding and checks that it inflates to the full size.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ZlibFrameInflatesToFullSize()
    {
        using var server = StartServer(out int port);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        NetworkStream stream = client.GetStream();
        using var cts = new CancellationTokenSource(Timeout);

        (int width, int height) = await HandshakeAsync(stream, Password, cts.Token);
        await SendEncodingsAsync(stream, new[] { 6, 0 }, cts.Token);
        await RequestFullAsync(stream, width, height, cts.Token);

        (_, _, int w, int h, int encoding) = await ReadSingleRectHeaderAsync(stream, cts.Token);
        Assert.Equal(6, encoding);
        byte[] lengthBytes = new byte[4];
        await stream.ReadExactlyAsync(lengthBytes, cts.Token);
        byte[] compressed = new byte[BinaryPrimitives.ReadUInt32BigEndian(lengthBytes)];
        await stream.ReadExactlyAsync(compressed, cts.Token);

        using var inflater = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
        byte[] pixels = new byte[w * h * 4];
        inflater.ReadExactly(pixels);
        Assert.Contains(pixels, b => b != 0);
    }

    /// <summary>
    /// Checks that a wrong password gets the failure result and a reason.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task WrongPasswordIsRejected()
    {
        using var server = StartServer(out int port);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        NetworkStream stream = client.GetStream();
        using var cts = new CancellationTokenSource(Timeout);

        await Assert.ThrowsAsync<InvalidOperationException>(() => HandshakeAsync(stream, "wrong", cts.Token));
    }

    /// <summary>
    /// Starts a server on a free loopback port with the demo services.
    /// </summary>
    /// <param name="port">The port that the server listens on.</param>
    /// <returns>The server.</returns>
    private static VncServer StartServer(out int port)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var server = new VncServer(new DemoHyperVService(), new DemoVmInputService(), VmId, "Test VM",
            new VncSettings(true, port, Password, LocalOnly: true));
        server.Start();
        return server;
    }

    /// <summary>
    /// Does the RFB 3.8 handshake with VNC authentication and reads ServerInit.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <param name="password">The password to use.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>The framebuffer width and height.</returns>
    /// <exception cref="InvalidOperationException">The server refused the password.</exception>
    private static async Task<(int Width, int Height)> HandshakeAsync(NetworkStream stream, string password, CancellationToken ct)
    {
        byte[] version = new byte[12];
        await stream.ReadExactlyAsync(version, ct);
        Assert.Equal("RFB 003.008\n", Encoding.ASCII.GetString(version));
        await stream.WriteAsync(Encoding.ASCII.GetBytes("RFB 003.008\n"), ct);

        byte[] types = new byte[2];
        await stream.ReadExactlyAsync(types, ct);
        Assert.Equal(new byte[] { 1, 2 }, types);
        await stream.WriteAsync(new byte[] { 2 }, ct);

        byte[] challenge = new byte[16];
        await stream.ReadExactlyAsync(challenge, ct);
        await stream.WriteAsync(VncAuth.ExpectedResponse(password, challenge), ct);

        byte[] result = new byte[4];
        await stream.ReadExactlyAsync(result, ct);
        if (BinaryPrimitives.ReadUInt32BigEndian(result) != 0)
        {
            throw new InvalidOperationException("Authentication failed.");
        }

        await stream.WriteAsync(new byte[] { 1 }, ct);
        byte[] init = new byte[24];
        await stream.ReadExactlyAsync(init, ct);
        byte[] name = new byte[BinaryPrimitives.ReadUInt32BigEndian(init.AsSpan(20))];
        await stream.ReadExactlyAsync(name, ct);
        Assert.Equal("Test VM", Encoding.UTF8.GetString(name));
        return (BinaryPrimitives.ReadUInt16BigEndian(init), BinaryPrimitives.ReadUInt16BigEndian(init.AsSpan(2)));
    }

    /// <summary>
    /// Sends a SetEncodings message.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <param name="encodings">The encodings, in order of preference.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    private static async Task SendEncodingsAsync(NetworkStream stream, int[] encodings, CancellationToken ct)
    {
        byte[] message = new byte[4 + encodings.Length * 4];
        message[0] = 2;
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), (ushort)encodings.Length);
        for (int i = 0; i < encodings.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(4 + i * 4), encodings[i]);
        }

        await stream.WriteAsync(message, ct);
    }

    /// <summary>
    /// Sends a non-incremental FramebufferUpdateRequest for the whole framebuffer.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <param name="width">The framebuffer width.</param>
    /// <param name="height">The framebuffer height.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>A task that completes when the message is sent.</returns>
    private static async Task RequestFullAsync(NetworkStream stream, int width, int height, CancellationToken ct)
    {
        byte[] message = new byte[10];
        message[0] = 3;
        message[1] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(6), (ushort)width);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(8), (ushort)height);
        await stream.WriteAsync(message, ct);
    }

    /// <summary>
    /// Reads a FramebufferUpdate header with one rectangle, and the rectangle header.
    /// </summary>
    /// <param name="stream">The connection.</param>
    /// <param name="ct">Token to stop the operation.</param>
    /// <returns>The rectangle position, size and encoding.</returns>
    private static async Task<(int X, int Y, int W, int H, int Encoding)> ReadSingleRectHeaderAsync(NetworkStream stream, CancellationToken ct)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, ct);
        Assert.Equal(0, header[0]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2)));

        byte[] rect = new byte[12];
        await stream.ReadExactlyAsync(rect, ct);
        return (
            BinaryPrimitives.ReadUInt16BigEndian(rect),
            BinaryPrimitives.ReadUInt16BigEndian(rect.AsSpan(2)),
            BinaryPrimitives.ReadUInt16BigEndian(rect.AsSpan(4)),
            BinaryPrimitives.ReadUInt16BigEndian(rect.AsSpan(6)),
            BinaryPrimitives.ReadInt32BigEndian(rect.AsSpan(8)));
    }
}
