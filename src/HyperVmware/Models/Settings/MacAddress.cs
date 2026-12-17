namespace HyperVmware.Models.Settings;

/// <summary>
/// Reads and formats MAC addresses. Hyper-V keeps a MAC address as 12 hexadecimal digits without separators.
/// </summary>
public static class MacAddress
{
    /// <summary>
    /// Removes the separators (":", "-" and ".") and changes the letters to upper case.
    /// </summary>
    /// <param name="text">The MAC address text, for example 00-15-5D-01-02-03.</param>
    /// <returns>The 12 digits, for example 00155D010203. The result is not checked.</returns>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[text.Length];
        int length = 0;
        foreach (char c in text)
        {
            if (c is not (':' or '-' or '.' or ' '))
            {
                buffer[length++] = char.ToUpperInvariant(c);
            }
        }

        return new string(buffer[..length]);
    }

    /// <summary>
    /// Tells if a text is a MAC address that a virtual machine can use: 12 hexadecimal digits and not a multicast address.
    /// </summary>
    /// <param name="text">The MAC address text, with or without separators.</param>
    /// <returns>True when the address is correct.</returns>
    public static bool IsValid(string? text)
    {
        string digits = Normalize(text);
        if (digits.Length != 12 || !digits.All(char.IsAsciiHexDigit))
        {
            return false;
        }

        // The low bit of the first byte marks a multicast address.
        return (Convert.ToByte(digits[..2], 16) & 1) == 0;
    }

    /// <summary>
    /// Formats 12 digits with dashes, as Hyper-V Manager shows them.
    /// </summary>
    /// <param name="text">The MAC address text.</param>
    /// <returns>The address as 00-15-5D-01-02-03, or the input when it does not have 12 digits.</returns>
    public static string Format(string? text)
    {
        string digits = Normalize(text);
        if (digits.Length != 12)
        {
            return text ?? string.Empty;
        }

        return string.Join('-', Enumerable.Range(0, 6).Select(i => digits.Substring(i * 2, 2)));
    }
}
