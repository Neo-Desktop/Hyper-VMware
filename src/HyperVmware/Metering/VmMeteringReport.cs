namespace HyperVmware.Metering;

/// <summary>
/// The network traffic to and from one remote address range, as resource metering counts it.
/// </summary>
/// <param name="RemoteAddress">The remote address with its prefix length, for example "0.0.0.0/0" or "10.0.0.0/8".</param>
/// <param name="InboundMegabytes">The data that the virtual machine received from the range, in megabytes.</param>
/// <param name="OutboundMegabytes">The data that the virtual machine sent to the range, in megabytes.</param>
public sealed record MeteredTraffic(string RemoteAddress, double InboundMegabytes, double OutboundMegabytes);

/// <summary>
/// The resource metering values of one virtual machine (the values of the Hyper-V command Measure-VM).
/// The values are averages, minimums, maximums and totals since metering started or since the last reset.
/// A value that the host does not give is null.
/// </summary>
public sealed record VmMeteringReport
{
    /// <summary>The virtual machine GUID, in upper case.</summary>
    public required string VmId { get; init; }

    /// <summary>True when resource metering is on for the virtual machine.</summary>
    public bool Enabled { get; init; }

    /// <summary>The time that the values cover: since metering started or since the last reset.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>The average processor use, in megahertz.</summary>
    public double? AverageCpuMhz { get; init; }

    /// <summary>The average memory, in megabytes.</summary>
    public double? AverageMemoryMegabytes { get; init; }

    /// <summary>The minimum memory, in megabytes.</summary>
    public double? MinimumMemoryMegabytes { get; init; }

    /// <summary>The maximum memory, in megabytes.</summary>
    public double? MaximumMemoryMegabytes { get; init; }

    /// <summary>The largest total size of the virtual hard disks, in megabytes.</summary>
    public double? TotalDiskMegabytes { get; init; }

    /// <summary>The data that the virtual hard disks read, in megabytes.</summary>
    public double? DiskReadMegabytes { get; init; }

    /// <summary>The data that the virtual hard disks wrote, in megabytes.</summary>
    public double? DiskWrittenMegabytes { get; init; }

    /// <summary>The average disk operations for each second, normalized to 8 KB operations.</summary>
    public double? AverageNormalizedIops { get; init; }

    /// <summary>The network traffic for each metered remote address range.</summary>
    public IReadOnlyList<MeteredTraffic> Network { get; init; } = Array.Empty<MeteredTraffic>();

    /// <summary>The total received data of all ranges, in megabytes.</summary>
    public double TotalInboundMegabytes => Network.Sum(t => t.InboundMegabytes);

    /// <summary>The total sent data of all ranges, in megabytes.</summary>
    public double TotalOutboundMegabytes => Network.Sum(t => t.OutboundMegabytes);

    /// <summary>
    /// Makes the report of a virtual machine that has metering off.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>A report without values.</returns>
    public static VmMeteringReport Disabled(string vmId) => new() { VmId = vmId, Enabled = false };
}
