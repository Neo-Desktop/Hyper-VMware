using System.Buffers.Binary;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using Xunit;
using static HyperVmware.Tests.DhcpTestPackets;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="DhcpScopeServer"/> and <see cref="DhcpPacket"/>: the DHCP exchanges of RFC 2131.
/// </summary>
public class DhcpServerTests
{
    private const ulong ClientMac = 0x00155D010203;
    private const ulong OtherMac = 0x00155D040506;

    private static readonly Ipv4Subnet Server = Subnet("192.168.100.1/24");

    /// <summary>
    /// Makes sure that DISCOVER, REQUEST and ACK give the first address of the range with the configured options.
    /// </summary>
    [Fact]
    public void DiscoverRequest_GivesLeaseWithOptions()
    {
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: true) with
        {
            DnsServers = [Address("1.1.1.1")],
            DomainName = "lab.local",
            Options = [new DhcpCustomOption(DhcpOptionCode.NtpServers, DhcpOptionFormat.Addresses, "192.168.100.1")],
        }, hostDns: [Address("8.8.8.8")]);

        DhcpReply offer = server.Handle(Client(DhcpMessageType.Discover, ClientMac))!;
        Assert.Equal(DhcpMessageType.Offer, TypeOf(offer.Payload));
        Assert.Equal(Address("192.168.100.128"), YourAddress(offer.Payload));
        Assert.Equal(DhcpScopeServer.LimitedBroadcast, offer.Destination);

        DhcpReply ack = server.Handle(Client(DhcpMessageType.Request, ClientMac, requested: YourAddress(offer.Payload), serverId: Server.Address))!;
        Assert.Equal(DhcpMessageType.Ack, TypeOf(ack.Payload));
        Dictionary<byte, byte[]> options = Options(ack.Payload);
        Assert.Equal(Bytes("255.255.255.0"), options[DhcpOptionCode.SubnetMask]);
        Assert.Equal(Bytes("192.168.100.1"), options[DhcpOptionCode.Router]);
        Assert.Equal(Bytes("1.1.1.1").Concat(Bytes("8.8.8.8")), options[DhcpOptionCode.DnsServers]);
        Assert.Equal("lab.local"u8.ToArray(), options[DhcpOptionCode.DomainName]);
        Assert.Equal(Bytes("192.168.100.1"), options[DhcpOptionCode.NtpServers]);
        Assert.Equal(1800u, BinaryPrimitives.ReadUInt32BigEndian(options[DhcpOptionCode.LeaseTime]));
        Assert.Equal(900u, BinaryPrimitives.ReadUInt32BigEndian(options[DhcpOptionCode.RenewalTime]));
        Assert.Equal(Bytes("192.168.100.1"), options[DhcpOptionCode.ServerIdentifier]);
        Assert.True(server.TakeChanged());
    }

    /// <summary>
    /// Makes sure that a client gets its reserved address and host name, and that other clients do not get it.
    /// </summary>
    [Fact]
    public void Reservation_IsGivenOnlyToItsClient()
    {
        uint reserved = Address("192.168.100.128");
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false) with
        {
            Reservations = [new DhcpReservation("00-15-5D-01-02-03", reserved, "build01")],
        });

        DhcpReply other = server.Handle(Client(DhcpMessageType.Discover, OtherMac))!;
        Assert.Equal(Address("192.168.100.129"), YourAddress(other.Payload));

        DhcpReply mine = server.Handle(Client(DhcpMessageType.Discover, ClientMac))!;
        Assert.Equal(reserved, YourAddress(mine.Payload));
        Assert.Equal("build01"u8.ToArray(), Options(mine.Payload)[DhcpOptionCode.HostName]);

        DhcpReply nak = server.Handle(Client(DhcpMessageType.Request, OtherMac, requested: reserved, serverId: Server.Address))!;
        Assert.Equal(DhcpMessageType.Nak, TypeOf(nak.Payload));
    }

    /// <summary>
    /// Makes sure that a request for an address in an other subnet gets a NAK, so that the client starts again.
    /// </summary>
    [Fact]
    public void InitReboot_OtherSubnet_GetsNak()
    {
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false));
        DhcpReply reply = server.Handle(Client(DhcpMessageType.Request, ClientMac, requested: Address("10.0.0.5")))!;
        Assert.Equal(DhcpMessageType.Nak, TypeOf(reply.Payload));
    }

    /// <summary>
    /// Makes sure that a renewal goes to the client address, and that a request for an other server is not answered.
    /// </summary>
    [Fact]
    public void Renewal_IsUnicast_AndOtherServerIsIgnored()
    {
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false));
        uint address = Lease(server, ClientMac);

        DhcpReply renew = server.Handle(Client(DhcpMessageType.Request, ClientMac, clientAddress: address))!;
        Assert.Equal(DhcpMessageType.Ack, TypeOf(renew.Payload));
        Assert.Equal(address, renew.Destination);

        server.Handle(Client(DhcpMessageType.Discover, OtherMac));
        Assert.Contains(server.Leases(), l => l.Address == Address("192.168.100.129"));
        Assert.Null(server.Handle(Client(DhcpMessageType.Request, OtherMac, requested: Address("192.168.100.129"), serverId: Address("192.168.100.254"))));
        Assert.DoesNotContain(server.Leases(), l => l.Address == Address("192.168.100.129"));
    }

    /// <summary>
    /// Makes sure that the lease time is the requested time, limited by the maximum.
    /// </summary>
    [Fact]
    public void LeaseTime_IsLimitedByMaximum()
    {
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false));
        server.Handle(Client(DhcpMessageType.Discover, ClientMac));
        DhcpReply ack = server.Handle(Client(DhcpMessageType.Request, ClientMac, requested: Address("192.168.100.128"), serverId: Server.Address, leaseSeconds: 999_999))!;
        Assert.Equal(7200u, BinaryPrimitives.ReadUInt32BigEndian(Options(ack.Payload)[DhcpOptionCode.LeaseTime]));
    }

    /// <summary>
    /// Makes sure that a released address goes to the next client, and that a declined address is blocked.
    /// </summary>
    [Fact]
    public void ReleaseAndDecline_ChangeThePool()
    {
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false) with
        {
            RangeStart = Address("192.168.100.10"),
            RangeEnd = Address("192.168.100.11"),
        });

        uint first = Lease(server, ClientMac);
        Assert.Null(server.Handle(Client(DhcpMessageType.Decline, ClientMac, requested: first)));
        uint second = Lease(server, OtherMac);
        Assert.NotEqual(first, second);

        Assert.Null(server.Handle(Client(DhcpMessageType.Discover, 0x00155D777777)));
        server.Handle(Client(DhcpMessageType.Release, OtherMac, clientAddress: second));
        Assert.Equal(second, Lease(server, 0x00155D777777));
    }

    /// <summary>
    /// Makes sure that a client that comes back gets the same address, also after its lease expired,
    /// and that an expired lease is reclaimed only when the range is full.
    /// </summary>
    [Fact]
    public void ExpiredLease_IsKeptUntilRangeIsFull()
    {
        var clock = new ManualClock();
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false) with
        {
            RangeStart = Address("192.168.100.10"),
            RangeEnd = Address("192.168.100.10"),
        }, clock: clock);

        uint address = Lease(server, ClientMac);
        clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(address, Lease(server, ClientMac));

        clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(address, Lease(server, OtherMac));
    }

    /// <summary>
    /// Makes sure that saved leases are restored and that an INFORM gets the options without an address.
    /// </summary>
    [Fact]
    public void RestoreAndInform_Work()
    {
        DhcpScopeServer first = Make(DhcpScopeSettings.DefaultFor(Server, isNat: true));
        uint address = Lease(first, ClientMac);

        DhcpScopeServer second = Make(DhcpScopeSettings.DefaultFor(Server, isNat: true));
        second.Restore(first.Leases());
        Assert.Equal(address, YourAddress(second.Handle(Client(DhcpMessageType.Discover, ClientMac))!.Payload));

        DhcpReply inform = second.Handle(Client(DhcpMessageType.Inform, OtherMac, clientAddress: Address("192.168.100.50")))!;
        Assert.Equal(0u, YourAddress(inform.Payload));
        Assert.False(Options(inform.Payload).ContainsKey(DhcpOptionCode.LeaseTime));
        Assert.True(Options(inform.Payload).ContainsKey(DhcpOptionCode.Router));
    }

    /// <summary>
    /// Makes sure that the parser refuses short, relayed and malformed messages.
    /// </summary>
    [Fact]
    public void Parser_RefusesBadMessages()
    {
        DhcpScopeServer server = Make(DhcpScopeSettings.DefaultFor(Server, isNat: false));
        Assert.Null(server.Handle(new byte[100]));
        Assert.Null(server.Handle(Client(DhcpMessageType.Discover, ClientMac, relay: Address("10.0.0.1"))));

        byte[] truncated = Client(DhcpMessageType.Discover, ClientMac);
        truncated[DhcpPacket.HeaderLength + 3] = 50;
        truncated[DhcpPacket.HeaderLength + 4] = 200;
        Assert.False(DhcpPacket.TryParse(truncated, out _));

        byte[] noType = Client(DhcpMessageType.Discover, ClientMac);
        noType[DhcpPacket.HeaderLength] = DhcpOptionCode.Pad;
        Assert.False(DhcpPacket.TryParse(noType, out _));
    }

    /// <summary>
    /// Makes sure that the configuration file keeps all the settings.
    /// </summary>
    [Fact]
    public void Config_RoundTripsAsJson()
    {
        DhcpScopeSettings settings = DhcpScopeSettings.DefaultFor(Server, isNat: true) with
        {
            DnsServers = [Address("1.1.1.1")],
            DomainName = "lab.local",
            Reservations = [new DhcpReservation("00155D010203", Address("192.168.100.20"), "db")],
            Options = [new DhcpCustomOption(66, DhcpOptionFormat.Text, "tftp.lab.local")],
        };
        var config = new DhcpServiceConfig().WithScope("ID-1", new DhcpScopeConfig("ID-1", "NAT", Server, settings));

        string json = config.ToJson();
        Assert.Contains("\"192.168.100.128\"", json, StringComparison.Ordinal);
        Assert.Contains("\"192.168.100.1/24\"", json, StringComparison.Ordinal);

        DhcpScopeConfig read = DhcpServiceConfig.FromJson(json).Scopes.Single();
        Assert.Equal(Server, read.Server);
        Assert.Equal(settings, read.Settings);
        Assert.Empty(config.WithScope("id-1", null).Scopes);

        var leases = new DhcpLeaseFile();
        leases.Scopes["ID-1"] = [new DhcpLease(ClientMac, Address("192.168.100.128"), new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc), DhcpLeaseState.Bound)];
        Assert.Equal(leases.Scopes["ID-1"], DhcpLeaseFile.FromJson(leases.ToJson()).Scopes["ID-1"]);
    }

    /// <summary>
    /// Runs DISCOVER and REQUEST for a client.
    /// </summary>
    /// <param name="server">The server.</param>
    /// <param name="mac">The client.</param>
    /// <returns>The leased address.</returns>
    private static uint Lease(DhcpScopeServer server, ulong mac)
    {
        uint offered = YourAddress(server.Handle(Client(DhcpMessageType.Discover, mac))!.Payload);
        DhcpReply ack = server.Handle(Client(DhcpMessageType.Request, mac, requested: offered, serverId: Server.Address))!;
        Assert.Equal(DhcpMessageType.Ack, TypeOf(ack.Payload));
        return offered;
    }

    /// <summary>
    /// Makes a server for the test subnet.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="hostDns">The host DNS servers.</param>
    /// <param name="clock">The clock, or null for a fixed clock.</param>
    /// <returns>The server.</returns>
    private static DhcpScopeServer Make(DhcpScopeSettings settings, uint[]? hostDns = null, TimeProvider? clock = null)
    {
        Assert.Empty(DhcpScopeValidator.Validate("Test", Server, settings));
        return new DhcpScopeServer(Server, settings, hostDns ?? [], clock ?? new ManualClock());
    }

    /// <summary>
    /// Parses an address for the test data.
    /// </summary>
    /// <param name="text">The address text.</param>
    /// <returns>The address.</returns>
    private static uint Address(string text) => Ipv4Subnet.TryParseAddress(text, out uint value) ? value : throw new ArgumentException(text);

    /// <summary>
    /// Gives the 4 bytes of an address in network byte order.
    /// </summary>
    /// <param name="text">The address text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(string text) => DhcpOptionEncoder.EncodeAddresses([Address(text)]);

    /// <summary>
    /// Parses CIDR text for the test data.
    /// </summary>
    /// <param name="cidr">The text.</param>
    /// <returns>The subnet.</returns>
    private static Ipv4Subnet Subnet(string cidr) => Ipv4Subnet.TryParseCidr(cidr, out Ipv4Subnet value) ? value : throw new ArgumentException(cidr);
}
