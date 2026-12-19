using System.Text.Json.Serialization;

namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// The DHCP settings of one virtual network. The built-in DHCP service gives addresses from
/// <see cref="RangeStart"/> to <see cref="RangeEnd"/> to the virtual machines on the switch.
/// The defaults are the defaults of the VMware Workstation DHCP service.
/// </summary>
/// <remarks>
/// The record compares its lists by value, so that the editor can find a change with <see cref="Equals(DhcpScopeSettings?)"/>.
/// </remarks>
public sealed record DhcpScopeSettings
{
    /// <summary>The default lease time: 30 minutes.</summary>
    public const int DefaultLeaseSecondsDefault = 30 * 60;

    /// <summary>The default maximum lease time: 2 hours.</summary>
    public const int MaxLeaseSecondsDefault = 2 * 60 * 60;

    /// <summary>The first address that the service gives, as a 32-bit number.</summary>
    [JsonConverter(typeof(Ipv4JsonConverter))]
    public uint RangeStart { get; init; }

    /// <summary>The last address that the service gives, as a 32-bit number.</summary>
    [JsonConverter(typeof(Ipv4JsonConverter))]
    public uint RangeEnd { get; init; }

    /// <summary>The lease time when the client does not ask for a time, in seconds.</summary>
    public int DefaultLeaseSeconds { get; init; } = DefaultLeaseSecondsDefault;

    /// <summary>The longest lease time that a client can get, in seconds.</summary>
    public int MaxLeaseSeconds { get; init; } = MaxLeaseSecondsDefault;

    /// <summary>The default gateway (option 3). Null to give no gateway.</summary>
    [JsonConverter(typeof(NullableIpv4JsonConverter))]
    public uint? Router { get; init; }

    /// <summary>
    /// True to give the DNS servers of the host (option 6) in addition to <see cref="DnsServers"/>.
    /// Windows NAT does not forward DNS, so a NAT network needs real DNS servers.
    /// </summary>
    public bool UseHostDnsServers { get; init; }

    /// <summary>The DNS servers (option 6), in order of preference.</summary>
    [JsonConverter(typeof(Ipv4ListJsonConverter))]
    public IReadOnlyList<uint> DnsServers { get; init; } = Array.Empty<uint>();

    /// <summary>The DNS domain name (option 15). Empty to give no domain name.</summary>
    public string DomainName { get; init; } = string.Empty;

    /// <summary>The fixed addresses for known MAC addresses.</summary>
    public IReadOnlyList<DhcpReservation> Reservations { get; init; } = Array.Empty<DhcpReservation>();

    /// <summary>More DHCP options, for example the NTP servers (option 42).</summary>
    public IReadOnlyList<DhcpCustomOption> Options { get; init; } = Array.Empty<DhcpCustomOption>();

    /// <summary>
    /// Makes the VMware defaults for a subnet: the addresses from .128 to .254 of a /24 (or the upper half of
    /// the host addresses for other prefixes), the host address as the gateway for NAT, and the host DNS servers for NAT.
    /// </summary>
    /// <param name="serverSubnet">The address and prefix of the host adapter.</param>
    /// <param name="isNat">True for a NAT network.</param>
    /// <returns>The default settings.</returns>
    public static DhcpScopeSettings DefaultFor(Ipv4Subnet serverSubnet, bool isNat)
    {
        uint first = serverSubnet.Network + 1;
        uint last = serverSubnet.Broadcast - 1;
        if (serverSubnet.PrefixLength >= 31 || last < first)
        {
            first = last = serverSubnet.Address;
        }

        uint start = first + ((last - first + 1) / 2);
        if (start == serverSubnet.Address && start < last)
        {
            start++;
        }

        uint end = last == serverSubnet.Address && last > start ? last - 1 : last;
        return new DhcpScopeSettings
        {
            RangeStart = start,
            RangeEnd = end,
            Router = isNat ? serverSubnet.Address : null,
            UseHostDnsServers = isNat,
        };
    }

    /// <summary>
    /// Compares all the values, and the lists element by element.
    /// </summary>
    /// <param name="other">The other settings.</param>
    /// <returns>True when the settings are the same.</returns>
    public bool Equals(DhcpScopeSettings? other) =>
        other is not null
        && RangeStart == other.RangeStart
        && RangeEnd == other.RangeEnd
        && DefaultLeaseSeconds == other.DefaultLeaseSeconds
        && MaxLeaseSeconds == other.MaxLeaseSeconds
        && Router == other.Router
        && UseHostDnsServers == other.UseHostDnsServers
        && string.Equals(DomainName, other.DomainName, StringComparison.OrdinalIgnoreCase)
        && DnsServers.SequenceEqual(other.DnsServers)
        && Reservations.SequenceEqual(other.Reservations)
        && Options.SequenceEqual(other.Options);

    /// <summary>
    /// Gives a hash code from the values that <see cref="Equals(DhcpScopeSettings?)"/> compares. The lists add only their length.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(RangeStart, RangeEnd, DefaultLeaseSeconds, MaxLeaseSeconds, Router, DnsServers.Count, Reservations.Count, Options.Count);
}

/// <summary>
/// A fixed address for one client.
/// </summary>
/// <param name="MacAddress">The MAC address of the client, as 12 hexadecimal digits without separators.</param>
/// <param name="Address">The address that the client always gets, as a 32-bit number.</param>
/// <param name="HostName">An optional host name (option 12).</param>
public sealed record DhcpReservation(
    string MacAddress,
    [property: JsonConverter(typeof(Ipv4JsonConverter))] uint Address,
    string HostName = "");

/// <summary>
/// The format of the value of a custom DHCP option. The format tells how the text changes to bytes.
/// </summary>
public enum DhcpOptionFormat
{
    /// <summary>ASCII text, for example a TFTP server name.</summary>
    Text,

    /// <summary>One or more IPv4 addresses, separated by commas.</summary>
    Addresses,

    /// <summary>One unsigned 8-bit number.</summary>
    Byte,

    /// <summary>One unsigned 16-bit number.</summary>
    UInt16,

    /// <summary>One unsigned 32-bit number.</summary>
    UInt32,

    /// <summary>"true" or "false" (one byte, 1 or 0).</summary>
    Boolean,

    /// <summary>Hexadecimal bytes, for example "01 02 0A" or "01020A".</summary>
    Hex,
}

/// <summary>
/// One custom DHCP option.
/// </summary>
/// <param name="Code">The option code, from 1 to 254.</param>
/// <param name="Format">How the value text changes to bytes.</param>
/// <param name="Value">The value text.</param>
public sealed record DhcpCustomOption(byte Code, DhcpOptionFormat Format, string Value);
