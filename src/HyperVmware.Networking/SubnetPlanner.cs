namespace HyperVmware.Networking;

/// <summary>
/// Finds a free private subnet for a new NAT or host-only switch, as VMware Workstation does for a new VMnet.
/// </summary>
public static class SubnetPlanner
{
    /// <summary>The 192.168.0.0/16 private range as a 32-bit number.</summary>
    private const uint PrivateBase = (192u << 24) | (168u << 16);

    /// <summary>
    /// Gives the first 192.168.N.1/24 subnet, with N from 100 to 254 and then from 0 to 99, that does not
    /// overlap a subnet in use. The address is the first host address (the gateway).
    /// </summary>
    /// <param name="inUse">The subnets that are in use.</param>
    /// <returns>The free subnet, or null when all candidates are in use.</returns>
    public static Ipv4Subnet? SuggestFree(IEnumerable<Ipv4Subnet> inUse)
    {
        Ipv4Subnet[] used = inUse.ToArray();
        for (uint i = 0; i < 255; i++)
        {
            uint third = (100 + i) % 255;
            var candidate = new Ipv4Subnet(PrivateBase | (third << 8) | 1u, 24);
            bool free = true;
            foreach (Ipv4Subnet subnet in used)
            {
                if (subnet.Overlaps(candidate))
                {
                    free = false;
                    break;
                }
            }

            if (free)
            {
                return candidate;
            }
        }

        return null;
    }
}
