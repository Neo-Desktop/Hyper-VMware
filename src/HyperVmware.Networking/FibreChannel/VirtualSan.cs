namespace HyperVmware.Networking.FibreChannel;

/// <summary>
/// A Fibre Channel port of a host bus adapter (HBA) in the host. A virtual SAN uses one or more of these ports.
/// </summary>
/// <param name="Id">The identifier of the port: the WMI path of the Msvm_ExternalFcPort object.</param>
/// <param name="Name">The name of the adapter.</param>
/// <param name="NodeName">The world wide node name (WWNN) of the port.</param>
/// <param name="PortName">The world wide port name (WWPN) of the port.</param>
/// <param name="IsOnline">True when the port has a link to the fabric.</param>
public sealed record HostFcPort(string Id, string Name, string NodeName, string PortName, bool IsOnline)
{
    /// <summary>The text to show: the name and the port name.</summary>
    public string DisplayName => $"{Name} (WWPN {WorldWideName.Format(PortName)})";
}

/// <summary>
/// A virtual SAN: a named group of host Fibre Channel ports. A virtual Fibre Channel adapter of a virtual machine
/// connects to a virtual SAN.
/// </summary>
/// <param name="Name">The name. Hyper-V uses it as the identifier of the SAN.</param>
/// <param name="Notes">A text that Hyper-V keeps with the SAN.</param>
/// <param name="PortIds">The identifiers of the host ports of the SAN.</param>
public sealed record VirtualSan(string Name, string Notes, IReadOnlyList<string> PortIds)
{
    /// <summary>
    /// Compares the values, and the port lists by their content. The order of the ports is not important.
    /// </summary>
    /// <param name="other">The other SAN.</param>
    /// <returns>True when the values are the same.</returns>
    public bool Equals(VirtualSan? other) =>
        other is not null
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && string.Equals(Notes, other.Notes, StringComparison.Ordinal)
        && PortIds.Count == other.PortIds.Count
        && PortIds.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(other.PortIds);

    /// <summary>
    /// Gives a hash code from the name and the number of ports.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(Name, PortIds.Count);
}

/// <summary>
/// The changes that make the virtual SANs of a host equal to an edited list.
/// </summary>
/// <param name="Removed">The SANs to remove.</param>
/// <param name="Added">The SANs to make.</param>
/// <param name="Changed">The SANs with a different port list or different notes.</param>
public sealed record VirtualSanChanges(IReadOnlyList<VirtualSan> Removed, IReadOnlyList<VirtualSan> Added, IReadOnlyList<VirtualSan> Changed)
{
    /// <summary>True when there are no changes.</summary>
    public bool IsEmpty => Removed.Count == 0 && Added.Count == 0 && Changed.Count == 0;

    /// <summary>
    /// Compares the SANs of the host with the edited list. The name is the identifier, so a renamed SAN is a removal and an addition.
    /// </summary>
    /// <param name="original">The SANs that the host has.</param>
    /// <param name="edited">The SANs after the edit.</param>
    /// <returns>The changes.</returns>
    public static VirtualSanChanges Compare(IReadOnlyList<VirtualSan> original, IReadOnlyList<VirtualSan> edited)
    {
        var before = new Dictionary<string, VirtualSan>(original.Count, StringComparer.OrdinalIgnoreCase);
        foreach (VirtualSan san in original)
        {
            before[san.Name] = san;
        }

        var added = new List<VirtualSan>();
        var changed = new List<VirtualSan>();
        foreach (VirtualSan san in edited)
        {
            if (before.Remove(san.Name, out VirtualSan? old))
            {
                if (!old.Equals(san))
                {
                    changed.Add(san);
                }
            }
            else
            {
                added.Add(san);
            }
        }

        return new VirtualSanChanges(before.Values.ToList(), added, changed);
    }
}

/// <summary>
/// Checks the virtual SANs before the editor sends them to the host.
/// </summary>
public static class VirtualSanValidator
{
    /// <summary>The longest name that the editor accepts.</summary>
    public const int MaxNameLength = 100;

    /// <summary>
    /// Finds the problems in a list of virtual SANs.
    /// </summary>
    /// <param name="sans">The SANs after the edit.</param>
    /// <param name="ports">The Fibre Channel ports of the host.</param>
    /// <returns>The problems, as text for the user. Empty when the list is correct.</returns>
    public static IReadOnlyList<string> Validate(IReadOnlyList<VirtualSan> sans, IReadOnlyList<HostFcPort> ports)
    {
        var errors = new List<string>();
        var known = ports.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (VirtualSan san in sans)
        {
            string name = san.Name.Trim();
            string label = name.Length == 0 ? "A virtual SAN" : $"Virtual SAN \"{name}\"";
            if (name.Length == 0)
            {
                errors.Add("Type a name for each virtual SAN.");
            }
            else if (name.Length > MaxNameLength)
            {
                errors.Add($"{label}: the name can have at most {MaxNameLength} characters.");
            }
            else if (name.IndexOfAny(['\\', '/', '"', '\'', '*', '?']) >= 0)
            {
                errors.Add($"{label}: the name cannot contain \\ / \" ' * or ?.");
            }
            else if (!names.Add(name))
            {
                errors.Add($"{label}: two virtual SANs cannot have the same name.");
            }

            if (san.PortIds.Count == 0)
            {
                errors.Add($"{label}: select one or more Fibre Channel ports.");
            }

            foreach (string port in san.PortIds)
            {
                if (!known.Contains(port))
                {
                    errors.Add($"{label}: a selected Fibre Channel port is not on the host.");
                }
                else if (owners.TryGetValue(port, out string? owner))
                {
                    errors.Add($"{label}: a port can be in only one virtual SAN. \"{owner}\" also uses it.");
                }
                else
                {
                    owners[port] = name;
                }
            }
        }

        return errors;
    }
}
