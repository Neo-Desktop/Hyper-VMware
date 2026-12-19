using System.Management;
using HyperVmware.Networking;

namespace HyperVmware.Services;

/// <summary>
/// The host-wide parts of the WMI network service: the capabilities, the MAC address range, the switch extensions
/// and the Switch Embedded Teaming settings.
/// </summary>
/// <remarks>
/// The class names and properties follow the Hyper-V WMI v2 documentation: Msvm_EthernetSwitchExtension (ExtensionType,
/// EnabledState, RequestStateChange), Msvm_VirtualEthernetSwitchSettingData (ExtensionOrder, TeamingEnabled),
/// Msvm_VirtualEthernetSwitchNicTeamingSettingData (TeamingMode, LoadBalancingAlgorithm) and
/// Msvm_VirtualSystemManagementServiceSettingData (MinimumMacAddress, MaximumMacAddress).
/// </remarks>
public sealed partial class WmiNetworkService
{
    private const string ExtensionClass = "Msvm_EthernetSwitchExtension";
    private const string TeamingSettingClass = "Msvm_VirtualEthernetSwitchNicTeamingSettingData";
    private const string ManagementSettingsClass = "Msvm_VirtualSystemManagementServiceSettingData";
    private const string ManagementServiceClass = "Msvm_VirtualSystemManagementService";
    private const ushort StateEnabled = 2;
    private const ushort StateDisabled = 3;

    private NetworkCapabilities? _capabilities;

    /// <inheritdoc />
    public override Task<NetworkCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
        Run("read the network features", () =>
        {
            // One probe for each class, one time for each connection.
            _capabilities ??= new NetworkCapabilities(
                EmbeddedTeaming: ClassHasProperty("Msvm_VirtualEthernetSwitchSettingData", "TeamingEnabled"),
                Extensions: ClassHasProperty(ExtensionClass, "ExtensionType"),
                DhcpUnavailableReason: DhcpUnavailableReason);
            return _capabilities;
        }, cancellationToken);

    /// <inheritdoc />
    public override Task<MacAddressRange> GetMacAddressRangeAsync(CancellationToken cancellationToken = default) =>
        Run("read the MAC address range", () =>
        {
            using ManagementObject settings = WmiSession.First(Scope, $"SELECT * FROM {ManagementSettingsClass}")
                ?? throw new HyperVServiceException("The host has no virtual system management settings.");
            return MacAddressRange.FromText(settings["MinimumMacAddress"] as string, settings["MaximumMacAddress"] as string);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task SetMacAddressRangeCoreAsync(MacAddressRange range, CancellationToken cancellationToken) =>
        Run("change the MAC address range", () =>
        {
            using ManagementObject settings = WmiSession.First(Scope, $"SELECT * FROM {ManagementSettingsClass}")
                ?? throw new HyperVServiceException("The host has no virtual system management settings.");
            settings["MinimumMacAddress"] = range.Minimum;
            settings["MaximumMacAddress"] = range.Maximum;
            string text = settings.GetText(TextFormat.WmiDtd20);

            using ManagementObject service = WmiSession.First(Scope, $"SELECT * FROM {ManagementServiceClass}")
                ?? throw new HyperVServiceException("The host has no virtual system management service.");
            _session.InvokeAndWait(service, "ModifyServiceSettings", input => input["SettingData"] = text, cancellationToken).Dispose();
        }, cancellationToken);

    /// <summary>
    /// Gives true when an object has a property. Older hosts do not have some properties, for example TeamingEnabled.
    /// </summary>
    /// <param name="item">The object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>True when the property exists.</returns>
    private static bool HasProperty(ManagementBaseObject item, string name)
    {
        foreach (PropertyData property in item.Properties)
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives true when a WMI class exists on the host and has a property.
    /// </summary>
    /// <param name="className">The class name.</param>
    /// <param name="property">The property name.</param>
    /// <returns>True when the class and the property exist.</returns>
    private bool ClassHasProperty(string className, string property)
    {
        try
        {
            using var item = new ManagementClass(Scope, new ManagementPath(className), null);
            item.Get();
            return HasProperty(item, property);
        }
        catch (ManagementException)
        {
            // The class is not there: an older Windows version.
            return false;
        }
    }

    /// <summary>
    /// Reads the load balancing algorithm of a SET switch.
    /// </summary>
    /// <param name="settings">The switch settings.</param>
    /// <returns>The algorithm. Dynamic when the switch has no teaming setting.</returns>
    private static TeamLoadBalancing ReadLoadBalancing(ManagementObject settings)
    {
        using ManagementObject? teaming = WmiSession.FirstRelated(settings, TeamingSettingClass);
        uint value = teaming is null ? (uint)TeamLoadBalancing.Dynamic : WmiSession.ToUInt32(teaming["LoadBalancingAlgorithm"]);
        return value == (uint)TeamLoadBalancing.HyperVPort ? TeamLoadBalancing.HyperVPort : TeamLoadBalancing.Dynamic;
    }

    /// <summary>
    /// Sets the load balancing algorithm of a SET switch. The method changes the teaming setting, or adds it when the switch has none.
    /// </summary>
    /// <param name="switchId">The switch GUID.</param>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    private void SetTeaming(string switchId, TeamLoadBalancing algorithm, CancellationToken cancellationToken)
    {
        using ManagementObject vswitch = GetSwitch(switchId);
        using ManagementObject settings = WmiSession.FirstRelated(vswitch, "Msvm_VirtualEthernetSwitchSettingData")
            ?? throw new HyperVServiceException("The switch has no settings.");
        using ManagementObject service = SwitchService();
        using ManagementObject? existing = WmiSession.FirstRelated(settings, TeamingSettingClass);

        if (existing is not null)
        {
            existing["LoadBalancingAlgorithm"] = (uint)algorithm;
            string text = existing.GetText(TextFormat.WmiDtd20);
            _session.InvokeAndWait(service, "ModifyFeatureSettings", input => input["FeatureSettings"] = new[] { text }, cancellationToken).Dispose();
            return;
        }

        using var teamingClass = new ManagementClass(Scope, new ManagementPath(TeamingSettingClass), null);
        using ManagementObject data = teamingClass.CreateInstance();
        data["TeamingMode"] = 0u;
        data["LoadBalancingAlgorithm"] = (uint)algorithm;
        string feature = data.GetText(TextFormat.WmiDtd20);
        string target = settings.Path.Path;
        _session.InvokeAndWait(service, "AddFeatureSettings", input =>
        {
            input["AffectedConfiguration"] = target;
            input["FeatureSettings"] = new[] { feature };
        }, cancellationToken).Dispose();
    }

    /// <summary>
    /// Reads the extensions of a switch, in the order of ExtensionOrder. Extensions that are not in that list come last.
    /// </summary>
    /// <param name="switchId">The switch GUID.</param>
    /// <param name="settings">The switch settings.</param>
    /// <returns>The extensions. Empty when the host does not show extensions.</returns>
    private IReadOnlyList<SwitchExtension> ReadExtensions(string switchId, ManagementObject settings)
    {
        var found = new List<SwitchExtension>();
        try
        {
            string wql = $"SELECT * FROM {ExtensionClass} WHERE SystemName = '{WmiSession.EscapeWql(switchId)}'";
            foreach (ManagementObject item in WmiSession.Query(Scope, wql))
            {
                using (item)
                {
                    if (item["Name"] is not string id)
                    {
                        continue;
                    }

                    found.Add(new SwitchExtension(
                        id,
                        item["ElementName"] as string ?? id,
                        item["Vendor"] as string ?? string.Empty,
                        item["Version"] as string ?? string.Empty,
                        ToKind(item["ExtensionType"]),
                        WmiSession.ToUInt16(item["EnabledState"]) == StateEnabled));
                }
            }
        }
        catch (ManagementException)
        {
            // An older host without the extension class.
            return Array.Empty<SwitchExtension>();
        }

        string[] order = HasProperty(settings, "ExtensionOrder") && settings["ExtensionOrder"] is string[] entries ? entries : [];
        return found
            .OrderBy(e => PositionIn(order, e.Id))
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Turns extensions on or off and changes their order, as the updated switch has them.
    /// </summary>
    /// <param name="original">The switch as the host has it.</param>
    /// <param name="updated">The switch as the user wants it.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    private void ApplyExtensions(VirtualSwitch original, VirtualSwitch updated, CancellationToken cancellationToken)
    {
        // Turn off first, so that two forwarding extensions are never on together.
        foreach (SwitchExtension extension in SwitchExtensionRules.StateChanges(original.Extensions, updated.Extensions).OrderBy(e => e.Enabled))
        {
            string wql = $"SELECT * FROM {ExtensionClass} WHERE SystemName = '{WmiSession.EscapeWql(updated.Id)}' AND Name = '{WmiSession.EscapeWql(extension.Id)}'";
            using ManagementObject item = WmiSession.First(Scope, wql)
                ?? throw new HyperVServiceException($"The extension \"{extension.Name}\" is not bound to the switch.");
            ushort state = extension.Enabled ? StateEnabled : StateDisabled;
            _session.InvokeAndWait(item, "RequestStateChange", input => input["RequestedState"] = state, cancellationToken).Dispose();
        }

        if (SwitchExtensionRules.SameOrder(original.Extensions, updated.Extensions))
        {
            return;
        }

        using ManagementObject vswitch = GetSwitch(updated.Id);
        using ManagementObject settings = WmiSession.FirstRelated(vswitch, "Msvm_VirtualEthernetSwitchSettingData")
            ?? throw new HyperVServiceException($"Switch \"{updated.Name}\" has no settings.");
        if (settings["ExtensionOrder"] is not string[] entries)
        {
            throw new HyperVServiceException($"Switch \"{updated.Name}\": the host does not let you change the extension order.");
        }

        // Keep the entries of the host (embedded instances or references) and change only their order.
        string[] wanted = updated.Extensions.Select(e => e.Id).ToArray();
        string[] reordered = entries.OrderBy(entry => PositionOf(wanted, entry)).ToArray();
        settings["ExtensionOrder"] = reordered;
        string text = settings.GetText(TextFormat.WmiDtd20);
        using ManagementObject service = SwitchService();
        _session.InvokeAndWait(service, "ModifySystemSettings", input => input["SystemSettings"] = text, cancellationToken).Dispose();
    }

    /// <summary>
    /// Finds the position of an extension in the ExtensionOrder entries. An entry contains the extension name.
    /// </summary>
    /// <param name="order">The entries.</param>
    /// <param name="id">The extension name.</param>
    /// <returns>The position, or <see cref="int.MaxValue"/> when the extension is not in the list.</returns>
    private static int PositionIn(string[] order, string id)
    {
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i].Contains(id, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    /// <summary>
    /// Finds the extension of an ExtensionOrder entry in a list of extension names.
    /// </summary>
    /// <param name="ids">The extension names, in the wanted order.</param>
    /// <param name="entry">The entry, which contains one extension name.</param>
    /// <returns>The position, or <see cref="int.MaxValue"/> when no name matches.</returns>
    private static int PositionOf(string[] ids, string entry)
    {
        for (int i = 0; i < ids.Length; i++)
        {
            if (entry.Contains(ids[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    /// <summary>
    /// Changes the WMI ExtensionType value to the extension type.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The type. Unknown for a value that is not known.</returns>
    private static SwitchExtensionKind ToKind(object? value)
    {
        int number = value is null ? 0 : Convert.ToInt32(value);
        return Enum.IsDefined(typeof(SwitchExtensionKind), number) ? (SwitchExtensionKind)number : SwitchExtensionKind.Unknown;
    }
}
