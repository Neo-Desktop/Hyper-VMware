namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// One network adapter of a new virtual machine.
/// </summary>
/// <param name="SwitchName">The virtual switch to connect to. Null for an adapter that is not connected.</param>
/// <param name="StaticMacAddress">The static MAC address as 12 hexadecimal digits, for example "005056A1B2C3". Null for a dynamic address.</param>
/// <param name="Name">The display name of the adapter.</param>
/// <param name="Legacy">True for a legacy (emulated DEC 21140) adapter, for guests without a synthetic driver. Generation 1 only.</param>
public sealed record PlannedNetworkAdapter(string? SwitchName, string? StaticMacAddress = null, string Name = "Network Adapter", bool Legacy = false)
{
    /// <summary>The maximum number of synthetic network adapters of a Hyper-V virtual machine.</summary>
    public const int MaxCount = 8;

    /// <summary>The maximum number of legacy network adapters of a Hyper-V virtual machine.</summary>
    public const int MaxLegacyCount = 4;

    /// <summary>The display name of a legacy network adapter.</summary>
    public const string LegacyName = "Legacy Network Adapter";

    /// <summary>
    /// Tells if a MAC address is a valid static unicast address: 12 hexadecimal digits without separators,
    /// and the multicast bit is not set.
    /// </summary>
    /// <param name="mac">The address.</param>
    /// <returns>True when Hyper-V accepts the address as a static MAC address.</returns>
    public static bool IsValidMac(string mac) =>
        mac.Length == 12
        && mac.All(char.IsAsciiHexDigit)
        && (Convert.ToByte(mac[..2], 16) & 1) == 0
        && mac != "000000000000";

    /// <summary>
    /// Changes a MAC address in a usual notation ("00:50:56:a1:b2:c3", "00-50-56-A1-B2-C3") to 12 uppercase hexadecimal digits.
    /// </summary>
    /// <param name="mac">The address.</param>
    /// <returns>The normalized address, or null when the text is not a valid unicast MAC address.</returns>
    public static string? NormalizeMac(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac))
        {
            return null;
        }

        string digits = new(mac.Where(c => c is not (':' or '-' or '.' or ' ')).Select(char.ToUpperInvariant).ToArray());
        return IsValidMac(digits) ? digits : null;
    }
}
