using HyperVmware.Networking.Dhcp;

namespace HyperVmware.Networking;

/// <summary>
/// Checks a switch configuration before the editor sends it to the host.
/// </summary>
public static class SwitchValidator
{
    /// <summary>The lowest VLAN ID that Hyper-V accepts.</summary>
    public const int MinVlanId = 1;

    /// <summary>The highest VLAN ID that Hyper-V accepts.</summary>
    public const int MaxVlanId = 4094;

    /// <summary>The most physical adapters in a Switch Embedded Teaming team.</summary>
    public const int MaxTeamMembers = 8;

    /// <summary>
    /// Finds the problems in one switch configuration.
    /// </summary>
    /// <param name="candidate">The switch to check.</param>
    /// <param name="others">The other switches that will exist on the host. The method uses them to find conflicts.</param>
    /// <returns>The problems, as text for the user. An empty list when the configuration is correct.</returns>
    public static IReadOnlyList<string> Validate(VirtualSwitch candidate, IEnumerable<VirtualSwitch> others)
    {
        var errors = new List<string>();
        string label = string.IsNullOrWhiteSpace(candidate.Name) ? "The new switch" : $"Switch \"{candidate.Name}\"";

        if (string.IsNullOrWhiteSpace(candidate.Name))
        {
            errors.Add("Type a name for the switch.");
        }
        else if (candidate.Name.IndexOfAny(['\\', '/', '"', '\'']) >= 0)
        {
            errors.Add($"{label}: the name cannot contain \\ / \" or '.");
        }

        foreach (VirtualSwitch other in others)
        {
            if (ReferenceEquals(other, candidate) || (!candidate.IsNew && other.Id == candidate.Id))
            {
                continue;
            }

            if (string.Equals(other.Name.Trim(), candidate.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"{label}: an other switch has the same name.");
            }

            if (candidate.Type == SwitchType.External
                && other.Type == SwitchType.External
                && candidate.AllAdapterIds().Any(id => other.AllAdapterIds().Contains(id, StringComparer.OrdinalIgnoreCase)))
            {
                errors.Add($"{label}: switch \"{other.Name}\" uses the same physical adapter.");
            }

            if (candidate.HasHostAdapter && other.HasHostAdapter
                && candidate.Subnet is { } mine && other.Subnet is { } theirs
                && candidate.Type != SwitchType.External && other.Type != SwitchType.External
                && mine.Overlaps(theirs))
            {
                errors.Add($"{label}: the subnet {mine.NetworkText} overlaps the subnet of switch \"{other.Name}\".");
            }
        }

        switch (candidate.Type)
        {
            case SwitchType.External when string.IsNullOrEmpty(candidate.ExternalAdapterId):
                errors.Add($"{label}: select a physical network adapter.");
                break;
            case SwitchType.Nat when candidate.Subnet is null:
                errors.Add($"{label}: a NAT switch must have a subnet and a gateway address.");
                break;
        }

        if (candidate.Subnet is { } subnet && candidate.HasHostAdapter)
        {
            if (subnet.PrefixLength is < 8 or > 30)
            {
                errors.Add($"{label}: the subnet mask must have a prefix length from 8 to 30.");
            }
            else if (!subnet.IsHostAddress)
            {
                errors.Add($"{label}: {subnet.AddressText} is the network or broadcast address. Use a host address, for example {Ipv4Subnet.FormatAddress(subnet.Network + 1)}.");
            }
        }

        if (candidate.ManagementVlanId is int vlan)
        {
            if (!candidate.HasHostAdapter)
            {
                errors.Add($"{label}: a VLAN for the host needs a host virtual adapter.");
            }
            else if (vlan is < MinVlanId or > MaxVlanId)
            {
                errors.Add($"{label}: the VLAN ID must be from {MinVlanId} to {MaxVlanId}.");
            }
        }

        if (candidate.Type == SwitchType.Nat)
        {
            ValidatePortForwards(candidate, label, errors);
        }

        ValidateTeam(candidate, label, errors);
        errors.AddRange(SwitchExtensionRules.Validate(label, candidate.Extensions));
        ValidateDhcp(candidate, label, errors);
        return errors;
    }

    /// <summary>
    /// Checks the Switch Embedded Teaming settings: only for an external switch, at most eight members, no duplicates.
    /// </summary>
    /// <param name="candidate">The switch.</param>
    /// <param name="label">The switch label for the error text.</param>
    /// <param name="errors">The list that gets the problems.</param>
    private static void ValidateTeam(VirtualSwitch candidate, string label, List<string> errors)
    {
        if (!candidate.EmbeddedTeaming)
        {
            return;
        }

        if (candidate.Type != SwitchType.External)
        {
            errors.Add($"{label}: only a bridged (external) switch can use Switch Embedded Teaming.");
            return;
        }

        IReadOnlyList<string> members = candidate.AllAdapterIds();
        if (members.Count > MaxTeamMembers)
        {
            errors.Add($"{label}: a team can have at most {MaxTeamMembers} physical adapters.");
        }

        if (members.Distinct(StringComparer.OrdinalIgnoreCase).Count() != members.Count)
        {
            errors.Add($"{label}: a physical adapter is in the team two times.");
        }
    }

    /// <summary>
    /// Checks the DHCP settings: only for NAT and host-only switches with a host address.
    /// </summary>
    /// <param name="candidate">The switch.</param>
    /// <param name="label">The switch label for the error text.</param>
    /// <param name="errors">The list that gets the problems.</param>
    private static void ValidateDhcp(VirtualSwitch candidate, string label, List<string> errors)
    {
        if (candidate.Dhcp is not { } dhcp)
        {
            return;
        }

        if (!candidate.SupportsDhcp)
        {
            errors.Add($"{label}: only NAT and host-only networks can use the DHCP service.");
        }
        else if (candidate.Subnet is not { } subnet)
        {
            errors.Add($"{label}: the DHCP service needs a host IP address and a subnet mask.");
        }
        else
        {
            errors.AddRange(DhcpScopeValidator.Validate(label, subnet, dhcp));
        }
    }

    /// <summary>
    /// Checks the NAT port forwarding rules of a switch.
    /// </summary>
    /// <param name="candidate">The NAT switch.</param>
    /// <param name="label">The switch label for the error text.</param>
    /// <param name="errors">The list that gets the problems.</param>
    private static void ValidatePortForwards(VirtualSwitch candidate, string label, List<string> errors)
    {
        var used = new HashSet<(ForwardProtocol, int)>();
        foreach (PortForward rule in candidate.PortForwards)
        {
            string ruleLabel = $"{label}, rule {rule.Protocol.ToString().ToUpperInvariant()} {rule.ExternalPort}";

            if (rule.ExternalPort is < 1 or > 65535 || rule.InternalPort is < 1 or > 65535)
            {
                errors.Add($"{ruleLabel}: a port must be from 1 to 65535.");
            }

            if (!Ipv4Subnet.TryParseAddress(rule.InternalAddress, out uint address))
            {
                errors.Add($"{ruleLabel}: \"{rule.InternalAddress}\" is not a correct IPv4 address.");
            }
            else if (candidate.Subnet is { } subnet && !subnet.Contains(address))
            {
                errors.Add($"{ruleLabel}: the address {rule.InternalAddress} is not in the subnet {subnet.NetworkText}.");
            }

            if (!used.Add((rule.Protocol, rule.ExternalPort)))
            {
                errors.Add($"{ruleLabel}: an other rule uses the same host port.");
            }
        }
    }
}
