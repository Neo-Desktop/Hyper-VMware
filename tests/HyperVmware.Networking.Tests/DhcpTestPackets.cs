using System.Buffers.Binary;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.Tests;

/// <summary>
/// Builds client DHCP messages for the tests.
/// </summary>
internal static class DhcpTestPackets
{
    /// <summary>
    /// Makes a client message.
    /// </summary>
    /// <param name="type">The message type.</param>
    /// <param name="mac">The MAC address of the client as a 48-bit number.</param>
    /// <param name="clientAddress">The "ciaddr" field.</param>
    /// <param name="requested">The requested address (option 50), or null.</param>
    /// <param name="serverId">The server identifier (option 54), or null.</param>
    /// <param name="leaseSeconds">The requested lease time (option 51), or null.</param>
    /// <param name="relay">The "giaddr" field.</param>
    /// <returns>The UDP payload.</returns>
    public static byte[] Client(
        DhcpMessageType type,
        ulong mac,
        uint clientAddress = 0,
        uint? requested = null,
        uint? serverId = null,
        uint? leaseSeconds = null,
        uint relay = 0)
    {
        var bytes = new byte[DhcpPacket.HeaderLength + 64];
        Span<byte> span = bytes;
        span[0] = DhcpPacket.BootRequest;
        span[1] = DhcpPacket.EthernetHardwareType;
        span[2] = 6;
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], 0x12345678);
        BinaryPrimitives.WriteUInt32BigEndian(span[12..], clientAddress);
        BinaryPrimitives.WriteUInt32BigEndian(span[24..], relay);
        for (int i = 0; i < 6; i++)
        {
            span[28 + i] = (byte)(mac >> (40 - (8 * i)));
        }

        BinaryPrimitives.WriteUInt32BigEndian(span[236..], DhcpPacket.MagicCookie);
        int position = DhcpPacket.HeaderLength;
        span[position++] = DhcpOptionCode.MessageType;
        span[position++] = 1;
        span[position++] = (byte)type;
        position = Add(span, position, DhcpOptionCode.RequestedAddress, requested);
        position = Add(span, position, DhcpOptionCode.ServerIdentifier, serverId);
        position = Add(span, position, DhcpOptionCode.LeaseTime, leaseSeconds);
        span[position] = DhcpOptionCode.End;
        return bytes;
    }

    /// <summary>
    /// Reads the options of a reply into a map.
    /// </summary>
    /// <param name="reply">The reply payload.</param>
    /// <returns>The options, keyed by code.</returns>
    public static Dictionary<byte, byte[]> Options(byte[] reply)
    {
        var map = new Dictionary<byte, byte[]>();
        int position = DhcpPacket.HeaderLength;
        while (position < reply.Length && reply[position] != DhcpOptionCode.End)
        {
            byte code = reply[position++];
            if (code == DhcpOptionCode.Pad)
            {
                continue;
            }

            byte length = reply[position++];
            map[code] = reply.AsSpan(position, length).ToArray();
            position += length;
        }

        return map;
    }

    /// <summary>
    /// Reads the message type of a reply.
    /// </summary>
    /// <param name="reply">The reply payload.</param>
    /// <returns>The message type.</returns>
    public static DhcpMessageType TypeOf(byte[] reply) => (DhcpMessageType)Options(reply)[DhcpOptionCode.MessageType][0];

    /// <summary>
    /// Reads the "yiaddr" field of a reply.
    /// </summary>
    /// <param name="reply">The reply payload.</param>
    /// <returns>The address.</returns>
    public static uint YourAddress(byte[] reply) => BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(16));

    /// <summary>
    /// Writes an option with a 4-byte value when the value is not null.
    /// </summary>
    /// <param name="span">The buffer.</param>
    /// <param name="position">The write position.</param>
    /// <param name="code">The option code.</param>
    /// <param name="value">The value, or null.</param>
    /// <returns>The new position.</returns>
    private static int Add(Span<byte> span, int position, byte code, uint? value)
    {
        if (value is not uint v)
        {
            return position;
        }

        span[position] = code;
        span[position + 1] = 4;
        BinaryPrimitives.WriteUInt32BigEndian(span[(position + 2)..], v);
        return position + 6;
    }
}

/// <summary>
/// A clock that the tests move by hand.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gives the current fake time.
    /// </summary>
    /// <returns>The time.</returns>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>
    /// Moves the clock forward.
    /// </summary>
    /// <param name="time">The time to add.</param>
    public void Advance(TimeSpan time) => _now += time;
}
