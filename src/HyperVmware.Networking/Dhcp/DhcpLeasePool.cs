using System.Numerics;
using System.Text.Json.Serialization;

namespace HyperVmware.Networking.Dhcp;

/// <summary>
/// The state of a lease.
/// </summary>
public enum DhcpLeaseState
{
    /// <summary>The server offered the address. The client did not request it yet.</summary>
    Offered,

    /// <summary>The client has the address.</summary>
    Bound,

    /// <summary>A client told that an other device uses the address. The address is blocked for some time.</summary>
    Declined,
}

/// <summary>
/// One lease, as the service saves it and as the editor shows it.
/// </summary>
/// <param name="MacAddress">The MAC address of the client as a 48-bit number. Zero for a declined address.</param>
/// <param name="Address">The address.</param>
/// <param name="ExpiresUtc">The time when the lease ends.</param>
/// <param name="State">The state.</param>
public sealed record DhcpLease(
    ulong MacAddress,
    [property: JsonConverter(typeof(Ipv4JsonConverter))] uint Address,
    DateTime ExpiresUtc,
    DhcpLeaseState State);

/// <summary>
/// The addresses of one DHCP range and the leases of the clients.
/// </summary>
/// <remarks>
/// A bit array marks the addresses that are in use. The search for a free address reads 64 addresses for each
/// step, from a cursor that moves forward, so that the cost does not grow with the number of leases.
/// An expired lease keeps its address until the range is full, so that a client that comes back gets the same address.
/// The class is not thread-safe. The server calls it under a lock.
/// </remarks>
public sealed class DhcpLeasePool
{
    private readonly uint _start;
    private readonly int _size;
    private readonly ulong[] _used;
    private readonly Dictionary<ulong, uint> _reservations;
    private readonly HashSet<uint> _reservedAddresses;
    private readonly Dictionary<ulong, Lease> _byMac = new();
    private readonly Dictionary<uint, Lease> _byAddress = new();
    private int _cursor;

    /// <summary>
    /// Makes an empty pool.
    /// </summary>
    /// <param name="rangeStart">The first address of the range.</param>
    /// <param name="rangeEnd">The last address of the range. It must not be before <paramref name="rangeStart"/>.</param>
    /// <param name="reservations">The fixed addresses, keyed by MAC address. Addresses in the range are never given to other clients.</param>
    /// <param name="excluded">Addresses in the range that the pool must not give, for example the address of the server.</param>
    public DhcpLeasePool(uint rangeStart, uint rangeEnd, IReadOnlyDictionary<ulong, uint> reservations, IEnumerable<uint> excluded)
    {
        if (rangeEnd < rangeStart)
        {
            throw new ArgumentException("The end of the range is before its start.", nameof(rangeEnd));
        }

        _start = rangeStart;
        _size = (int)Math.Min(rangeEnd - rangeStart + 1, int.MaxValue);
        _used = new ulong[(_size + 63) / 64];
        _reservations = new Dictionary<ulong, uint>(reservations);
        _reservedAddresses = new HashSet<uint>(reservations.Values);

        foreach (uint address in _reservedAddresses.Concat(excluded))
        {
            if (InRange(address))
            {
                SetUsed(address, true);
            }
        }

        // Block the bits after the end of the range in the last word, so that the search does not find them.
        for (int i = _size; i < _used.Length * 64; i++)
        {
            _used[i >> 6] |= 1UL << (i & 63);
        }
    }

    /// <summary>The number of addresses in the range.</summary>
    public int Size => _size;

    /// <summary>
    /// Gives an address to offer to a client: its reservation, its last address, the address that it asks for,
    /// or a free address.
    /// </summary>
    /// <param name="mac">The MAC address of the client.</param>
    /// <param name="requested">The address that the client asks for (option 50), or null.</param>
    /// <param name="now">The current time.</param>
    /// <param name="hold">How long the offer stays reserved for the client.</param>
    /// <returns>The address, or null when the range is full.</returns>
    public uint? Offer(ulong mac, uint? requested, DateTime now, TimeSpan hold)
    {
        if (_reservations.TryGetValue(mac, out uint reserved))
        {
            return reserved;
        }

        if (_byMac.TryGetValue(mac, out Lease? lease))
        {
            if (lease.State == DhcpLeaseState.Offered || lease.ExpiresUtc < now)
            {
                lease.State = DhcpLeaseState.Offered;
                lease.ExpiresUtc = now + hold;
            }

            return lease.Address;
        }

        uint? address = requested is uint wanted && IsFree(wanted) ? wanted : FindFree(now);
        if (address is not uint chosen)
        {
            return null;
        }

        Add(new Lease(mac, chosen, now + hold, DhcpLeaseState.Offered));
        return chosen;
    }

    /// <summary>
    /// Gives an address to a client for a lease time, when the client can have it.
    /// </summary>
    /// <param name="mac">The MAC address of the client.</param>
    /// <param name="address">The address that the client requests.</param>
    /// <param name="now">The current time.</param>
    /// <param name="leaseTime">The lease time.</param>
    /// <returns>True when the client has the address now; false when the server must refuse the request.</returns>
    public bool TryBind(ulong mac, uint address, DateTime now, TimeSpan leaseTime)
    {
        if (_reservations.TryGetValue(mac, out uint reserved))
        {
            return reserved == address;
        }

        if (_reservedAddresses.Contains(address))
        {
            return false;
        }

        if (_byMac.TryGetValue(mac, out Lease? lease))
        {
            if (lease.Address != address)
            {
                if (!IsFree(address))
                {
                    return false;
                }

                // The client moved to an other free address, for example after the range changed. Give back the old one.
                Remove(lease);
                lease = null;
            }
        }
        else if (!IsFree(address))
        {
            return false;
        }

        if (lease is null)
        {
            lease = new Lease(mac, address, now, DhcpLeaseState.Bound);
            Add(lease);
        }

        lease.State = DhcpLeaseState.Bound;
        lease.ExpiresUtc = now + leaseTime;
        return true;
    }

    /// <summary>
    /// Ends the lease of a client. The method does nothing when the client does not have that address.
    /// </summary>
    /// <param name="mac">The MAC address of the client.</param>
    /// <param name="address">The address that the client gives back.</param>
    public void Release(ulong mac, uint address)
    {
        if (_byMac.TryGetValue(mac, out Lease? lease) && lease.Address == address)
        {
            Remove(lease);
        }
    }

    /// <summary>
    /// Blocks an address that an other device uses, and ends the lease of the client that declined it.
    /// </summary>
    /// <param name="mac">The MAC address of the client.</param>
    /// <param name="address">The declined address.</param>
    /// <param name="now">The current time.</param>
    /// <param name="hold">How long the address stays blocked.</param>
    public void Decline(ulong mac, uint address, DateTime now, TimeSpan hold)
    {
        if (!_byMac.TryGetValue(mac, out Lease? lease) || lease.Address != address)
        {
            return;
        }

        _byMac.Remove(mac);
        lease.MacAddress = 0;
        lease.State = DhcpLeaseState.Declined;
        lease.ExpiresUtc = now + hold;
    }

    /// <summary>
    /// Gives the address of the lease of a client.
    /// </summary>
    /// <param name="mac">The MAC address of the client.</param>
    /// <returns>The reserved address, or the address of the lease, or null.</returns>
    public uint? AddressOf(ulong mac) =>
        _reservations.TryGetValue(mac, out uint reserved) ? reserved : _byMac.TryGetValue(mac, out Lease? lease) ? lease.Address : null;

    /// <summary>
    /// Gives a copy of the leases, so that the service can save them.
    /// </summary>
    /// <returns>The leases, sorted by address.</returns>
    public IReadOnlyList<DhcpLease> Snapshot() =>
        _byAddress.Values
            .OrderBy(l => l.Address)
            .Select(l => new DhcpLease(l.MacAddress, l.Address, l.ExpiresUtc, l.State))
            .ToList();

    /// <summary>
    /// Adds saved leases, for example after the service starts again. Leases that do not fit the range,
    /// that use a reserved address, or that conflict with an other lease are ignored. Offers are ignored.
    /// </summary>
    /// <param name="leases">The saved leases.</param>
    public void Restore(IEnumerable<DhcpLease> leases)
    {
        foreach (DhcpLease saved in leases)
        {
            if (saved.State == DhcpLeaseState.Offered
                || !IsFree(saved.Address)
                || (saved.MacAddress != 0 && (_byMac.ContainsKey(saved.MacAddress) || _reservations.ContainsKey(saved.MacAddress))))
            {
                continue;
            }

            Add(new Lease(saved.MacAddress, saved.Address, saved.ExpiresUtc, saved.State));
        }
    }

    /// <summary>
    /// Gives true when the address is in the range and no lease, reservation or exclusion uses it.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>True when the address is free.</returns>
    public bool IsFree(uint address) => InRange(address) && !IsUsed(address);

    /// <summary>
    /// Finds a free address. When the range is full, the method removes the expired leases and searches again.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The address, or null when all addresses are in use.</returns>
    private uint? FindFree(DateTime now)
    {
        int index = Scan();
        if (index < 0 && Reclaim(now) > 0)
        {
            index = Scan();
        }

        return index < 0 ? null : _start + (uint)index;
    }

    /// <summary>
    /// Searches the bit array for a zero bit, from the cursor to the end and then from the start.
    /// </summary>
    /// <returns>The index of the free address, or -1.</returns>
    private int Scan()
    {
        int words = _used.Length;
        int first = _cursor >> 6;
        for (int step = 0; step <= words; step++)
        {
            int word = (first + step) % words;
            ulong free = ~_used[word];
            if (step == 0)
            {
                // In the first word, start at the cursor bit.
                free &= ulong.MaxValue << (_cursor & 63);
            }

            if (free != 0)
            {
                int index = (word << 6) + BitOperations.TrailingZeroCount(free);
                _cursor = (index + 1) % _size;
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Removes the leases that ended, and their address blocks.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>The number of addresses that are free now.</returns>
    private int Reclaim(DateTime now)
    {
        var expired = new List<Lease>();
        foreach (Lease lease in _byAddress.Values)
        {
            if (lease.ExpiresUtc <= now)
            {
                expired.Add(lease);
            }
        }

        foreach (Lease lease in expired)
        {
            Remove(lease);
        }

        return expired.Count;
    }

    /// <summary>
    /// Adds a lease to the maps and marks its address.
    /// </summary>
    /// <param name="lease">The lease.</param>
    private void Add(Lease lease)
    {
        if (lease.MacAddress != 0)
        {
            _byMac[lease.MacAddress] = lease;
        }

        _byAddress[lease.Address] = lease;
        SetUsed(lease.Address, true);
    }

    /// <summary>
    /// Removes a lease from the maps and frees its address.
    /// </summary>
    /// <param name="lease">The lease.</param>
    private void Remove(Lease lease)
    {
        if (lease.MacAddress != 0)
        {
            _byMac.Remove(lease.MacAddress);
        }

        _byAddress.Remove(lease.Address);
        if (!_reservedAddresses.Contains(lease.Address))
        {
            SetUsed(lease.Address, false);
        }
    }

    /// <summary>
    /// Gives true when an address is in the range.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>True when the address is in the range.</returns>
    private bool InRange(uint address) => address >= _start && address - _start < (uint)_size;

    /// <summary>
    /// Reads the bit of an address in the range.
    /// </summary>
    /// <param name="address">The address. It must be in the range.</param>
    /// <returns>True when the address is in use.</returns>
    private bool IsUsed(uint address)
    {
        int index = (int)(address - _start);
        return (_used[index >> 6] & (1UL << (index & 63))) != 0;
    }

    /// <summary>
    /// Sets the bit of an address. The method does nothing for an address outside the range.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="used">The new value.</param>
    private void SetUsed(uint address, bool used)
    {
        if (!InRange(address))
        {
            return;
        }

        int index = (int)(address - _start);
        if (used)
        {
            _used[index >> 6] |= 1UL << (index & 63);
        }
        else
        {
            _used[index >> 6] &= ~(1UL << (index & 63));
        }
    }

    /// <summary>
    /// The mutable lease entry of the pool.
    /// </summary>
    /// <param name="macAddress">The MAC address, or zero for a declined address.</param>
    /// <param name="address">The address.</param>
    /// <param name="expiresUtc">The end time.</param>
    /// <param name="state">The state.</param>
    private sealed class Lease(ulong macAddress, uint address, DateTime expiresUtc, DhcpLeaseState state)
    {
        /// <summary>The MAC address, or zero for a declined address.</summary>
        public ulong MacAddress { get; set; } = macAddress;

        /// <summary>The address.</summary>
        public uint Address { get; } = address;

        /// <summary>The end time.</summary>
        public DateTime ExpiresUtc { get; set; } = expiresUtc;

        /// <summary>The state.</summary>
        public DhcpLeaseState State { get; set; } = state;
    }
}
