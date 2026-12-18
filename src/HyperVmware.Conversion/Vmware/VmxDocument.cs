using System.Globalization;
using System.Text;

namespace HyperVmware.Conversion.Vmware;

/// <summary>
/// The keys and values of a VMware configuration file (.vmx). Each line is <c>key = "value"</c>.
/// The keys are not case sensitive. VMware writes some characters in values as "|" and two hexadecimal digits,
/// for example "|22" for a quotation mark and "|0A" for a new line.
/// </summary>
public sealed class VmxDocument
{
    private readonly Dictionary<string, string> _values;

    /// <summary>
    /// Makes a document from parsed values.
    /// </summary>
    /// <param name="values">The values by key.</param>
    private VmxDocument(Dictionary<string, string> values)
    {
        _values = values;
    }

    /// <summary>All keys of the document.</summary>
    public IEnumerable<string> Keys => _values.Keys;

    /// <summary>
    /// Reads a document from file data. The data is UTF-8, unless the ".encoding" key tells a different encoding.
    /// For a different encoding, the method uses Latin-1, which is the same as windows-1252 for most text.
    /// </summary>
    /// <param name="data">The file data.</param>
    /// <returns>The document.</returns>
    public static VmxDocument Parse(byte[] data)
    {
        string text = new UTF8Encoding(false, false).GetString(data);
        VmxDocument document = Parse(text);
        string? encoding = document.Get(".encoding");
        if (encoding is not null && !encoding.Equals("UTF-8", StringComparison.OrdinalIgnoreCase))
        {
            document = Parse(Encoding.Latin1.GetString(data));
        }

        return document;
    }

    /// <summary>
    /// Reads a document from text. The method ignores empty lines, comments ("#") and lines without "=".
    /// When a key occurs two times, the last value is used, as VMware does.
    /// </summary>
    /// <param name="text">The file text.</param>
    /// <returns>The document.</returns>
    public static VmxDocument Parse(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            string key = line[..equals].Trim();
            string value = line[(equals + 1)..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            values[key] = Unescape(value);
        }

        return new VmxDocument(values);
    }

    /// <summary>
    /// Gets a value.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or null when the key is not in the document.</returns>
    public string? Get(string key) => _values.TryGetValue(key, out string? value) ? value : null;

    /// <summary>
    /// Gets a value as a Boolean. VMware writes "TRUE" and "FALSE"; the method also accepts "yes", "no", "1" and "0".
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="defaultValue">The value when the key is not in the document or the value is not known.</param>
    /// <returns>The value.</returns>
    public bool GetBool(string key, bool defaultValue = false) => Get(key)?.Trim().ToUpperInvariant() switch
    {
        "TRUE" or "YES" or "1" or "ON" => true,
        "FALSE" or "NO" or "0" or "OFF" => false,
        _ => defaultValue,
    };

    /// <summary>
    /// Gets a value as a whole number.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="defaultValue">The value when the key is not in the document or the value is not a number.</param>
    /// <returns>The value.</returns>
    public long GetLong(string key, long defaultValue) =>
        long.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : defaultValue;

    /// <summary>
    /// Tells if a device is present. A device is present when "&lt;device&gt;.present" is true.
    /// </summary>
    /// <param name="device">The device prefix, for example "ethernet0" or "scsi0:1".</param>
    /// <returns>True when the device is present.</returns>
    public bool IsPresent(string device) => GetBool(device + ".present");

    /// <summary>
    /// Changes the VMware escapes ("|" and two hexadecimal digits) to characters.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <returns>The value with the characters.</returns>
    internal static string Unescape(string value)
    {
        if (!value.Contains('|'))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '|' && i + 2 < value.Length
                && byte.TryParse(value.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte code))
            {
                builder.Append((char)code);
                i += 2;
            }
            else
            {
                builder.Append(value[i]);
            }
        }

        return builder.ToString();
    }
}
