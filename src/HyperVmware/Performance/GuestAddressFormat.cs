using System.Net;
using System.Net.Sockets;

namespace HyperVmware.Performance;

/// <summary>
/// Selects and sorts the IP addresses that a guest reports, for the summary page.
/// </summary>
public static class GuestAddressFormat
{
    /// <summary>
    /// Selects the addresses to show. IPv4 addresses come first, then IPv6 addresses. Each group keeps the order of the guest.
    /// Loopback addresses, link-local IPv6 addresses, duplicates and text that is not an address are removed.
    /// </summary>
    /// <param name="addresses">The addresses as the guest reports them.</param>
    /// <returns>The addresses to show, in order.</returns>
    public static IReadOnlyList<string> Select(IEnumerable<string>? addresses)
    {
        if (addresses is null)
        {
            return Array.Empty<string>();
        }

        var v4 = new List<string>();
        var v6 = new List<string>();
        var seen = new HashSet<IPAddress>();
        foreach (string text in addresses)
        {
            if (!IPAddress.TryParse(text?.Trim(), out IPAddress? address)
                || IPAddress.IsLoopback(address)
                || address.IsIPv6LinkLocal
                || address.Equals(IPAddress.Any)
                || address.Equals(IPAddress.IPv6Any)
                || !seen.Add(address))
            {
                continue;
            }

            (address.AddressFamily == AddressFamily.InterNetwork ? v4 : v6).Add(address.ToString());
        }

        v4.AddRange(v6);
        return v4;
    }

    /// <summary>
    /// Gives the addresses as one line, for example "192.168.1.20, 2001:db8::20".
    /// </summary>
    /// <param name="addresses">The addresses as the guest reports them.</param>
    /// <param name="empty">The text when there is no address to show.</param>
    /// <returns>The text.</returns>
    public static string Text(IEnumerable<string>? addresses, string empty)
    {
        IReadOnlyList<string> selected = Select(addresses);
        return selected.Count == 0 ? empty : string.Join(", ", selected);
    }
}
