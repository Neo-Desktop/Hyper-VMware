using System.Globalization;

namespace HyperVmware.Networking;

/// <summary>
/// An IPv4 address with a prefix length, for example 192.168.50.1/24.
/// The value keeps the full address, so it also gives the host address in the subnet.
/// </summary>
/// <remarks>
/// The type uses 32-bit integer arithmetic and a strict dotted-decimal parser. It does not allocate,
/// except for the text properties.
/// </remarks>
/// <param name="Address">The address as a 32-bit number, in host byte order.</param>
/// <param name="PrefixLength">The number of network bits, from 0 to 32.</param>
public readonly record struct Ipv4Subnet(uint Address, int PrefixLength)
{
    /// <summary>The subnet mask as a 32-bit number.</summary>
    public uint Mask => MaskFromPrefix(PrefixLength);

    /// <summary>The network address (the address with the host bits set to zero).</summary>
    public uint Network => Address & Mask;

    /// <summary>The broadcast address (the address with the host bits set to one).</summary>
    public uint Broadcast => Network | ~Mask;

    /// <summary>The address as text, for example "192.168.50.1".</summary>
    public string AddressText => FormatAddress(Address);

    /// <summary>The subnet mask as text, for example "255.255.255.0".</summary>
    public string MaskText => FormatAddress(Mask);

    /// <summary>The network in CIDR form, for example "192.168.50.0/24". Windows NAT uses this form.</summary>
    public string NetworkText => $"{FormatAddress(Network)}/{PrefixLength.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// True when <see cref="Address"/> is a usable host address: not the network address and not the
    /// broadcast address. For /31 and /32 all addresses are usable.
    /// </summary>
    public bool IsHostAddress => PrefixLength >= 31 || (Address != Network && Address != Broadcast);

    /// <summary>
    /// Gives true when an address is in this subnet.
    /// </summary>
    /// <param name="address">The address as a 32-bit number.</param>
    /// <returns>True when the network bits are the same.</returns>
    public bool Contains(uint address) => (address & Mask) == Network;

    /// <summary>
    /// Gives true when this subnet and an other subnet have one or more addresses in common.
    /// </summary>
    /// <param name="other">The other subnet.</param>
    /// <returns>True when the subnets overlap.</returns>
    public bool Overlaps(Ipv4Subnet other)
    {
        uint common = MaskFromPrefix(Math.Min(PrefixLength, other.PrefixLength));
        return (Address & common) == (other.Address & common);
    }

    /// <summary>
    /// Gives the CIDR text of the address, for example "192.168.50.1/24".
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => $"{AddressText}/{PrefixLength.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Makes a subnet from an address and a subnet mask. The mask must have contiguous one bits.
    /// </summary>
    /// <param name="address">The address text, for example "192.168.50.1".</param>
    /// <param name="mask">The mask text, for example "255.255.255.0".</param>
    /// <param name="result">The subnet, when the method gives true.</param>
    /// <returns>True when both values are correct.</returns>
    public static bool TryParse(string? address, string? mask, out Ipv4Subnet result)
    {
        result = default;
        if (!TryParseAddress(address, out uint value) || !TryParseAddress(mask, out uint maskValue))
        {
            return false;
        }

        int prefix = PrefixFromMask(maskValue);
        if (prefix < 0)
        {
            return false;
        }

        result = new Ipv4Subnet(value, prefix);
        return true;
    }

    /// <summary>
    /// Makes a subnet from CIDR text, for example "192.168.50.0/24".
    /// </summary>
    /// <param name="cidr">The CIDR text.</param>
    /// <param name="result">The subnet, when the method gives true.</param>
    /// <returns>True when the text is correct.</returns>
    public static bool TryParseCidr(string? cidr, out Ipv4Subnet result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(cidr))
        {
            return false;
        }

        ReadOnlySpan<char> text = cidr.AsSpan().Trim();
        int slash = text.IndexOf('/');
        if (slash < 0
            || !TryParseAddress(text[..slash], out uint value)
            || !int.TryParse(text[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int prefix)
            || prefix > 32)
        {
            return false;
        }

        result = new Ipv4Subnet(value, prefix);
        return true;
    }

    /// <summary>
    /// Parses strict dotted-decimal IPv4 text: four decimal parts from 0 to 255, with no leading zeros.
    /// </summary>
    /// <param name="text">The text, for example "10.0.0.1".</param>
    /// <param name="value">The address as a 32-bit number, when the method gives true.</param>
    /// <returns>True when the text is a correct address.</returns>
    public static bool TryParseAddress(ReadOnlySpan<char> text, out uint value)
    {
        value = 0;
        text = text.Trim();
        int parts = 0;
        int part = -1;
        int digits = 0;

        foreach (char c in text)
        {
            if (c == '.')
            {
                if (part < 0 || parts == 3)
                {
                    return false;
                }

                value = (value << 8) | (uint)part;
                parts++;
                part = -1;
                digits = 0;
            }
            else if (c is >= '0' and <= '9')
            {
                // Reject leading zeros, for example "01". Some parsers read them as octal.
                if (digits == 1 && part == 0)
                {
                    return false;
                }

                part = (part < 0 ? 0 : part * 10) + (c - '0');
                digits++;
                if (part > 255)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        if (part < 0 || parts != 3)
        {
            return false;
        }

        value = (value << 8) | (uint)part;
        return true;
    }

    /// <summary>
    /// Parses strict dotted-decimal IPv4 text. This overload accepts a null string.
    /// </summary>
    /// <param name="text">The text, or null.</param>
    /// <param name="value">The address as a 32-bit number, when the method gives true.</param>
    /// <returns>True when the text is a correct address.</returns>
    public static bool TryParseAddress(string? text, out uint value)
    {
        value = 0;
        return text is not null && TryParseAddress(text.AsSpan(), out value);
    }

    /// <summary>
    /// Changes a 32-bit address to dotted-decimal text.
    /// </summary>
    /// <param name="value">The address.</param>
    /// <returns>The text, for example "10.0.0.1".</returns>
    public static string FormatAddress(uint value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value >> 24}.{(value >> 16) & 0xFF}.{(value >> 8) & 0xFF}.{value & 0xFF}");

    /// <summary>
    /// Gives the mask for a prefix length.
    /// </summary>
    /// <param name="prefix">The prefix length, from 0 to 32.</param>
    /// <returns>The mask.</returns>
    public static uint MaskFromPrefix(int prefix) => prefix <= 0 ? 0u : uint.MaxValue << (32 - Math.Min(prefix, 32));

    /// <summary>
    /// Gives the prefix length of a mask.
    /// </summary>
    /// <param name="mask">The mask.</param>
    /// <returns>The prefix length, or -1 when the one bits of the mask are not contiguous.</returns>
    public static int PrefixFromMask(uint mask)
    {
        int prefix = System.Numerics.BitOperations.PopCount(mask);
        return MaskFromPrefix(prefix) == mask ? prefix : -1;
    }
}
