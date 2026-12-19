using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Synthetic benchmarks of the DHCP service: the free address search of the lease pool against a simple scan with a
/// hash set, and one DISCOVER to OFFER exchange of the server logic.
/// </summary>
/// <remarks>
/// The pool test fills a range of <see cref="RangeSize"/> addresses with one offer for each client. The simple scan
/// starts at the range start for each client, as a first version of the pool did, so its cost grows with the number of leases.
/// </remarks>
[MemoryDiagnoser]
public class DhcpBenchmarks
{
    private static readonly DateTime Now = new(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc);
    private readonly Dictionary<ulong, uint> _noReservations = new();
    private byte[] _discover = Array.Empty<byte>();
    private DhcpScopeServer _server = null!;

    /// <summary>The number of addresses in the range: 254 for a /24, 4,094 for a /20 and 16,382 for a /18.</summary>
    [Params(254, 4094, 16382)]
    public int RangeSize { get; set; }

    /// <summary>
    /// Makes the server and the DISCOVER message.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        Ipv4Subnet.TryParseCidr("10.0.0.1/16", out Ipv4Subnet subnet);
        var settings = new DhcpScopeSettings { RangeStart = subnet.Network + 2, RangeEnd = subnet.Network + 250, DnsServers = [subnet.Address] };
        _server = new DhcpScopeServer(subnet, settings, []);

        _discover = new byte[DhcpPacket.HeaderLength + 8];
        _discover[0] = DhcpPacket.BootRequest;
        _discover[1] = DhcpPacket.EthernetHardwareType;
        _discover[2] = 6;
        _discover[33] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(_discover.AsSpan(236), DhcpPacket.MagicCookie);
        _discover[240] = DhcpOptionCode.MessageType;
        _discover[241] = 1;
        _discover[242] = (byte)DhcpMessageType.Discover;
        _discover[243] = DhcpOptionCode.End;
    }

    /// <summary>
    /// Fills the range with the bit array pool.
    /// </summary>
    /// <returns>The last address, so that the work is not removed.</returns>
    [Benchmark(Baseline = true)]
    public uint BitArrayPool()
    {
        var pool = new DhcpLeasePool(0x0A000002, 0x0A000002 + (uint)RangeSize - 1, _noReservations, []);
        uint last = 0;
        for (ulong mac = 1; mac <= (ulong)RangeSize; mac++)
        {
            last = pool.Offer(mac, null, Now, TimeSpan.FromMinutes(1))!.Value;
        }

        return last;
    }

    /// <summary>
    /// Fills the range with a hash set and a scan from the range start for each client.
    /// </summary>
    /// <returns>The last address, so that the work is not removed.</returns>
    [Benchmark]
    public uint HashSetScan()
    {
        uint start = 0x0A000002;
        var used = new HashSet<uint>();
        var leases = new Dictionary<ulong, uint>();
        uint last = 0;
        for (ulong mac = 1; mac <= (ulong)RangeSize; mac++)
        {
            for (uint address = start; address < start + (uint)RangeSize; address++)
            {
                if (used.Add(address))
                {
                    leases[mac] = address;
                    last = address;
                    break;
                }
            }
        }

        return last;
    }

    /// <summary>
    /// Parses one DISCOVER and writes the OFFER. The client is the same each time, so the pool does not fill.
    /// </summary>
    /// <returns>The reply length.</returns>
    [Benchmark]
    public int DiscoverToOffer() => _server.Handle(_discover)!.Payload.Length;
}
