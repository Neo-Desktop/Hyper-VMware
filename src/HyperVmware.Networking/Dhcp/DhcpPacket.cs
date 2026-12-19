using System.Buffers.Binary;

namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// A received DHCP message (RFC 2131). The parser reads the fixed fields and makes an index of the options
/// in the buffer, so that it does not copy the option values.
/// </summary>
/// <remarks>
/// The index is a table of 256 offsets. A lookup is one array read. The "file" and "sname" overload of option 52
/// is not supported: clients do not use it in requests.
/// </remarks>
public sealed class DhcpPacket
{
    /// <summary>The size of the fixed part, up to and with the magic cookie.</summary>
    public const int HeaderLength = 240;

    /// <summary>The DHCP magic cookie (99.130.83.99).</summary>
    public const uint MagicCookie = 0x63825363;

    /// <summary>The BOOTP operation of a client message.</summary>
    public const byte BootRequest = 1;

    /// <summary>The BOOTP operation of a server message.</summary>
    public const byte BootReply = 2;

    /// <summary>The hardware type of Ethernet.</summary>
    public const byte EthernetHardwareType = 1;

    private readonly byte[] _buffer;

    // The offset of the value of each option in _buffer, or 0 when the option is not there.
    // 0 cannot be a value offset, because the options start after the header.
    private readonly int[] _optionOffsets = new int[256];
    private readonly byte[] _optionLengths = new byte[256];

    /// <summary>
    /// Makes a packet from its parsed parts. Use <see cref="TryParse"/>.
    /// </summary>
    /// <param name="buffer">The message bytes. The packet keeps the array.</param>
    private DhcpPacket(byte[] buffer)
    {
        _buffer = buffer;
    }

    /// <summary>The transaction ID that the client chose.</summary>
    public uint TransactionId { get; private set; }

    /// <summary>The flags field. Bit 15 asks for a broadcast reply.</summary>
    public ushort Flags { get; private set; }

    /// <summary>The current address of the client ("ciaddr"). Zero when the client has none.</summary>
    public uint ClientAddress { get; private set; }

    /// <summary>The address of a relay agent ("giaddr"). Zero when no relay agent forwarded the message.</summary>
    public uint RelayAddress { get; private set; }

    /// <summary>The MAC address of the client as a 48-bit number.</summary>
    public ulong HardwareAddress { get; private set; }

    /// <summary>The DHCP message type (option 53).</summary>
    public DhcpMessageType MessageType { get; private set; }

    /// <summary>The bytes of the received message.</summary>
    public ReadOnlySpan<byte> Bytes => _buffer;

    /// <summary>
    /// Reads a client message. The method accepts only BOOTP requests with an Ethernet address and a DHCP message type.
    /// </summary>
    /// <param name="data">The UDP payload.</param>
    /// <param name="packet">The packet, when the method gives true.</param>
    /// <returns>True when the data is a correct DHCP request.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, out DhcpPacket? packet)
    {
        packet = null;
        if (data.Length < HeaderLength + 3
            || data[0] != BootRequest
            || data[1] != EthernetHardwareType
            || data[2] != 6
            || BinaryPrimitives.ReadUInt32BigEndian(data[236..]) != MagicCookie)
        {
            return false;
        }

        var result = new DhcpPacket(data.ToArray())
        {
            TransactionId = BinaryPrimitives.ReadUInt32BigEndian(data[4..]),
            Flags = BinaryPrimitives.ReadUInt16BigEndian(data[10..]),
            ClientAddress = BinaryPrimitives.ReadUInt32BigEndian(data[12..]),
            RelayAddress = BinaryPrimitives.ReadUInt32BigEndian(data[24..]),
            HardwareAddress = ReadMac(data[28..34]),
        };

        if (!result.IndexOptions())
        {
            return false;
        }

        result.MessageType = result.TryGetOption(DhcpOptionCode.MessageType, out ReadOnlySpan<byte> type) && type.Length == 1
            ? (DhcpMessageType)type[0]
            : DhcpMessageType.None;
        if (result.MessageType is DhcpMessageType.None or > DhcpMessageType.Inform)
        {
            return false;
        }

        packet = result;
        return true;
    }

    /// <summary>
    /// Gives the value of an option.
    /// </summary>
    /// <param name="code">The option code.</param>
    /// <param name="value">The value bytes, when the method gives true.</param>
    /// <returns>True when the message has the option.</returns>
    public bool TryGetOption(byte code, out ReadOnlySpan<byte> value)
    {
        int offset = _optionOffsets[code];
        if (offset == 0)
        {
            value = default;
            return false;
        }

        value = _buffer.AsSpan(offset, _optionLengths[code]);
        return true;
    }

    /// <summary>
    /// Gives an option value that is one IPv4 address.
    /// </summary>
    /// <param name="code">The option code.</param>
    /// <returns>The address, or null when the option is not there or does not have 4 bytes.</returns>
    public uint? GetAddressOption(byte code) =>
        TryGetOption(code, out ReadOnlySpan<byte> value) && value.Length == 4 ? BinaryPrimitives.ReadUInt32BigEndian(value) : null;

    /// <summary>
    /// Gives an option value that is one unsigned 32-bit number.
    /// </summary>
    /// <param name="code">The option code.</param>
    /// <returns>The number, or null when the option is not there or does not have 4 bytes.</returns>
    public uint? GetUInt32Option(byte code) =>
        TryGetOption(code, out ReadOnlySpan<byte> value) && value.Length == 4 ? BinaryPrimitives.ReadUInt32BigEndian(value) : null;

    /// <summary>
    /// Reads 6 bytes as a 48-bit number.
    /// </summary>
    /// <param name="mac">The 6 bytes.</param>
    /// <returns>The number.</returns>
    public static ulong ReadMac(ReadOnlySpan<byte> mac) =>
        ((ulong)mac[0] << 40) | ((ulong)mac[1] << 32) | ((ulong)mac[2] << 24) | ((ulong)mac[3] << 16) | ((ulong)mac[4] << 8) | mac[5];

    /// <summary>
    /// Changes 12 hexadecimal digits to a 48-bit number.
    /// </summary>
    /// <param name="digits">The normalized MAC address.</param>
    /// <param name="value">The number, when the method gives true.</param>
    /// <returns>True when the text has 12 hexadecimal digits.</returns>
    public static bool TryParseMac(string digits, out ulong value) =>
        ulong.TryParse(digits, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out value)
        && digits.Length == 12;

    /// <summary>
    /// Makes the option index. The first instance of an option wins.
    /// </summary>
    /// <returns>False when an option goes past the end of the message.</returns>
    private bool IndexOptions()
    {
        int position = HeaderLength;
        while (position < _buffer.Length)
        {
            byte code = _buffer[position++];
            if (code == DhcpOptionCode.Pad)
            {
                continue;
            }

            if (code == DhcpOptionCode.End)
            {
                return true;
            }

            if (position >= _buffer.Length)
            {
                return false;
            }

            byte length = _buffer[position++];
            if (position + length > _buffer.Length)
            {
                return false;
            }

            if (_optionOffsets[code] == 0)
            {
                _optionOffsets[code] = position;
                _optionLengths[code] = length;
            }

            position += length;
        }

        // Some clients do not send the End option. Accept the message.
        return true;
    }
}
