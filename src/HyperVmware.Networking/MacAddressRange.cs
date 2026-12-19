using System.Globalization;

namespace HyperVmware.Networking;

/// <summary>
/// The range of dynamic MAC addresses that a Hyper-V host gives to new virtual network adapters.
/// Hyper-V keeps the range in Msvm_VirtualSystemManagementServiceSettingData (MinimumMacAddress and MaximumMacAddress).
/// </summary>
/// <param name="Minimum">The first address of the range, as 12 hexadecimal digits without separators.</param>
/// <param name="Maximum">The last address of the range, as 12 hexadecimal digits without separators.</param>
public sealed record MacAddressRange(string Minimum, string Maximum)
{
    /// <summary>The Microsoft organizationally unique identifier (OUI) that Hyper-V uses, as 6 digits.</summary>
    public const string MicrosoftPrefix = "00155D";

    /// <summary>
    /// The number of addresses in the range. Zero when one of the two addresses is not correct or when the
    /// minimum is higher than the maximum.
    /// </summary>
    public long Count =>
        TryToNumber(Minimum, out ulong low) && TryToNumber(Maximum, out ulong high) && low <= high
            ? (long)(high - low + 1)
            : 0;

    /// <summary>
    /// Makes a range from two texts. The texts can have the separators ":", "-" and ".".
    /// </summary>
    /// <param name="minimum">The first address.</param>
    /// <param name="maximum">The last address.</param>
    /// <returns>The range with normalized addresses. The addresses are not checked; use <see cref="Validate"/>.</returns>
    public static MacAddressRange FromText(string? minimum, string? maximum) =>
        new(MacAddress.Normalize(minimum), MacAddress.Normalize(maximum));

    /// <summary>
    /// Gives the range that Hyper-V makes when it is installed: the Microsoft prefix, the last two bytes of
    /// an IPv4 address of the host, and 00 to FF in the last byte.
    /// </summary>
    /// <param name="hostAddress">An IPv4 address of the host, as a 32-bit number.</param>
    /// <returns>The default range, for example 00155D0A6400 to 00155D0A64FF.</returns>
    public static MacAddressRange DefaultFor(uint hostAddress)
    {
        string middle = ((hostAddress >> 8) & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
            + (hostAddress & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
        return new MacAddressRange($"{MicrosoftPrefix}{middle}00", $"{MicrosoftPrefix}{middle}FF");
    }

    /// <summary>
    /// Finds the problems in the range.
    /// </summary>
    /// <returns>The problems, as text for the user. An empty list when the range is correct.</returns>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>(3);
        bool minimumValid = MacAddress.IsValid(Minimum);
        bool maximumValid = MacAddress.IsValid(Maximum);
        if (!minimumValid)
        {
            errors.Add($"The minimum address \"{MacAddress.Format(Minimum)}\" is not a correct unicast MAC address.");
        }

        if (!maximumValid)
        {
            errors.Add($"The maximum address \"{MacAddress.Format(Maximum)}\" is not a correct unicast MAC address.");
        }

        if (minimumValid && maximumValid)
        {
            if (!string.Equals(Minimum[..6], Maximum[..6], StringComparison.Ordinal))
            {
                errors.Add("The minimum and the maximum address must have the same first three bytes (the prefix).");
            }
            else if (Count < 2)
            {
                errors.Add("The minimum address must be lower than the maximum address.");
            }
        }

        return errors;
    }

    /// <summary>
    /// Changes 12 hexadecimal digits to a number.
    /// </summary>
    /// <param name="digits">The normalized address.</param>
    /// <param name="value">The address as a 48-bit number.</param>
    /// <returns>True when the text has 12 hexadecimal digits.</returns>
    private static bool TryToNumber(string digits, out ulong value)
    {
        value = 0;
        return digits.Length == 12
            && ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }
}
