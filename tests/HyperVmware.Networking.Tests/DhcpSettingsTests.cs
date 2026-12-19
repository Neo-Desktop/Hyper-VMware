using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="DhcpScopeSettings"/>, <see cref="DhcpScopeValidator"/>, <see cref="DhcpOptionEncoder"/>
/// and <see cref="DhcpLeasePool"/>.
/// </summary>
public class DhcpSettingsTests
{
    private static readonly Ipv4Subnet Server = Subnet("192.168.100.1/24");

    /// <summary>
    /// Makes sure that the defaults are the VMware defaults: .128 to .254, the gateway and the host DNS for NAT only.
    /// </summary>
    [Fact]
    public void Defaults_MatchVmware()
    {
        DhcpScopeSettings nat = DhcpScopeSettings.DefaultFor(Server, isNat: true);
        Assert.Equal(Address("192.168.100.128"), nat.RangeStart);
        Assert.Equal(Address("192.168.100.254"), nat.RangeEnd);
        Assert.Equal(Server.Address, nat.Router);
        Assert.True(nat.UseHostDnsServers);
        Assert.Equal(1800, nat.DefaultLeaseSeconds);
        Assert.Equal(7200, nat.MaxLeaseSeconds);

        DhcpScopeSettings hostOnly = DhcpScopeSettings.DefaultFor(Server, isNat: false);
        Assert.Null(hostOnly.Router);
        Assert.False(hostOnly.UseHostDnsServers);

        Ipv4Subnet top = Subnet("10.0.0.254/24");
        DhcpScopeSettings avoid = DhcpScopeSettings.DefaultFor(top, isNat: false);
        Assert.Empty(DhcpScopeValidator.Validate("Test", top, avoid));
    }

    /// <summary>
    /// Makes sure that settings with equal lists are equal, so that the editor sees no change.
    /// </summary>
    [Fact]
    public void Equality_ComparesLists()
    {
        DhcpScopeSettings a = DhcpScopeSettings.DefaultFor(Server, isNat: true) with { DnsServers = [Address("1.1.1.1")] };
        DhcpScopeSettings b = a with { DnsServers = new List<uint> { Address("1.1.1.1") } };
        Assert.Equal(a, b);
        Assert.NotEqual(a, b with { DnsServers = [Address("1.0.0.1")] });
    }

    /// <summary>
    /// Makes sure that the validator finds the problems in the range, the leases and the gateway.
    /// </summary>
    [Fact]
    public void Validator_FindsRangeProblems()
    {
        DhcpScopeSettings good = DhcpScopeSettings.DefaultFor(Server, isNat: true);
        Assert.Empty(DhcpScopeValidator.Validate("NAT", Server, good));

        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { RangeStart = Address("192.168.101.5") }), e => e.Contains("start address", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { RangeEnd = Address("192.168.100.255") }), e => e.Contains("end address", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { RangeStart = Address("192.168.100.200"), RangeEnd = Address("192.168.100.150") }), e => e.Contains("after", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { RangeStart = Address("192.168.100.1") }), e => e.Contains("host address", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { DefaultLeaseSeconds = 9000 }), e => e.Contains("default DHCP lease", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { MaxLeaseSeconds = 10 }), e => e.Contains("1 minute", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { Router = Address("10.0.0.1") }), e => e.Contains("gateway", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { DomainName = "bad_name" }), e => e.Contains("domain", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Server, good with { DnsServers = [0u] }), e => e.Contains("0.0.0.0", StringComparison.Ordinal));
        Assert.Contains(DhcpScopeValidator.Validate("NAT", Subnet("10.0.0.1/31"), good), e => e.Contains("prefix length", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that the validator finds bad and duplicate reservations and options.
    /// </summary>
    [Fact]
    public void Validator_FindsReservationAndOptionProblems()
    {
        DhcpScopeSettings good = DhcpScopeSettings.DefaultFor(Server, isNat: false);
        DhcpScopeSettings reservations = good with
        {
            Reservations =
            [
                new DhcpReservation("00155D010203", Address("192.168.100.20")),
                new DhcpReservation("00-15-5d-01-02-03", Address("192.168.100.21")),
                new DhcpReservation("01155D010204", Address("192.168.100.20")),
                new DhcpReservation("00155D010205", Server.Address),
            ],
        };
        IReadOnlyList<string> errors = DhcpScopeValidator.Validate("Lab", Server, reservations);
        Assert.Contains(errors, e => e.Contains("two reservations use the MAC", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("unicast", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("two reservations use the address", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("uses the host address", StringComparison.Ordinal));

        DhcpScopeSettings options = good with
        {
            Options =
            [
                new DhcpCustomOption(DhcpOptionCode.Router, DhcpOptionFormat.Addresses, "192.168.100.1"),
                new DhcpCustomOption(66, DhcpOptionFormat.Text, "tftp"),
                new DhcpCustomOption(66, DhcpOptionFormat.Text, "tftp2"),
                new DhcpCustomOption(150, DhcpOptionFormat.Addresses, "300.1.1.1"),
            ],
        };
        errors = DhcpScopeValidator.Validate("Lab", Server, options);
        Assert.Contains(errors, e => e.Contains("option 3 cannot", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("two times", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("option 150", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that each option format gives the bytes of the wire format.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="value">The value text.</param>
    /// <param name="hex">The expected bytes as hexadecimal text, or null when the value is not correct.</param>
    [Theory]
    [InlineData(DhcpOptionFormat.Text, "pxe", "707865")]
    [InlineData(DhcpOptionFormat.Text, "", null)]
    [InlineData(DhcpOptionFormat.Addresses, "10.0.0.1, 10.0.0.2", "0A0000010A000002")]
    [InlineData(DhcpOptionFormat.Addresses, "10.0.0", null)]
    [InlineData(DhcpOptionFormat.Byte, "255", "FF")]
    [InlineData(DhcpOptionFormat.Byte, "256", null)]
    [InlineData(DhcpOptionFormat.UInt16, "1500", "05DC")]
    [InlineData(DhcpOptionFormat.UInt32, "86400", "00015180")]
    [InlineData(DhcpOptionFormat.Boolean, "true", "01")]
    [InlineData(DhcpOptionFormat.Boolean, "yes", null)]
    [InlineData(DhcpOptionFormat.Hex, "01 0a:FF", "010AFF")]
    [InlineData(DhcpOptionFormat.Hex, "123", null)]
    public void Encoder_GivesWireBytes(DhcpOptionFormat format, string value, string? hex)
    {
        bool ok = DhcpOptionEncoder.TryEncode(new DhcpCustomOption(200, format, value), out byte[] bytes, out string? error);
        Assert.Equal(hex is not null, ok);
        if (hex is null)
        {
            Assert.False(string.IsNullOrEmpty(error));
        }
        else
        {
            Assert.Equal(hex, Convert.ToHexString(bytes));
        }
    }

    /// <summary>
    /// Makes sure that the pool skips reserved and excluded addresses, wraps from the end to the start,
    /// and gives the requested address when it is free.
    /// </summary>
    [Fact]
    public void LeasePool_SkipsUsedAddresses()
    {
        uint start = Address("10.0.0.10");
        var pool = new DhcpLeasePool(start, start + 69, new Dictionary<ulong, uint> { [1] = start + 1 }, [start]);
        DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(70, pool.Size);
        Assert.Equal(start + 2, pool.Offer(100, null, now, TimeSpan.FromMinutes(1)));
        Assert.Equal(start + 50, pool.Offer(101, start + 50, now, TimeSpan.FromMinutes(1)));
        Assert.Equal(start + 3, pool.Offer(102, start, now, TimeSpan.FromMinutes(1)));
        Assert.Equal(start + 1, pool.Offer(1, null, now, TimeSpan.FromMinutes(1)));

        for (ulong mac = 200; mac < 265; mac++)
        {
            Assert.NotNull(pool.Offer(mac, null, now, TimeSpan.FromMinutes(1)));
        }

        Assert.Null(pool.Offer(999, null, now, TimeSpan.FromMinutes(1)));
        Assert.Equal(start + 2, pool.Offer(999, null, now.AddMinutes(2), TimeSpan.FromMinutes(1)));
    }

    /// <summary>
    /// Parses an address for the test data.
    /// </summary>
    /// <param name="text">The address text.</param>
    /// <returns>The address.</returns>
    private static uint Address(string text) => Ipv4Subnet.TryParseAddress(text, out uint value) ? value : throw new ArgumentException(text);

    /// <summary>
    /// Parses CIDR text for the test data.
    /// </summary>
    /// <param name="cidr">The text.</param>
    /// <returns>The subnet.</returns>
    private static Ipv4Subnet Subnet(string cidr) => Ipv4Subnet.TryParseCidr(cidr, out Ipv4Subnet value) ? value : throw new ArgumentException(cidr);
}
