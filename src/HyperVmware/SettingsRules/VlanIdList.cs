using System.Globalization;
using System.Text;

namespace HyperVmware.SettingsRules;

/// <summary>
/// Reads and writes lists of VLAN identifiers, for example "10,20,30-40".
/// Hyper-V keeps the allowed VLANs of a trunk port and the secondary VLANs of a promiscuous private VLAN port as arrays.
/// The dialog shows them as text with ranges. The class does not use WPF or WMI, so the tests can run on all platforms.
/// </summary>
public static class VlanIdList
{
    /// <summary>The smallest VLAN identifier.</summary>
    public const int MinimumId = 1;

    /// <summary>The largest VLAN identifier.</summary>
    public const int MaximumId = 4094;

    /// <summary>
    /// Reads a list text. Commas or spaces separate the items. An item is one identifier or a range "first-last".
    /// The result is sorted and has no duplicates. The method uses a bit set of all identifiers, so the time is linear.
    /// </summary>
    /// <param name="text">The text. Null or white space gives an empty list.</param>
    /// <param name="ids">The identifiers in increasing order. Empty when the text has an error.</param>
    /// <returns>Null when the text is correct, or else the error text for the user.</returns>
    public static string? TryParse(string? text, out ushort[] ids)
    {
        ids = Array.Empty<ushort>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var present = new bool[MaximumId + 1];
        int count = 0;
        foreach (string raw in text.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string item = raw.Trim();
            int dash = item.IndexOf('-', 1);
            int first;
            int last;
            if (dash < 0)
            {
                if (!TryReadId(item, out first))
                {
                    return Invalid(item);
                }

                last = first;
            }
            else if (!TryReadId(item[..dash], out first) || !TryReadId(item[(dash + 1)..], out last))
            {
                return Invalid(item);
            }

            if (first > last)
            {
                return $"In \"{item}\", the first VLAN identifier must not be more than the last.";
            }

            for (int id = first; id <= last; id++)
            {
                if (!present[id])
                {
                    present[id] = true;
                    count++;
                }
            }
        }

        var result = new ushort[count];
        int next = 0;
        for (int id = MinimumId; id <= MaximumId && next < count; id++)
        {
            if (present[id])
            {
                result[next++] = (ushort)id;
            }
        }

        ids = result;
        return null;
    }

    /// <summary>
    /// Writes a list as text. Three or more identifiers in sequence become a range, for example "30-40".
    /// The method sorts a copy of the list and removes duplicates first.
    /// </summary>
    /// <param name="ids">The identifiers, in any order.</param>
    /// <returns>The text, for example "10,20,30-40". Empty for an empty list.</returns>
    public static string Format(IEnumerable<ushort>? ids)
    {
        if (ids is null)
        {
            return string.Empty;
        }

        ushort[] sorted = ids.Where(i => i is >= MinimumId and <= MaximumId).Distinct().Order().ToArray();
        var text = new StringBuilder(sorted.Length * 4);
        int start = 0;
        while (start < sorted.Length)
        {
            int end = start;
            while (end + 1 < sorted.Length && sorted[end + 1] == sorted[end] + 1)
            {
                end++;
            }

            if (text.Length > 0)
            {
                text.Append(',');
            }

            text.Append(sorted[start].ToString(CultureInfo.InvariantCulture));
            if (end - start >= 2)
            {
                text.Append('-').Append(sorted[end].ToString(CultureInfo.InvariantCulture));
                start = end + 1;
            }
            else
            {
                start++;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Writes a list text again in its normal form, so that two texts with the same identifiers are equal.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The normal text, or the trimmed input text when it has an error.</returns>
    public static string Normalize(string? text) =>
        TryParse(text, out ushort[] ids) is null ? Format(ids) : text?.Trim() ?? string.Empty;

    /// <summary>
    /// Reads one VLAN identifier.
    /// </summary>
    /// <param name="text">The text of the identifier.</param>
    /// <param name="id">The identifier.</param>
    /// <returns>True when the text is a number from 1 to 4094.</returns>
    private static bool TryReadId(string text, out int id) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id is >= MinimumId and <= MaximumId;

    /// <summary>
    /// Gives the error text for an item that is not an identifier or a range.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The error text.</returns>
    private static string Invalid(string item) =>
        $"\"{item}\" is not a VLAN identifier or a range. Use numbers from {MinimumId} to {MaximumId}, for example 10,20,30-40.";
}
