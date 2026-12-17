using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace HyperVmware.Usb;

/// <summary>
/// One IP address of a network adapter of this computer.
/// </summary>
/// <param name="Address">The address.</param>
/// <param name="PrefixLength">The subnet prefix length, for example 24 for 255.255.255.0.</param>
/// <param name="InterfaceName">The adapter name, for example "vEthernet (Default Switch)".</param>
public sealed record HostInterfaceAddress(IPAddress Address, int PrefixLength, string InterfaceName)
{
    /// <summary>True when the adapter is a Hyper-V host adapter of a virtual switch ("vEthernet (...)").</summary>
    public bool IsHyperVSwitch => InterfaceName.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives true when an address is in the subnet of this address.
    /// </summary>
    /// <param name="other">The address to check.</param>
    /// <returns>True when both addresses have the same family and the same first <see cref="PrefixLength"/> bits.</returns>
    public bool Contains(IPAddress other)
    {
        IPAddress a = UsbDevice.Normalize(Address);
        IPAddress b = UsbDevice.Normalize(other);
        if (a.AddressFamily != b.AddressFamily || PrefixLength <= 0)
        {
            return false;
        }

        Span<byte> x = stackalloc byte[16];
        Span<byte> y = stackalloc byte[16];
        if (!a.TryWriteBytes(x, out int length) || !b.TryWriteBytes(y, out _))
        {
            return false;
        }

        int bits = Math.Min(PrefixLength, length * 8);
        int whole = bits / 8;
        if (!x[..whole].SequenceEqual(y[..whole]))
        {
            return false;
        }

        int rest = bits % 8;
        if (rest == 0)
        {
            return true;
        }

        int mask = 0xFF << (8 - rest) & 0xFF;
        return (x[whole] & mask) == (y[whole] & mask);
    }
}

/// <summary>
/// Selects the address of this computer that a guest uses to reach the USB/IP server.
/// </summary>
/// <remarks>
/// The best address is in the same subnet as an address of the guest. For example, a guest on the "Default Switch"
/// reaches the host through the "vEthernet (Default Switch)" adapter. When no subnet matches, Hyper-V switch adapters
/// come first, then the other adapters. IPv4 comes before IPv6. Loopback and link-local addresses are not used.
/// </remarks>
public static class HostAddressSelector
{
    /// <summary>
    /// Sorts the candidate addresses, best first.
    /// </summary>
    /// <param name="hostAddresses">The addresses of this computer.</param>
    /// <param name="guestAddresses">The addresses of the guest. Empty when they are not known.</param>
    /// <returns>The usable host addresses, best first. Each address occurs one time.</returns>
    public static IReadOnlyList<HostInterfaceAddress> Rank(IEnumerable<HostInterfaceAddress> hostAddresses, IReadOnlyCollection<IPAddress> guestAddresses)
    {
        ArgumentNullException.ThrowIfNull(hostAddresses);
        ArgumentNullException.ThrowIfNull(guestAddresses);

        var seen = new HashSet<IPAddress>();
        var usable = new List<(HostInterfaceAddress Item, int Score, int Order)>();
        int order = 0;
        foreach (HostInterfaceAddress item in hostAddresses)
        {
            if (!IsUsable(item.Address) || !seen.Add(UsbDevice.Normalize(item.Address)))
            {
                continue;
            }

            usable.Add((item, Score(item, guestAddresses), order++));
        }

        // A stable sort: a higher score first, then the order of the adapters.
        usable.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Order.CompareTo(b.Order));
        return usable.ConvertAll(u => u.Item);
    }

    /// <summary>
    /// Reads the IP addresses of the network adapters of this computer that are up.
    /// </summary>
    /// <returns>The addresses, in the order that the operating system gives.</returns>
    public static IReadOnlyList<HostInterfaceAddress> ReadLocalAddresses()
    {
        var result = new List<HostInterfaceAddress>();
        foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up
                || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            foreach (UnicastIPAddressInformation unicast in adapter.GetIPProperties().UnicastAddresses)
            {
                result.Add(new HostInterfaceAddress(unicast.Address, unicast.PrefixLength, adapter.Name));
            }
        }

        return result;
    }

    /// <summary>
    /// Gives true when a guest can use the address: not loopback, not link-local, not multicast and not "any".
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>True when the address is usable.</returns>
    internal static bool IsUsable(IPAddress address)
    {
        address = UsbDevice.Normalize(address);
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            address.TryWriteBytes(b, out _);

            // 169.254.0.0/16 is link-local. 224.0.0.0/4 and higher are multicast and reserved.
            return !(b[0] == 169 && b[1] == 254) && b[0] < 224;
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            && !address.IsIPv6LinkLocal && !address.IsIPv6Multicast && !address.IsIPv6SiteLocal;
    }

    /// <summary>
    /// Gives the rank of one host address. A higher number is better.
    /// </summary>
    /// <param name="item">The host address.</param>
    /// <param name="guestAddresses">The guest addresses.</param>
    /// <returns>The score.</returns>
    private static int Score(HostInterfaceAddress item, IReadOnlyCollection<IPAddress> guestAddresses)
    {
        int score = 0;
        foreach (IPAddress guest in guestAddresses)
        {
            if (item.Contains(guest))
            {
                // A longer prefix is a more exact match.
                score = Math.Max(score, 1000 + item.PrefixLength);
            }
        }

        if (item.IsHyperVSwitch)
        {
            score += 100;
        }

        if (UsbDevice.Normalize(item.Address).AddressFamily == AddressFamily.InterNetwork)
        {
            score += 10;
        }

        return score;
    }
}
