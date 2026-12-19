using System.Buffers.Binary;
using System.Text;

namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// A reply of the DHCP server.
/// </summary>
/// <param name="Payload">The UDP payload.</param>
/// <param name="Destination">The destination address: the client address for a renewal, otherwise the broadcast address.</param>
public sealed record DhcpReply(byte[] Payload, uint Destination);

/// <summary>
/// The DHCP server logic of one network. It reads a request and gives the reply. It does not use sockets,
/// so the tests and the service use the same code.
/// </summary>
/// <remarks>
/// The options that do not change between replies (mask, gateway, DNS, domain, custom options) are encoded one time,
/// when the scope is made. A reply then copies them in one block.
/// </remarks>
public sealed class DhcpScopeServer
{
    /// <summary>The broadcast address 255.255.255.255.</summary>
    public const uint LimitedBroadcast = uint.MaxValue;

    /// <summary>How long an offered address stays reserved for the client.</summary>
    public static readonly TimeSpan OfferHold = TimeSpan.FromMinutes(1);

    private const int MinReplyLength = 300;

    private readonly object _gate = new();
    private readonly Ipv4Subnet _server;
    private readonly DhcpScopeSettings _settings;
    private readonly DhcpLeasePool _pool;
    private readonly TimeProvider _clock;
    private readonly Dictionary<ulong, string> _hostNames;
    private byte[] _staticOptions;
    private bool _changed;

    /// <summary>
    /// Makes the server of one network.
    /// </summary>
    /// <param name="server">The address and prefix of the host adapter. The server uses this address.</param>
    /// <param name="settings">The settings. They must be correct; see <see cref="DhcpScopeValidator"/>.</param>
    /// <param name="hostDnsServers">The DNS servers of the host, for <see cref="DhcpScopeSettings.UseHostDnsServers"/>.</param>
    /// <param name="clock">The clock. Tests give a fake clock.</param>
    public DhcpScopeServer(Ipv4Subnet server, DhcpScopeSettings settings, IReadOnlyList<uint> hostDnsServers, TimeProvider? clock = null)
    {
        _server = server;
        _settings = settings;
        _clock = clock ?? TimeProvider.System;

        var reservations = new Dictionary<ulong, uint>();
        _hostNames = new Dictionary<ulong, string>();
        foreach (DhcpReservation reservation in settings.Reservations)
        {
            if (DhcpPacket.TryParseMac(MacAddress.Normalize(reservation.MacAddress), out ulong mac))
            {
                reservations[mac] = reservation.Address;
                if (reservation.HostName.Length > 0)
                {
                    _hostNames[mac] = reservation.HostName;
                }
            }
        }

        _pool = new DhcpLeasePool(settings.RangeStart, settings.RangeEnd, reservations, [server.Address]);
        _staticOptions = BuildStaticOptions(hostDnsServers);
    }

    /// <summary>The address and prefix of the host adapter.</summary>
    public Ipv4Subnet Server => _server;

    /// <summary>
    /// Takes the flag that tells that the leases changed since the last call. The service then saves the leases.
    /// </summary>
    /// <returns>True when the leases changed.</returns>
    public bool TakeChanged()
    {
        lock (_gate)
        {
            bool changed = _changed;
            _changed = false;
            return changed;
        }
    }

    /// <summary>
    /// Sets the DNS servers of the host again, for example after the host changed networks.
    /// </summary>
    /// <param name="hostDnsServers">The DNS servers of the host.</param>
    public void UpdateHostDnsServers(IReadOnlyList<uint> hostDnsServers)
    {
        byte[] options = BuildStaticOptions(hostDnsServers);
        lock (_gate)
        {
            _staticOptions = options;
        }
    }

    /// <summary>
    /// Gives a copy of the leases.
    /// </summary>
    /// <returns>The leases.</returns>
    public IReadOnlyList<DhcpLease> Leases()
    {
        lock (_gate)
        {
            return _pool.Snapshot();
        }
    }

    /// <summary>
    /// Adds saved leases. See <see cref="DhcpLeasePool.Restore"/>.
    /// </summary>
    /// <param name="leases">The saved leases.</param>
    public void Restore(IEnumerable<DhcpLease> leases)
    {
        lock (_gate)
        {
            _pool.Restore(leases);
        }
    }

    /// <summary>
    /// Reads one received datagram and gives the reply.
    /// </summary>
    /// <param name="datagram">The UDP payload that came to port 67.</param>
    /// <returns>The reply, or null when the server does not reply.</returns>
    public DhcpReply? Handle(ReadOnlySpan<byte> datagram)
    {
        if (!DhcpPacket.TryParse(datagram, out DhcpPacket? request) || request!.RelayAddress != 0)
        {
            // Relay agents are not supported: the virtual network has no routers between the host and the clients.
            return null;
        }

        lock (_gate)
        {
            return request.MessageType switch
            {
                DhcpMessageType.Discover => HandleDiscover(request),
                DhcpMessageType.Request => HandleRequest(request),
                DhcpMessageType.Decline => HandleDecline(request),
                DhcpMessageType.Release => HandleRelease(request),
                DhcpMessageType.Inform => HandleInform(request),
                _ => null,
            };
        }
    }

    /// <summary>
    /// Offers an address to a client.
    /// </summary>
    /// <param name="request">The DISCOVER message.</param>
    /// <returns>The OFFER, or null when the range is full.</returns>
    private DhcpReply? HandleDiscover(DhcpPacket request)
    {
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        uint? offered = _pool.Offer(request.HardwareAddress, request.GetAddressOption(DhcpOptionCode.RequestedAddress), now, OfferHold);
        if (offered is not uint address)
        {
            return null;
        }

        _changed = true;
        return Build(request, DhcpMessageType.Offer, address, LeaseSeconds(request), LimitedBroadcast);
    }

    /// <summary>
    /// Answers a REQUEST in the four cases of RFC 2131 section 4.3.2: selecting, init-reboot, renewing and rebinding.
    /// </summary>
    /// <param name="request">The REQUEST message.</param>
    /// <returns>The ACK or NAK, or null when the request is for an other server.</returns>
    private DhcpReply? HandleRequest(DhcpPacket request)
    {
        uint? serverId = request.GetAddressOption(DhcpOptionCode.ServerIdentifier);
        uint? requested = request.GetAddressOption(DhcpOptionCode.RequestedAddress);
        ulong mac = request.HardwareAddress;

        if (serverId is uint id && id != _server.Address)
        {
            // The client selected an other server. Give back the offer.
            if (_pool.AddressOf(mac) is uint offered)
            {
                _pool.Release(mac, offered);
                _changed = true;
            }

            return null;
        }

        uint address = requested ?? request.ClientAddress;
        bool renewing = requested is null && request.ClientAddress != 0;
        if (address == 0 || !_server.Contains(address))
        {
            return serverId is null && requested is null ? null : Nak(request);
        }

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        uint seconds = LeaseSeconds(request);
        if (!_pool.TryBind(mac, address, now, TimeSpan.FromSeconds(seconds)))
        {
            return Nak(request);
        }

        _changed = true;
        uint destination = renewing ? request.ClientAddress : LimitedBroadcast;
        return Build(request, DhcpMessageType.Ack, address, seconds, destination);
    }

    /// <summary>
    /// Blocks an address that an other device uses.
    /// </summary>
    /// <param name="request">The DECLINE message.</param>
    /// <returns>Null: the server does not reply to a DECLINE.</returns>
    private DhcpReply? HandleDecline(DhcpPacket request)
    {
        if (request.GetAddressOption(DhcpOptionCode.RequestedAddress) is uint address)
        {
            DateTime now = _clock.GetUtcNow().UtcDateTime;
            _pool.Decline(request.HardwareAddress, address, now, TimeSpan.FromSeconds(_settings.DefaultLeaseSeconds));
            _changed = true;
        }

        return null;
    }

    /// <summary>
    /// Ends the lease of a client.
    /// </summary>
    /// <param name="request">The RELEASE message.</param>
    /// <returns>Null: the server does not reply to a RELEASE.</returns>
    private DhcpReply? HandleRelease(DhcpPacket request)
    {
        _pool.Release(request.HardwareAddress, request.ClientAddress);
        _changed = true;
        return null;
    }

    /// <summary>
    /// Gives the options to a client that has a static address.
    /// </summary>
    /// <param name="request">The INFORM message.</param>
    /// <returns>The ACK without an address and a lease time.</returns>
    private DhcpReply? HandleInform(DhcpPacket request) =>
        request.ClientAddress == 0 ? null : Build(request, DhcpMessageType.Ack, 0, null, request.ClientAddress);

    /// <summary>
    /// Makes a NAK reply. A NAK is always a broadcast.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The reply.</returns>
    private DhcpReply Nak(DhcpPacket request) => Build(request, DhcpMessageType.Nak, 0, null, LimitedBroadcast);

    /// <summary>
    /// Gives the lease time for a client: the time it asks for, limited by the maximum, or the default time.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The lease time in seconds.</returns>
    private uint LeaseSeconds(DhcpPacket request) =>
        request.GetUInt32Option(DhcpOptionCode.LeaseTime) is uint asked
            ? Math.Clamp(asked, (uint)DhcpScopeValidator.MinLeaseSeconds, (uint)_settings.MaxLeaseSeconds)
            : (uint)_settings.DefaultLeaseSeconds;

    /// <summary>
    /// Writes a reply.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="type">The message type.</param>
    /// <param name="yourAddress">The address for the client ("yiaddr"), or zero.</param>
    /// <param name="leaseSeconds">The lease time, or null for a reply without a lease (NAK and INFORM).</param>
    /// <param name="destination">The destination address.</param>
    /// <returns>The reply.</returns>
    private DhcpReply Build(DhcpPacket request, DhcpMessageType type, uint yourAddress, uint? leaseSeconds, uint destination)
    {
        byte[] hostName = type != DhcpMessageType.Nak && _hostNames.TryGetValue(request.HardwareAddress, out string? name)
            ? Encoding.ASCII.GetBytes(name)
            : Array.Empty<byte>();
        int length = DhcpPacket.HeaderLength + 3 + 6 + (leaseSeconds is null ? 0 : 18)
            + (type == DhcpMessageType.Nak ? 0 : _staticOptions.Length)
            + (hostName.Length > 0 ? 2 + hostName.Length : 0) + 1;
        byte[] buffer = new byte[Math.Max(length, MinReplyLength)];
        Span<byte> span = buffer;

        span[0] = DhcpPacket.BootReply;
        span[1] = DhcpPacket.EthernetHardwareType;
        span[2] = 6;
        ReadOnlySpan<byte> source = request.Bytes;
        source.Slice(4, 4).CopyTo(span[4..]);               // xid
        source.Slice(10, 2).CopyTo(span[10..]);             // flags
        if (type == DhcpMessageType.Ack && yourAddress == 0)
        {
            source.Slice(12, 4).CopyTo(span[12..]);         // ciaddr for INFORM
        }

        BinaryPrimitives.WriteUInt32BigEndian(span[16..], yourAddress);
        source.Slice(28, 16).CopyTo(span[28..]);            // chaddr
        BinaryPrimitives.WriteUInt32BigEndian(span[236..], DhcpPacket.MagicCookie);

        int position = DhcpPacket.HeaderLength;
        span[position++] = DhcpOptionCode.MessageType;
        span[position++] = 1;
        span[position++] = (byte)type;
        position = WriteUInt32(span, position, DhcpOptionCode.ServerIdentifier, _server.Address);

        if (leaseSeconds is uint lease)
        {
            position = WriteUInt32(span, position, DhcpOptionCode.LeaseTime, lease);
            position = WriteUInt32(span, position, DhcpOptionCode.RenewalTime, lease / 2);
            position = WriteUInt32(span, position, DhcpOptionCode.RebindingTime, (uint)(lease * 7UL / 8));
        }

        if (type != DhcpMessageType.Nak)
        {
            _staticOptions.CopyTo(span[position..]);
            position += _staticOptions.Length;
            if (hostName.Length > 0)
            {
                span[position++] = DhcpOptionCode.HostName;
                span[position++] = (byte)hostName.Length;
                hostName.CopyTo(span[position..]);
                position += hostName.Length;
            }
        }

        span[position] = DhcpOptionCode.End;
        return new DhcpReply(buffer, destination);
    }

    /// <summary>
    /// Writes an option with a 4-byte value.
    /// </summary>
    /// <param name="span">The buffer.</param>
    /// <param name="position">The write position.</param>
    /// <param name="code">The option code.</param>
    /// <param name="value">The value.</param>
    /// <returns>The position after the option.</returns>
    private static int WriteUInt32(Span<byte> span, int position, byte code, uint value)
    {
        span[position] = code;
        span[position + 1] = 4;
        BinaryPrimitives.WriteUInt32BigEndian(span[(position + 2)..], value);
        return position + 6;
    }

    /// <summary>
    /// Encodes the options that are the same in all replies.
    /// </summary>
    /// <param name="hostDnsServers">The DNS servers of the host.</param>
    /// <returns>The option bytes, without the End option.</returns>
    private byte[] BuildStaticOptions(IReadOnlyList<uint> hostDnsServers)
    {
        var bytes = new List<byte>(64);
        void Add(byte code, ReadOnlySpan<byte> value)
        {
            // An option longer than 255 bytes is split into more instances with the same code (RFC 3396).
            int offset = 0;
            do
            {
                int part = Math.Min(255, value.Length - offset);
                bytes.Add(code);
                bytes.Add((byte)part);
                bytes.AddRange(value.Slice(offset, part).ToArray());
                offset += part;
            }
            while (offset < value.Length);
        }

        Add(DhcpOptionCode.SubnetMask, DhcpOptionEncoder.EncodeAddresses([_server.Mask]));
        Add(DhcpOptionCode.BroadcastAddress, DhcpOptionEncoder.EncodeAddresses([_server.Broadcast]));
        if (_settings.Router is uint router)
        {
            Add(DhcpOptionCode.Router, DhcpOptionEncoder.EncodeAddresses([router]));
        }

        var dns = new List<uint>(_settings.DnsServers);
        if (_settings.UseHostDnsServers)
        {
            foreach (uint address in hostDnsServers)
            {
                if (!dns.Contains(address) && address != 0)
                {
                    dns.Add(address);
                }
            }
        }

        if (dns.Count > 0)
        {
            Add(DhcpOptionCode.DnsServers, DhcpOptionEncoder.EncodeAddresses(dns));
        }

        if (_settings.DomainName.Length > 0)
        {
            Add(DhcpOptionCode.DomainName, Encoding.ASCII.GetBytes(_settings.DomainName));
        }

        foreach (DhcpCustomOption option in _settings.Options)
        {
            if (DhcpOptionEncoder.IsCustomCodeAllowed(option.Code) && DhcpOptionEncoder.TryEncode(option, out byte[] value, out _))
            {
                Add(option.Code, value);
            }
        }

        return bytes.ToArray();
    }
}
