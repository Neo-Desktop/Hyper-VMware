namespace HyperVmware.Networking;

/// <summary>
/// The parts of a switch configuration that are different between two versions.
/// The service uses these flags to do only the necessary host operations.
/// </summary>
[Flags]
public enum SwitchChanges
{
    /// <summary>No change.</summary>
    None = 0,

    /// <summary>The switch name changed.</summary>
    Name = 1 << 0,

    /// <summary>The notes changed.</summary>
    Notes = 1 << 1,

    /// <summary>The switch ports changed: the type, the physical adapter or the host connection.</summary>
    Ports = 1 << 2,

    /// <summary>The VLAN ID of the host adapter changed.</summary>
    ManagementVlan = 1 << 3,

    /// <summary>The IPv4 address of the host adapter changed.</summary>
    HostAddress = 1 << 4,

    /// <summary>The Windows NAT object must be made, removed or made again.</summary>
    Nat = 1 << 5,

    /// <summary>The NAT port forwarding rules changed.</summary>
    PortForwards = 1 << 6,

    /// <summary>
    /// A setting changed that Hyper-V accepts only when it makes the switch (SR-IOV, bandwidth mode or Switch Embedded Teaming).
    /// </summary>
    CreationOnly = 1 << 7,

    /// <summary>The members or the load balancing algorithm of a SET team changed.</summary>
    Team = 1 << 8,

    /// <summary>The state or the order of the switch extensions changed.</summary>
    Extensions = 1 << 9,

    /// <summary>The DHCP settings changed, or the host address that the DHCP service uses changed.</summary>
    Dhcp = 1 << 10,
}

/// <summary>
/// Compares two versions of a switch configuration.
/// </summary>
public static class SwitchDiff
{
    /// <summary>
    /// Finds the parts of a switch that changed.
    /// </summary>
    /// <param name="original">The configuration that the host has now.</param>
    /// <param name="updated">The configuration that the user wants.</param>
    /// <returns>The changed parts. <see cref="SwitchChanges.None"/> when the two versions are the same.</returns>
    public static SwitchChanges Compare(VirtualSwitch original, VirtualSwitch updated)
    {
        var changes = SwitchChanges.None;

        if (!string.Equals(original.Name, updated.Name, StringComparison.Ordinal))
        {
            changes |= SwitchChanges.Name;
        }

        if (!string.Equals(Normalize(original.Notes), Normalize(updated.Notes), StringComparison.Ordinal))
        {
            changes |= SwitchChanges.Notes;
        }

        bool wasConnectedToHost = original.HasHostAdapter;
        bool isConnectedToHost = updated.HasHostAdapter;
        bool wasExternal = original.Type == SwitchType.External;
        bool isExternal = updated.Type == SwitchType.External;
        bool team = isExternal && wasExternal && original.EmbeddedTeaming && updated.EmbeddedTeaming;
        if (wasConnectedToHost != isConnectedToHost
            || wasExternal != isExternal
            || (isExternal && !team && !string.Equals(original.ExternalAdapterId, updated.ExternalAdapterId, StringComparison.OrdinalIgnoreCase)))
        {
            changes |= SwitchChanges.Ports;
        }

        if (team && (original.LoadBalancing != updated.LoadBalancing || !SameMembers(original.AllAdapterIds(), updated.AllAdapterIds())))
        {
            // A team keeps its switch; the service adds and removes the member ports.
            changes |= SwitchChanges.Team;
        }

        int? oldVlan = wasConnectedToHost ? original.ManagementVlanId : null;
        int? newVlan = isConnectedToHost ? updated.ManagementVlanId : null;
        if (oldVlan != newVlan || (isConnectedToHost && (changes & SwitchChanges.Ports) != 0 && newVlan is not null))
        {
            // A new host adapter does not have the old VLAN setting, so set it again.
            changes |= SwitchChanges.ManagementVlan;
        }

        Ipv4Subnet? oldAddress = wasConnectedToHost ? original.Subnet : null;
        Ipv4Subnet? newAddress = isConnectedToHost ? updated.Subnet : null;
        bool hostAdapterRenewed = (changes & SwitchChanges.Ports) != 0;
        if (oldAddress != newAddress || (hostAdapterRenewed && newAddress is not null))
        {
            // A new host adapter does not have the old address, so set it again.
            changes |= SwitchChanges.HostAddress;
        }

        bool wasNat = original.Type == SwitchType.Nat;
        bool isNat = updated.Type == SwitchType.Nat;
        if (wasNat != isNat || (isNat && original.Subnet?.NetworkText != updated.Subnet?.NetworkText))
        {
            changes |= SwitchChanges.Nat;
        }

        if (isNat && ((changes & SwitchChanges.Nat) != 0 || !SameRules(original.PortForwards, updated.PortForwards)))
        {
            changes |= SwitchChanges.PortForwards;
        }

        if (original.IovEnabled != updated.IovEnabled
            || original.BandwidthMode != updated.BandwidthMode
            || (isExternal && original.EmbeddedTeaming != updated.EmbeddedTeaming))
        {
            changes |= SwitchChanges.CreationOnly;
        }

        if (!SwitchExtensionRules.Same(original.Extensions, updated.Extensions))
        {
            changes |= SwitchChanges.Extensions;
        }

        if (!Equals(original.Dhcp, updated.Dhcp)
            || (updated.Dhcp is not null && (oldAddress != newAddress || (changes & SwitchChanges.Name) != 0)))
        {
            // The service listens on the host address and logs the switch name, so it needs both.
            changes |= SwitchChanges.Dhcp;
        }

        return changes;
    }

    /// <summary>
    /// Compares two lists of adapter identifiers. The order is not compared.
    /// </summary>
    /// <param name="a">The first list.</param>
    /// <param name="b">The second list.</param>
    /// <returns>True when both lists have the same adapters.</returns>
    public static bool SameMembers(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Count == b.Count && a.All(id => b.Contains(id, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Compares two lists of port forwarding rules. The order and the descriptions are not compared.
    /// </summary>
    /// <param name="a">The first list.</param>
    /// <param name="b">The second list.</param>
    /// <returns>True when both lists have the same rules.</returns>
    public static bool SameRules(IReadOnlyList<PortForward> a, IReadOnlyList<PortForward> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        // The lists are short (a few rules), so a quadratic compare is faster than a hash set.
        foreach (PortForward rule in a)
        {
            bool found = false;
            foreach (PortForward other in b)
            {
                if (rule.SameRule(other))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Makes line ends the same, so that a notes text from WMI and from a text box compare correctly.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with "\n" line ends and no space at the end.</returns>
    private static string Normalize(string? text) =>
        (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();
}
