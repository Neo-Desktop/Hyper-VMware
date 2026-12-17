using System.Text.RegularExpressions;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Reads values from embedded-instance text (CIM-XML). Some Hyper-V methods give their results in this form.
/// </summary>
public static partial class CimXml
{
    /// <summary>
    /// Gets an unsigned number property from an embedded-instance text.
    /// </summary>
    /// <param name="xml">The embedded-instance text.</param>
    /// <param name="property">The property name, for example MaxInternalSize.</param>
    /// <returns>The number, or zero when the property is not in the text or has no value.</returns>
    public static long ReadNumber(string? xml, string property)
    {
        if (string.IsNullOrEmpty(xml))
        {
            return 0;
        }

        foreach (Match match in PropertyPattern().Matches(xml))
        {
            if (string.Equals(match.Groups["name"].Value, property, StringComparison.OrdinalIgnoreCase))
            {
                return long.TryParse(match.Groups["value"].Value, out long value) ? value : 0;
            }
        }

        return 0;
    }

    /// <summary>
    /// The pattern of a PROPERTY element with a number VALUE. The pattern is made at compile time.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("<PROPERTY[^>]*?NAME=\"(?<name>[^\"]+)\"[^>]*>\\s*<VALUE>(?<value>\\d+)</VALUE>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PropertyPattern();
}
