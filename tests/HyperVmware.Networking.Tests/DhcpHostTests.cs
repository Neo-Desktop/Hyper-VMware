using System.Net;
using System.Net.Sockets;
using HyperVmware.DhcpService;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using Xunit;
using static HyperVmware.Tests.DhcpTestPackets;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the DHCP service host with real sockets on the loopback adapter. The tests use free high ports, so
/// they run without administrator rights.
/// </summary>
public sealed class DhcpHostTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hvm-dhcp-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Makes sure that the service answers a DISCOVER on the configured address, stops the network when the
    /// configuration no longer has it, and saves the leases.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Host_AnswersAndFollowsTheConfiguration()
    {
        Directory.CreateDirectory(_folder);
        Ipv4Subnet.TryParseCidr("127.0.0.1/8", out Ipv4Subnet server);
        Ipv4Subnet.TryParseAddress("127.0.0.10", out uint start);
        var scope = new DhcpScopeConfig("SW-1", "Loopback", server, new DhcpScopeSettings { RangeStart = start, RangeEnd = start + 10 });
        WriteConfig(new DhcpServiceConfig().WithScope("SW-1", scope));

        int serverPort = FreePort();
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int clientPort = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
        var options = new DhcpHostOptions(serverPort, clientPort, IPAddress.Loopback);

        await using (var host = new DhcpHost(_folder, options, new ServiceLog(null)))
        {
            await host.StartAsync();
            ScopeListener listener = host.Listeners["SW-1"];
            await WaitUntil(() => listener.IsListening);

            byte[] discover = Client(DhcpMessageType.Discover, 0x00155D010203);
            await client.SendAsync(discover, new IPEndPoint(IPAddress.Loopback, serverPort), TestContext.Current.CancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            UdpReceiveResult reply = await client.ReceiveAsync(timeout.Token);
            Assert.Equal(DhcpMessageType.Offer, TypeOf(reply.Buffer));
            Assert.Equal(start, YourAddress(reply.Buffer));

            WriteConfig(new DhcpServiceConfig());
            await host.ReloadAsync();
            Assert.Empty(host.Listeners);
        }

        string leases = await File.ReadAllTextAsync(Path.Combine(_folder, DhcpServiceConfig.LeasesFileName), TestContext.Current.CancellationToken);
        Assert.Empty(DhcpLeaseFile.FromJson(leases).Scopes);
    }

    /// <summary>
    /// Makes sure that a configuration with problems does not start a listener.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Host_IgnoresScopesWithProblems()
    {
        Directory.CreateDirectory(_folder);
        Ipv4Subnet.TryParseCidr("127.0.0.1/8", out Ipv4Subnet server);
        var bad = new DhcpScopeConfig("SW-2", "Bad", server, new DhcpScopeSettings { RangeStart = server.Address, RangeEnd = server.Address + 5 });
        WriteConfig(new DhcpServiceConfig().WithScope("SW-2", bad));

        await using var host = new DhcpHost(_folder, new DhcpHostOptions(FreePort(), FreePort(), IPAddress.Loopback), new ServiceLog(_folder));
        await host.StartAsync();
        Assert.Empty(host.Listeners);
        Assert.Contains("host address", await File.ReadAllTextAsync(Path.Combine(_folder, ServiceLog.FileName), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    /// <summary>
    /// Removes the temporary folder.
    /// </summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A file is still open. The temporary folder is not important.
        }
    }

    /// <summary>
    /// Gives a UDP port that is free now.
    /// </summary>
    /// <returns>The port.</returns>
    private static int FreePort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    /// <summary>
    /// Waits up to 5 seconds for a condition.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <returns>A task that completes when the condition is true.</returns>
    private static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    /// <summary>
    /// Writes the configuration file.
    /// </summary>
    /// <param name="config">The configuration.</param>
    private void WriteConfig(DhcpServiceConfig config) =>
        File.WriteAllText(Path.Combine(_folder, DhcpServiceConfig.ConfigFileName), config.ToJson());
}
