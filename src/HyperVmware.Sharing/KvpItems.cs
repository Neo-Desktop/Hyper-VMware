using System.Xml.Linq;

namespace HyperVmware.Sharing;

/// <summary>
/// Reads the data exchange (KVP) items that a guest gives to Hyper-V.
/// </summary>
public static class KvpItems
{
    /// <summary>The KVP name of the guest operating system name, for example "Windows 10 Pro".</summary>
    public const string OsName = "OSName";

    /// <summary>
    /// Finds one value. Each item is an embedded Msvm_KvpExchangeDataItem instance in CIM-XML:
    /// INSTANCE elements with PROPERTY elements named "Name" and "Data". Items that are not valid XML are skipped.
    /// </summary>
    /// <param name="items">The XML items, for example GuestIntrinsicExchangeItems.</param>
    /// <param name="name">The name of the value.</param>
    /// <returns>The value, or null when it is not there.</returns>
    public static string? Find(IEnumerable<string> items, string name)
    {
        foreach (string item in items)
        {
            XElement root;
            try
            {
                root = XElement.Parse(item);
            }
            catch (System.Xml.XmlException)
            {
                continue;
            }

            if (Property(root, "Name") == name)
            {
                return Property(root, "Data");
            }
        }

        return null;
    }

    /// <summary>Gives the VALUE text of a PROPERTY element.</summary>
    /// <param name="instance">The INSTANCE element.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The text, or null.</returns>
    private static string? Property(XElement instance, string propertyName) =>
        instance.Elements("PROPERTY")
            .FirstOrDefault(p => (string?)p.Attribute("NAME") == propertyName)?
            .Element("VALUE")?.Value;
}
