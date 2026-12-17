using System.Xml.Linq;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Text helpers for WMI: WQL string values and embedded instances in CIM-XML (DTD 2.0) form.
/// This class does not use WMI, so the unit tests can run on all computers.
/// </summary>
public static class WmiText
{
    /// <summary>
    /// Makes a WQL string value. The value gets single quotes, and the backslash and the quote get an escape.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The quoted WQL value, for example 'D:\\VMs'.</returns>
    public static string Quote(string value) =>
        "'" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";

    /// <summary>
    /// Reads the values of one property from embedded instances in CIM-XML form,
    /// for example the "Message" of each Msvm_Error that a job gives.
    /// Text that is not CIM-XML is ignored.
    /// </summary>
    /// <param name="embeddedInstances">The CIM-XML texts.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The values that are not empty, in the same order.</returns>
    public static IReadOnlyList<string> ReadProperty(IEnumerable<string>? embeddedInstances, string propertyName)
    {
        var result = new List<string>();
        if (embeddedInstances is null)
        {
            return result;
        }

        foreach (string text in embeddedInstances)
        {
            XElement root;
            try
            {
                root = XElement.Parse(text);
            }
            catch (System.Xml.XmlException)
            {
                continue;
            }

            foreach (XElement property in root.DescendantsAndSelf("PROPERTY"))
            {
                if (!string.Equals((string?)property.Attribute("NAME"), propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? value = property.Element("VALUE")?.Value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    result.Add(value.Trim());
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Gives the text of a WMI method return code from the Hyper-V v2 methods.
    /// </summary>
    /// <param name="code">The return code.</param>
    /// <returns>The text.</returns>
    public static string ReturnCodeText(uint code) => code switch
    {
        32768 => "Failed",
        32769 => "Access denied",
        32770 => "Not supported",
        32771 => "Status is unknown",
        32772 => "Timeout",
        32773 => "Invalid parameter",
        32774 => "System is in use",
        32775 => "Invalid state for this operation",
        32776 => "Incorrect data type",
        32777 => "System is not available",
        32778 => "Out of memory",
        32779 => "File not found or file in use",
        _ => $"Error {code}",
    };

    /// <summary>
    /// Reads one key value from a WMI object path, for example the InstanceID in
    /// "\\HOST\root\virtualization\v2:Msvm_VirtualSystemSettingData.InstanceID=\"Microsoft:1234\"".
    /// The method removes the WMI escape characters from the value.
    /// </summary>
    /// <param name="path">The object path.</param>
    /// <param name="key">The key name.</param>
    /// <returns>The value, or null when the path does not have the key.</returns>
    public static string? ReadPathKey(string path, string key)
    {
        string marker = key + "=";
        int start = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        while (start > 0 && path[start - 1] is not ('.' or ','))
        {
            start = path.IndexOf(marker, start + 1, StringComparison.OrdinalIgnoreCase);
        }

        if (start < 0)
        {
            return null;
        }

        int i = start + marker.Length;
        if (i >= path.Length || path[i] is not ('"' or '\''))
        {
            return null;
        }

        char quote = path[i++];
        var value = new System.Text.StringBuilder();
        for (; i < path.Length; i++)
        {
            char c = path[i];
            if (c == '\\' && i + 1 < path.Length)
            {
                value.Append(path[++i]);
            }
            else if (c == quote)
            {
                return value.ToString();
            }
            else
            {
                value.Append(c);
            }
        }

        return null;
    }
}
