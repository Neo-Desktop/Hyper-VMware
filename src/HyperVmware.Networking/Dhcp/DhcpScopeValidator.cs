namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// Checks the DHCP settings of a network. The editor uses it before it applies the settings,
/// and the DHCP service uses it when it reads its configuration.
/// </summary>
public static class DhcpScopeValidator
{
    /// <summary>The shortest lease time, in seconds.</summary>
    public const int MinLeaseSeconds = 60;

    /// <summary>The longest lease time, in seconds (one year).</summary>
    public const int MaxLeaseSeconds = 365 * 24 * 60 * 60;

    /// <summary>The most DNS servers that the editor accepts.</summary>
    public const int MaxDnsServers = 8;

    /// <summary>
    /// Finds the problems in the DHCP settings of a network.
    /// </summary>
    /// <param name="label">The network label for the error text, for example "Switch \"NAT\"".</param>
    /// <param name="serverSubnet">The address and prefix of the host adapter. The service uses this address.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The problems, as text for the user. An empty list when the settings are correct.</returns>
    public static IReadOnlyList<string> Validate(string label, Ipv4Subnet serverSubnet, DhcpScopeSettings settings)
    {
        var errors = new List<string>();
        string Text(uint address) => Ipv4Subnet.FormatAddress(address);

        if (serverSubnet.PrefixLength is < 8 or > 30)
        {
            errors.Add($"{label}: DHCP needs a subnet with a prefix length from 8 to 30.");
            return errors;
        }

        bool startOk = CheckHostAddress(label, "the start address", settings.RangeStart, serverSubnet, errors);
        bool endOk = CheckHostAddress(label, "the end address", settings.RangeEnd, serverSubnet, errors);
        if (startOk && endOk)
        {
            if (settings.RangeStart > settings.RangeEnd)
            {
                errors.Add($"{label}: the DHCP start address {Text(settings.RangeStart)} is after the end address {Text(settings.RangeEnd)}.");
            }
            else if (serverSubnet.Address >= settings.RangeStart && serverSubnet.Address <= settings.RangeEnd)
            {
                errors.Add($"{label}: the DHCP range contains the host address {serverSubnet.AddressText}. Use a range without it.");
            }
        }

        if (settings.DefaultLeaseSeconds is < MinLeaseSeconds or > MaxLeaseSeconds
            || settings.MaxLeaseSeconds is < MinLeaseSeconds or > MaxLeaseSeconds)
        {
            errors.Add($"{label}: a DHCP lease time must be from 1 minute to 365 days.");
        }
        else if (settings.DefaultLeaseSeconds > settings.MaxLeaseSeconds)
        {
            errors.Add($"{label}: the default DHCP lease time must not be longer than the maximum lease time.");
        }

        if (settings.Router is uint router && !serverSubnet.Contains(router))
        {
            errors.Add($"{label}: the DHCP gateway {Text(router)} is not in the subnet {serverSubnet.NetworkText}.");
        }

        if (settings.DnsServers.Count > MaxDnsServers)
        {
            errors.Add($"{label}: give at most {MaxDnsServers} DNS servers.");
        }

        if (settings.DnsServers.Contains(0u))
        {
            errors.Add($"{label}: 0.0.0.0 is not a DNS server address.");
        }

        if (settings.DomainName.Length > 0 && !IsDomainName(settings.DomainName))
        {
            errors.Add($"{label}: \"{settings.DomainName}\" is not a correct DNS domain name.");
        }

        ValidateReservations(label, serverSubnet, settings, errors);
        ValidateOptions(label, settings, errors);
        return errors;
    }

    /// <summary>
    /// Gives true when a text is a DNS domain name: labels of 1 to 63 letters, digits and dashes, separated by dots.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name is correct.</returns>
    public static bool IsDomainName(string name)
    {
        if (name.Length is 0 or > 253)
        {
            return false;
        }

        foreach (string part in name.TrimEnd('.').Split('.'))
        {
            if (part.Length is 0 or > 63 || part[0] == '-' || part[^1] == '-')
            {
                return false;
            }

            foreach (char c in part)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c != '-')
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Checks that an address is a host address in the subnet.
    /// </summary>
    /// <param name="label">The network label.</param>
    /// <param name="what">The name of the field for the error text.</param>
    /// <param name="address">The address.</param>
    /// <param name="subnet">The subnet.</param>
    /// <param name="errors">The list that gets the problem.</param>
    /// <returns>True when the address is correct.</returns>
    private static bool CheckHostAddress(string label, string what, uint address, Ipv4Subnet subnet, List<string> errors)
    {
        if (!subnet.Contains(address) || address == subnet.Network || address == subnet.Broadcast)
        {
            errors.Add($"{label}: {what} {Ipv4Subnet.FormatAddress(address)} must be a host address in the subnet {subnet.NetworkText}.");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Checks the reservations: correct MAC addresses, host addresses in the subnet, and no duplicates.
    /// </summary>
    /// <param name="label">The network label.</param>
    /// <param name="subnet">The subnet of the host adapter.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="errors">The list that gets the problems.</param>
    private static void ValidateReservations(string label, Ipv4Subnet subnet, DhcpScopeSettings settings, List<string> errors)
    {
        var macs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var addresses = new HashSet<uint>();
        foreach (DhcpReservation reservation in settings.Reservations)
        {
            string mac = MacAddress.Format(reservation.MacAddress);
            if (!MacAddress.IsValid(reservation.MacAddress))
            {
                errors.Add($"{label}: the reservation MAC address \"{mac}\" is not a correct unicast MAC address.");
            }
            else if (!macs.Add(MacAddress.Normalize(reservation.MacAddress)))
            {
                errors.Add($"{label}: two reservations use the MAC address {mac}.");
            }

            if (CheckHostAddress(label, $"the reserved address for {mac}", reservation.Address, subnet, errors))
            {
                if (reservation.Address == subnet.Address)
                {
                    errors.Add($"{label}: the reservation for {mac} uses the host address {subnet.AddressText}.");
                }
                else if (!addresses.Add(reservation.Address))
                {
                    errors.Add($"{label}: two reservations use the address {Ipv4Subnet.FormatAddress(reservation.Address)}.");
                }
            }

            if (reservation.HostName.Length > 0 && !IsDomainName(reservation.HostName))
            {
                errors.Add($"{label}: \"{reservation.HostName}\" is not a correct host name.");
            }
        }
    }

    /// <summary>
    /// Checks the custom options: allowed codes, no duplicates, and values that match their format.
    /// </summary>
    /// <param name="label">The network label.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="errors">The list that gets the problems.</param>
    private static void ValidateOptions(string label, DhcpScopeSettings settings, List<string> errors)
    {
        Span<bool> used = stackalloc bool[256];
        foreach (DhcpCustomOption option in settings.Options)
        {
            if (option.Code == 0 || !DhcpOptionEncoder.IsCustomCodeAllowed(option.Code))
            {
                errors.Add($"{label}: DHCP option {option.Code} cannot be a custom option. Use the fields for the gateway, DNS and domain.");
                continue;
            }

            if (used[option.Code])
            {
                errors.Add($"{label}: DHCP option {option.Code} is in the list two times.");
            }

            used[option.Code] = true;
            if (!DhcpOptionEncoder.TryEncode(option, out _, out string? error))
            {
                errors.Add($"{label}: DHCP option {option.Code}: {error}.");
            }
        }
    }
}
