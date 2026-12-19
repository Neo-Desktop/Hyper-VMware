using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// Changes the value text of a custom DHCP option to the bytes on the wire. The editor uses it to check
/// the options, and the DHCP service uses it to build the replies, so both use the same rules.
/// </summary>
public static class DhcpOptionEncoder
{
    /// <summary>The longest value of one option, in bytes.</summary>
    public const int MaxValueLength = 255;

    /// <summary>
    /// The option codes that the user cannot set as a custom option. The service sets them from other settings,
    /// or they are part of the protocol.
    /// </summary>
    private static readonly HashSet<byte> ReservedCodes =
    [
        DhcpOptionCode.Pad, DhcpOptionCode.SubnetMask, DhcpOptionCode.Router, DhcpOptionCode.DnsServers,
        DhcpOptionCode.HostName, DhcpOptionCode.DomainName, DhcpOptionCode.BroadcastAddress,
        DhcpOptionCode.RequestedAddress, DhcpOptionCode.LeaseTime, DhcpOptionCode.Overload,
        DhcpOptionCode.MessageType, DhcpOptionCode.ServerIdentifier, DhcpOptionCode.ParameterRequestList,
        DhcpOptionCode.Message, DhcpOptionCode.MaxMessageSize, DhcpOptionCode.RenewalTime,
        DhcpOptionCode.RebindingTime, DhcpOptionCode.ClientIdentifier, DhcpOptionCode.End,
    ];

    /// <summary>
    /// Gives true when the user can set an option code as a custom option.
    /// </summary>
    /// <param name="code">The option code.</param>
    /// <returns>True when the code is not reserved.</returns>
    public static bool IsCustomCodeAllowed(byte code) => !ReservedCodes.Contains(code);

    /// <summary>
    /// Changes the value of a custom option to bytes.
    /// </summary>
    /// <param name="option">The option.</param>
    /// <param name="value">The bytes, when the method gives true.</param>
    /// <param name="error">The problem, as text for the user, when the method gives false.</param>
    /// <returns>True when the value is correct for its format.</returns>
    public static bool TryEncode(DhcpCustomOption option, out byte[] value, out string? error)
    {
        value = Array.Empty<byte>();
        error = null;
        string text = option.Value?.Trim() ?? string.Empty;

        switch (option.Format)
        {
            case DhcpOptionFormat.Text:
                if (text.Length == 0 || !Ascii.IsValid(text))
                {
                    error = "type ASCII text";
                    return false;
                }

                value = Encoding.ASCII.GetBytes(text);
                break;

            case DhcpOptionFormat.Addresses:
                if (!TryEncodeAddresses(text, out value))
                {
                    error = "type one or more IPv4 addresses, separated by commas";
                    return false;
                }

                break;

            case DhcpOptionFormat.Byte:
            case DhcpOptionFormat.UInt16:
            case DhcpOptionFormat.UInt32:
                if (!TryEncodeNumber(text, option.Format, out value))
                {
                    error = $"type a number from 0 to {MaxOf(option.Format).ToString(CultureInfo.InvariantCulture)}";
                    return false;
                }

                break;

            case DhcpOptionFormat.Boolean:
                if (!bool.TryParse(text, out bool flag))
                {
                    error = "type true or false";
                    return false;
                }

                value = [flag ? (byte)1 : (byte)0];
                break;

            case DhcpOptionFormat.Hex:
                if (!TryEncodeHex(text, out value))
                {
                    error = "type hexadecimal bytes, for example 01 0A FF";
                    return false;
                }

                break;

            default:
                error = "the format is not known";
                return false;
        }

        if (value.Length > MaxValueLength)
        {
            error = $"the value is longer than {MaxValueLength} bytes";
            value = Array.Empty<byte>();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Writes a list of IPv4 addresses as 4 bytes each, in network byte order.
    /// </summary>
    /// <param name="addresses">The addresses.</param>
    /// <returns>The bytes.</returns>
    public static byte[] EncodeAddresses(IReadOnlyList<uint> addresses)
    {
        byte[] bytes = new byte[addresses.Count * 4];
        for (int i = 0; i < addresses.Count; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * 4), addresses[i]);
        }

        return bytes;
    }

    /// <summary>
    /// Parses a comma-separated list of IPv4 addresses.
    /// </summary>
    /// <param name="text">The text, for example "192.168.1.1, 192.168.1.2".</param>
    /// <param name="addresses">The addresses, when the method gives true.</param>
    /// <returns>True when the text has one or more correct addresses and nothing else.</returns>
    public static bool TryParseAddressList(string? text, out List<uint> addresses)
    {
        addresses = new List<uint>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (string part in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Ipv4Subnet.TryParseAddress(part, out uint address))
            {
                return false;
            }

            addresses.Add(address);
        }

        return addresses.Count > 0;
    }

    /// <summary>
    /// Parses an address list and writes it as bytes.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The bytes.</param>
    /// <returns>True when the list is correct.</returns>
    private static bool TryEncodeAddresses(string text, out byte[] value)
    {
        value = Array.Empty<byte>();
        if (!TryParseAddressList(text, out List<uint> addresses))
        {
            return false;
        }

        value = EncodeAddresses(addresses);
        return true;
    }

    /// <summary>
    /// Parses a decimal number and writes it in network byte order with the size of its format.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="format">Byte, UInt16 or UInt32.</param>
    /// <param name="value">The bytes.</param>
    /// <returns>True when the number is in the range of the format.</returns>
    private static bool TryEncodeNumber(string text, DhcpOptionFormat format, out byte[] value)
    {
        value = Array.Empty<byte>();
        if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) || number > MaxOf(format))
        {
            return false;
        }

        value = format switch
        {
            DhcpOptionFormat.Byte => [(byte)number],
            DhcpOptionFormat.UInt16 => [(byte)(number >> 8), (byte)number],
            _ => [(byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number],
        };
        return true;
    }

    /// <summary>
    /// Gives the highest value of a number format.
    /// </summary>
    /// <param name="format">Byte, UInt16 or UInt32.</param>
    /// <returns>The highest value.</returns>
    private static uint MaxOf(DhcpOptionFormat format) => format switch
    {
        DhcpOptionFormat.Byte => byte.MaxValue,
        DhcpOptionFormat.UInt16 => ushort.MaxValue,
        _ => uint.MaxValue,
    };

    /// <summary>
    /// Parses hexadecimal bytes. Spaces, colons and dashes between the bytes are ignored.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The bytes.</param>
    /// <returns>True when the text has one or more bytes and an even number of digits.</returns>
    private static bool TryEncodeHex(string text, out byte[] value)
    {
        value = Array.Empty<byte>();
        var digits = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is ' ' or ':' or '-')
            {
                continue;
            }

            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }

            digits.Append(c);
        }

        if (digits.Length == 0 || digits.Length % 2 != 0)
        {
            return false;
        }

        value = Convert.FromHexString(digits.ToString());
        return true;
    }
}
