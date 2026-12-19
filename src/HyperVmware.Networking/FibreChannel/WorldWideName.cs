namespace HyperVmware.Networking.FibreChannel;

/// <summary>
/// Reads, checks and formats Fibre Channel world wide names (WWN). A WWN has 8 bytes.
/// Hyper-V keeps a WWN as 16 hexadecimal digits without separators.
/// </summary>
public static class WorldWideName
{
    /// <summary>The number of hexadecimal digits in a WWN.</summary>
    public const int DigitCount = 16;

    /// <summary>
    /// Removes the separators (":", "-", "." and spaces) and changes the letters to upper case.
    /// </summary>
    /// <param name="text">The WWN text, for example c0:03:ff:00:00:ff:ff:00.</param>
    /// <returns>The digits, for example C003FF0000FFFF00. The result is not checked.</returns>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        Span<char> buffer = text.Length <= 64 ? stackalloc char[text.Length] : new char[text.Length];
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
    /// Tells if a text is a WWN that a virtual Fibre Channel adapter can use: 16 hexadecimal digits and not all zeros.
    /// </summary>
    /// <param name="text">The WWN text, with or without separators.</param>
    /// <returns>True when the WWN is correct.</returns>
    public static bool IsValid(string? text) => TryParse(text, out ulong value) && value != 0;

    /// <summary>
    /// Reads a WWN as a number.
    /// </summary>
    /// <param name="text">The WWN text, with or without separators.</param>
    /// <param name="value">The WWN as a number. Zero when the text is not a WWN.</param>
    /// <returns>True when the text has 16 hexadecimal digits.</returns>
    public static bool TryParse(string? text, out ulong value)
    {
        string digits = Normalize(text);
        value = 0;
        return digits.Length == DigitCount
            && ulong.TryParse(digits, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Writes a number as 16 hexadecimal digits, the format of Hyper-V.
    /// </summary>
    /// <param name="value">The WWN.</param>
    /// <returns>The digits, in upper case.</returns>
    public static string ToText(ulong value) => value.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats a WWN with colons, as Fibre Channel switches show it.
    /// </summary>
    /// <param name="text">The WWN text.</param>
    /// <returns>The WWN as C0:03:FF:00:00:FF:FF:00, or the input when it is not a WWN.</returns>
    public static string Format(string? text)
    {
        string digits = Normalize(text);
        if (digits.Length != DigitCount)
        {
            return text ?? string.Empty;
        }

        return string.Create(23, digits, static (span, d) =>
        {
            for (int i = 0, j = 0; i < DigitCount; i += 2)
            {
                if (i > 0)
                {
                    span[j++] = ':';
                }

                span[j++] = d[i];
                span[j++] = d[i + 1];
            }
        });
    }
}

/// <summary>
/// The addresses of one virtual Fibre Channel adapter. Hyper-V uses two address sets: the adapter changes from one set
/// to the other during a live migration, so that the SAN always sees one of them.
/// </summary>
/// <param name="NodeA">The world wide node name (WWNN) of address set A.</param>
/// <param name="PortA">The world wide port name (WWPN) of address set A.</param>
/// <param name="NodeB">The WWNN of address set B.</param>
/// <param name="PortB">The WWPN of address set B.</param>
public sealed record FcAddressSet(string NodeA, string PortA, string NodeB, string PortB)
{
    /// <summary>An empty set. The host makes new addresses when it adds the adapter.</summary>
    public static FcAddressSet Automatic { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>True when the set is empty, so that the host makes the addresses.</summary>
    public bool IsAutomatic => NodeA.Length == 0 && PortA.Length == 0 && NodeB.Length == 0 && PortB.Length == 0;

    /// <summary>
    /// Gives the set with all four names in the format of Hyper-V: 16 upper case digits.
    /// </summary>
    /// <returns>The normalized set.</returns>
    public FcAddressSet Normalized() => new(
        WorldWideName.Normalize(NodeA), WorldWideName.Normalize(PortA), WorldWideName.Normalize(NodeB), WorldWideName.Normalize(PortB));

    /// <summary>
    /// Finds the problems in the set. An automatic set has no problems.
    /// </summary>
    /// <returns>The problems, as text for the user. Empty when the set is correct.</returns>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (IsAutomatic)
        {
            return errors;
        }

        foreach ((string name, string value) in new[] { ("WWNN of set A", NodeA), ("WWPN of set A", PortA), ("WWNN of set B", NodeB), ("WWPN of set B", PortB) })
        {
            if (!WorldWideName.IsValid(value))
            {
                errors.Add($"The {name} must have 16 hexadecimal digits, for example C0:03:FF:00:00:FF:FF:00.");
            }
        }

        if (errors.Count == 0 && string.Equals(WorldWideName.Normalize(PortA), WorldWideName.Normalize(PortB), StringComparison.Ordinal))
        {
            errors.Add("The WWPN of set A and set B must be different.");
        }

        return errors;
    }
}

/// <summary>
/// The range of world wide names that the host gives to new virtual Fibre Channel adapters.
/// Hyper-V keeps the node name and the port name range in the settings of its management service.
/// </summary>
/// <param name="Node">The WWNN that the host gives to each new adapter.</param>
/// <param name="MinimumPort">The lowest WWPN.</param>
/// <param name="MaximumPort">The highest WWPN.</param>
public sealed record FcAddressRange(string Node, string MinimumPort, string MaximumPort)
{
    /// <summary>
    /// Gives the range with all three names in the format of Hyper-V: 16 upper case digits.
    /// </summary>
    /// <returns>The normalized range.</returns>
    public FcAddressRange Normalized() =>
        new(WorldWideName.Normalize(Node), WorldWideName.Normalize(MinimumPort), WorldWideName.Normalize(MaximumPort));

    /// <summary>
    /// Finds the problems in the range. The range must have two or more port names, because each adapter uses two.
    /// </summary>
    /// <returns>The problems, as text for the user. Empty when the range is correct.</returns>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (!WorldWideName.IsValid(Node))
        {
            errors.Add("The WWNN must have 16 hexadecimal digits.");
        }

        bool lowOk = WorldWideName.TryParse(MinimumPort, out ulong low) && low != 0;
        bool highOk = WorldWideName.TryParse(MaximumPort, out ulong high) && high != 0;
        if (!lowOk || !highOk)
        {
            errors.Add("The first and the last WWPN must have 16 hexadecimal digits.");
        }
        else if (high <= low)
        {
            errors.Add("The last WWPN must be higher than the first WWPN.");
        }

        return errors;
    }

    /// <summary>
    /// Makes a set of new addresses from the range. The two port names are the first two free names, from the lowest name up.
    /// </summary>
    /// <param name="used">The port names that other adapters use. The method does not give these names.</param>
    /// <returns>The new set, or null when the range has fewer than two free names.</returns>
    public FcAddressSet? Next(IEnumerable<string> used)
    {
        if (!WorldWideName.TryParse(MinimumPort, out ulong low) || !WorldWideName.TryParse(MaximumPort, out ulong high) || high < low)
        {
            return null;
        }

        var taken = new HashSet<ulong>();
        foreach (string name in used)
        {
            if (WorldWideName.TryParse(name, out ulong value))
            {
                taken.Add(value);
            }
        }

        // The loop stops after two free names, or after taken.Count + 2 names. Thus, it is short also for a large range.
        Span<ulong> found = stackalloc ulong[2];
        int count = 0;
        for (ulong value = low; count < 2; value++)
        {
            if (!taken.Contains(value))
            {
                found[count++] = value;
            }

            if (value == high)
            {
                break;
            }
        }

        if (count < 2)
        {
            return null;
        }

        string node = WorldWideName.Normalize(Node);
        return new FcAddressSet(node, WorldWideName.ToText(found[0]), node, WorldWideName.ToText(found[1]));
    }
}
