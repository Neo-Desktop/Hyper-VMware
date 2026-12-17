using System.Text;
using System.Text.Json;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Sharing.Tests;

/// <summary>
/// Tests for <see cref="GuestSession"/>. The tests write raw JSON lines, the same as the guest agents do.
/// </summary>
public sealed class GuestSessionTests : IDisposable
{
    private static readonly Guid VmId = Guid.Parse("6f1d3c1e-2b7a-4e43-9b53-0b8a7c1e5a11");
    private const string Hello = "{\"op\":\"hello\",\"version\":1,\"os\":\"linux\",\"osName\":\"Ubuntu 24.04\",\"user\":\"root\",\"dropFolder\":\"/home/u/Desktop\",\"agentVersion\":\"1.0\"}";

    private readonly TempFolder _folder = new();
    private readonly FakeBroker _broker;

    /// <summary>Makes the broker for each test.</summary>
    public GuestSessionTests()
    {
        _broker = new FakeBroker(VmId, _folder.Path);
    }

    /// <summary>Deletes the temporary folder.</summary>
    public void Dispose() => _folder.Dispose();

    /// <summary>Hello gives the host version and the VM name, and the broker gets the guest data.</summary>
    [Fact]
    public async Task Hello_ReturnsVersionAndRecordsGuest()
    {
        await using var guest = await StartAsync();
        JsonElement reply = await guest.RequestAsync(Hello);

        Assert.True(reply.GetProperty("ok").GetBoolean());
        Assert.Equal(GuestSession.ProtocolVersion, reply.GetProperty("version").GetInt32());
        Assert.Equal("Test VM", reply.GetProperty("vmName").GetString());
        Assert.Equal("/home/u/Desktop", _broker.Hello?.DropFolder);
        Assert.False(_broker.Hello!.IsWindows);
    }

    /// <summary>A request before hello is refused and the session ends.</summary>
    [Fact]
    public async Task RequestBeforeHello_IsRefused()
    {
        await using var guest = await StartAsync();
        JsonElement reply = await guest.RequestAsync("{\"op\":\"shares\"}");

        Assert.False(reply.GetProperty("ok").GetBoolean());
        await guest.Session;
    }

    /// <summary>A connection from an unknown virtual machine ends at once.</summary>
    [Fact]
    public async Task UnknownVm_EndsSession()
    {
        var (host, guest) = DuplexStream.CreatePair();
        await new GuestSession(Guid.NewGuid(), _broker).RunAsync(host);
        host.Dispose();
        guest.Dispose();
        Assert.Null(_broker.Hello);
    }

    /// <summary>Shares gives the grant of the broker. Null properties are not written.</summary>
    [Fact]
    public async Task Shares_ReturnsGrant()
    {
        _broker.Grant = new ShareGrant("HOST", "hvm_x", "secret", new[] { "172.20.0.1", "HOST" },
            new[] { new GrantedShare("Projects", "HVM-6f1d3c1e-Projects$", false) });
        await using var guest = await StartAsync();
        await guest.RequestAsync(Hello);
        JsonElement reply = await guest.RequestAsync("{\"op\":\"shares\"}");

        JsonElement shares = reply.GetProperty("shares");
        Assert.Equal("hvm_x", shares.GetProperty("account").GetString());
        Assert.Equal("HVM-6f1d3c1e-Projects$", shares.GetProperty("folders")[0].GetProperty("shareName").GetString());
        Assert.False(reply.TryGetProperty("error", out _));
    }

    /// <summary>A put sends ready, takes the bytes and writes the file. A second request still works.</summary>
    [Fact]
    public async Task Put_WritesFileAndKeepsSessionInStep()
    {
        byte[] data = Encoding.UTF8.GetBytes("hello from the guest\n{\"op\":\"not a message\"}\n");
        await using var guest = await StartAsync();
        await guest.RequestAsync(Hello);

        JsonElement ready = await guest.RequestAsync($"{{\"op\":\"put\",\"path\":\"docs/a.txt\",\"size\":{data.Length}}}");
        Assert.True(ready.GetProperty("ready").GetBoolean());
        await guest.Stream.WriteAsync(data);
        JsonElement done = await guest.ReadAsync();
        JsonElement ping = await guest.RequestAsync("{\"op\":\"ping\"}");

        string saved = done.GetProperty("savedPath").GetString()!;
        Assert.Equal(Path.Combine(_folder.Path, "docs", "a.txt"), saved);
        Assert.Equal(data, await File.ReadAllBytesAsync(saved));
        Assert.True(ping.GetProperty("ok").GetBoolean());
        Assert.Single(_broker.Received);
    }

    /// <summary>A put is refused without "ready" when copy to the host is off, so the guest does not send data.</summary>
    [Fact]
    public async Task Put_WhenDisabled_IsRefused()
    {
        _broker.Settings = VmSharingSettings.Default with { GuestToHostCopyEnabled = false };
        await using var guest = await StartAsync();
        await guest.RequestAsync(Hello);
        JsonElement reply = await guest.RequestAsync("{\"op\":\"put\",\"path\":\"a.txt\",\"size\":1}");

        Assert.False(reply.GetProperty("ok").GetBoolean());
        Assert.False(reply.TryGetProperty("ready", out _));
    }

    /// <summary>A put over the size limit, or with "..", is refused.</summary>
    [Theory]
    [InlineData("{\"op\":\"put\",\"path\":\"big.bin\",\"size\":2000000}")]
    [InlineData("{\"op\":\"put\",\"path\":\"../evil.txt\",\"size\":1}")]
    [InlineData("{\"op\":\"put\",\"path\":\"/etc/passwd\",\"size\":1}")]
    [InlineData("{\"op\":\"put\",\"path\":\"a.txt\"}")]
    public async Task Put_BadRequest_IsRefused(string request)
    {
        await using var guest = await StartAsync();
        await guest.RequestAsync(Hello);
        JsonElement reply = await guest.RequestAsync(request);

        Assert.False(reply.GetProperty("ok").GetBoolean());
        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
    }

    /// <summary>A guest that closes the connection during a put leaves no file.</summary>
    [Fact]
    public async Task Put_TruncatedData_RemovesPartialFile()
    {
        await using var guest = await StartAsync();
        await guest.RequestAsync(Hello);
        await guest.RequestAsync("{\"op\":\"put\",\"path\":\"a.txt\",\"size\":100}");
        await guest.Stream.WriteAsync(new byte[10]);
        guest.Stream.Dispose();

        await Assert.ThrowsAsync<EndOfStreamException>(() => guest.Session);
        Assert.Empty(Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories));
    }

    /// <summary>A line that is not JSON ends the session with an error.</summary>
    [Fact]
    public async Task InvalidJson_Throws()
    {
        await using var guest = await StartAsync();
        await guest.Stream.WriteAsync(Encoding.UTF8.GetBytes("not json\n"));
        await Assert.ThrowsAsync<InvalidDataException>(() => guest.Session);
    }

    /// <summary>Starts a session and gives the guest end.</summary>
    /// <returns>The guest end.</returns>
    private Task<GuestEnd> StartAsync()
    {
        var (host, guest) = DuplexStream.CreatePair();
        Task session = Task.Run(async () =>
        {
            try
            {
                await new GuestSession(VmId, _broker).RunAsync(host);
            }
            finally
            {
                host.Dispose();
            }
        });
        return Task.FromResult(new GuestEnd(guest, session));
    }

    /// <summary>The guest end of a test connection.</summary>
    /// <param name="Stream">The stream.</param>
    /// <param name="Session">The host session task.</param>
    private sealed record GuestEnd(DuplexStream Stream, Task Session) : IAsyncDisposable
    {
        private readonly StreamReader _reader = new(Stream, Encoding.UTF8, false, 1, leaveOpen: true);

        /// <summary>Sends a line and reads the response.</summary>
        /// <param name="line">The JSON line.</param>
        /// <returns>The response.</returns>
        public async Task<JsonElement> RequestAsync(string line)
        {
            await Stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
            await Stream.FlushAsync();
            return await ReadAsync();
        }

        /// <summary>Reads one response line.</summary>
        /// <returns>The response.</returns>
        public async Task<JsonElement> ReadAsync()
        {
            string line = await _reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) ?? throw new EndOfStreamException();
            return JsonDocument.Parse(line).RootElement.Clone();
        }

        /// <summary>Closes the guest end and waits for the session.</summary>
        /// <returns>A task.</returns>
        public async ValueTask DisposeAsync()
        {
            Stream.Dispose();
            try
            {
                await Session.WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ObjectDisposedException)
            {
                // A test that ends the session with an error checks that error itself.
            }
        }
    }
}
