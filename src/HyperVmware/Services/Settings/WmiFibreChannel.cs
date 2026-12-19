using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Networking.FibreChannel;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// The WMI names and the queries for virtual Fibre Channel. The Virtual SAN Manager and the virtual machine settings use them.
/// </summary>
/// <remarks>
/// A virtual SAN is a resource pool (Msvm_ResourcePool) of the Fibre Channel connection type. Its host resources are the
/// virtual Fibre Channel switches (Msvm_VirtualFcSwitch) that Hyper-V makes for each host Fibre Channel port. A virtual
/// Fibre Channel adapter of a virtual machine is a Msvm_SyntheticFcPortSettingData object with a connection object
/// (Msvm_FcPortAllocationSettingData) whose PoolID is the SAN name. The values come from the Hyper-V Fibre Channel sample of Microsoft.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WmiFibreChannel
{
    /// <summary>The ResourceType of a Fibre Channel connection and of a virtual SAN (0xFCFC).</summary>
    public const ushort ConnectionType = 64764;

    /// <summary>The ResourceSubType of a Fibre Channel connection and of a virtual SAN.</summary>
    public const string ConnectionSubType = "Microsoft:Hyper-V:FibreChannel Connection";

    /// <summary>The ResourceSubType of a virtual Fibre Channel adapter.</summary>
    public const string PortSubType = "Microsoft:Hyper-V:Synthetic FibreChannel Port";

    /// <summary>The class of a virtual Fibre Channel adapter.</summary>
    public const string PortClass = "Msvm_SyntheticFcPortSettingData";

    /// <summary>The class of the connection of an adapter to a virtual SAN.</summary>
    public const string ConnectionClass = "Msvm_FcPortAllocationSettingData";

    /// <summary>The class with the WWNN and the WWPN range of the host.</summary>
    public const string ServiceSettingsClass = "Msvm_VirtualSystemManagementServiceSettingData";

    /// <summary>The ValueRole of the default settings in Msvm_SettingsDefineCapabilities.</summary>
    private const ushort DefaultValueRole = 0;

    /// <summary>
    /// Gives the query for the virtual SAN pools, or for the primordial pool that all SANs come from.
    /// </summary>
    /// <param name="name">The SAN name, or null for the primordial pool.</param>
    /// <returns>The WQL query text.</returns>
    public static string PoolQuery(string? name) =>
        $"SELECT * FROM Msvm_ResourcePool WHERE ResourceType = {ConnectionType} AND "
        + (name is null ? "Primordial = TRUE" : $"PoolID = '{WmiSession.EscapeWql(name)}'");

    /// <summary>
    /// Reads the names of the virtual SANs.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The names, sorted. Empty when the host has no SAN or no Fibre Channel support.</returns>
    public static List<string> ReadSanNames(ManagementScope scope)
    {
        var names = new List<string>();
        foreach (ManagementObject pool in QueryOptional(scope, $"SELECT PoolID, Primordial FROM Msvm_ResourcePool WHERE ResourceType = {ConnectionType}"))
        {
            using (pool)
            {
                if (!ReadBool(pool, "Primordial") && ReadString(pool, "PoolID") is { Length: > 0 } name)
                {
                    names.Add(name);
                }
            }
        }

        names.Sort(StringComparer.CurrentCultureIgnoreCase);
        return names;
    }

    /// <summary>
    /// Gets the default settings object of a resource pool. Hyper-V links it to the pool through the allocation capabilities.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="poolQuery">The query that finds the pool.</param>
    /// <param name="what">The name of the pool, for the error message.</param>
    /// <returns>The default settings. The caller must release it.</returns>
    /// <exception cref="HyperVServiceException">The pool or its default settings do not exist.</exception>
    public static ManagementObject GetPoolDefault(ManagementScope scope, string poolQuery, string what)
    {
        using ManagementObject pool = First(scope, poolQuery)
            ?? throw new HyperVServiceException($"The host has no {what}. Make sure that the host supports virtual Fibre Channel.");
        foreach (ManagementObject capabilities in pool.GetRelated("Msvm_AllocationCapabilities", "Msvm_ElementCapabilities", null, null, null, null, false, null))
        {
            using (capabilities)
            {
                foreach (ManagementObject link in capabilities.GetRelationships("Msvm_SettingsDefineCapabilities"))
                {
                    using (link)
                    {
                        if (Convert.ToUInt16(link["ValueRole"]) == DefaultValueRole && link["PartComponent"] is string path)
                        {
                            return Get(scope, path);
                        }
                    }
                }
            }
        }

        throw new HyperVServiceException($"The host has no default settings for the {what}.");
    }

    /// <summary>
    /// Reads the WWNN and the WWPN range of the host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The range, or null when the host does not have the values.</returns>
    public static FcAddressRange? ReadAddressRange(ManagementScope scope)
    {
        using ManagementObject? settings = First(scope, $"SELECT * FROM {ServiceSettingsClass}");
        if (settings is null)
        {
            return null;
        }

        string node = ReadString(settings, "CurrentWWNNAddress");
        return node.Length == 0
            ? null
            : new FcAddressRange(node, ReadString(settings, "MinimumWWPNAddress"), ReadString(settings, "MaximumWWPNAddress")).Normalized();
    }

    /// <summary>
    /// Reads the port names that the virtual Fibre Channel adapters of all virtual machines on the host use.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The WWPN values of set A and set B.</returns>
    public static List<string> ReadUsedPortNames(ManagementScope scope)
    {
        var names = new List<string>();
        foreach (ManagementObject port in QueryOptional(scope, $"SELECT VirtualPortWWPN, SecondaryWWPN FROM {PortClass}"))
        {
            using (port)
            {
                names.Add(ReadString(port, "VirtualPortWWPN"));
                names.Add(ReadString(port, "SecondaryWWPN"));
            }
        }

        names.RemoveAll(n => n.Length == 0);
        return names;
    }

    /// <summary>
    /// Reads the four world wide names of a virtual Fibre Channel adapter.
    /// </summary>
    /// <param name="port">The Msvm_SyntheticFcPortSettingData object.</param>
    /// <returns>The addresses.</returns>
    public static FcAddressSet ReadAddresses(ManagementBaseObject port) => new FcAddressSet(
        ReadString(port, "VirtualPortWWNN"), ReadString(port, "VirtualPortWWPN"), ReadString(port, "SecondaryWWNN"), ReadString(port, "SecondaryWWPN")).Normalized();

    /// <summary>
    /// Writes the four world wide names of a virtual Fibre Channel adapter.
    /// </summary>
    /// <param name="port">The Msvm_SyntheticFcPortSettingData object.</param>
    /// <param name="addresses">The addresses. They must not be automatic.</param>
    public static void WriteAddresses(ManagementBaseObject port, FcAddressSet addresses)
    {
        FcAddressSet normal = addresses.Normalized();
        Write(port, "VirtualPortWWNN", normal.NodeA);
        Write(port, "VirtualPortWWPN", normal.PortA);
        Write(port, "SecondaryWWNN", normal.NodeB);
        Write(port, "SecondaryWWPN", normal.PortB);
    }
}
