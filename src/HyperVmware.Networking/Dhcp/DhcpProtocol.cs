namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// The DHCP option codes that the service uses (RFC 2132).
/// </summary>
public static class DhcpOptionCode
{
    /// <summary>Padding. It has no length byte.</summary>
    public const byte Pad = 0;

    /// <summary>The subnet mask.</summary>
    public const byte SubnetMask = 1;

    /// <summary>The default gateways.</summary>
    public const byte Router = 3;

    /// <summary>The DNS servers.</summary>
    public const byte DnsServers = 6;

    /// <summary>The host name of the client.</summary>
    public const byte HostName = 12;

    /// <summary>The DNS domain name.</summary>
    public const byte DomainName = 15;

    /// <summary>The broadcast address of the subnet.</summary>
    public const byte BroadcastAddress = 28;

    /// <summary>The NTP servers. Not reserved: an example of a custom option.</summary>
    public const byte NtpServers = 42;

    /// <summary>The address that the client asks for.</summary>
    public const byte RequestedAddress = 50;

    /// <summary>The lease time in seconds.</summary>
    public const byte LeaseTime = 51;

    /// <summary>The "file" and "sname" fields hold options.</summary>
    public const byte Overload = 52;

    /// <summary>The DHCP message type.</summary>
    public const byte MessageType = 53;

    /// <summary>The address of the server.</summary>
    public const byte ServerIdentifier = 54;

    /// <summary>The options that the client asks for.</summary>
    public const byte ParameterRequestList = 55;

    /// <summary>An error text.</summary>
    public const byte Message = 56;

    /// <summary>The largest message that the client accepts.</summary>
    public const byte MaxMessageSize = 57;

    /// <summary>The renewal time (T1) in seconds.</summary>
    public const byte RenewalTime = 58;

    /// <summary>The rebinding time (T2) in seconds.</summary>
    public const byte RebindingTime = 59;

    /// <summary>The client identifier.</summary>
    public const byte ClientIdentifier = 61;

    /// <summary>The end of the options. It has no length byte.</summary>
    public const byte End = 255;
}

/// <summary>
/// The DHCP message types (option 53).
/// </summary>
public enum DhcpMessageType : byte
{
    /// <summary>The option is not there or has an unknown value.</summary>
    None = 0,

    /// <summary>A client looks for servers.</summary>
    Discover = 1,

    /// <summary>A server offers an address.</summary>
    Offer = 2,

    /// <summary>A client asks for an offered address, or renews its lease.</summary>
    Request = 3,

    /// <summary>A client tells that the address is in use by an other device.</summary>
    Decline = 4,

    /// <summary>A server gives the lease.</summary>
    Ack = 5,

    /// <summary>A server refuses the request.</summary>
    Nak = 6,

    /// <summary>A client gives back its address.</summary>
    Release = 7,

    /// <summary>A client with a static address asks only for the options.</summary>
    Inform = 8,
}
