namespace HyperVmware.Performance;

/// <summary>
/// The performance values of one virtual machine at one point in time.
/// A null value tells that the host did not give the value.
/// </summary>
public sealed record VmPerformanceSample
{
    /// <summary>The processor load of the virtual machine, in percent of its virtual processors.</summary>
    public double? CpuPercent { get; init; }

    /// <summary>The memory that the host gives to the virtual machine, in megabytes.</summary>
    public double? MemoryAssignedMB { get; init; }

    /// <summary>The free memory that the guest reports, in percent. Hyper-V gives it only with dynamic memory.</summary>
    public double? GuestMemoryAvailablePercent { get; init; }

    /// <summary>The disk read rate of all virtual disks, in bytes for each second.</summary>
    public double? DiskReadBytesPerSecond { get; init; }

    /// <summary>The disk write rate of all virtual disks, in bytes for each second.</summary>
    public double? DiskWriteBytesPerSecond { get; init; }

    /// <summary>The receive rate of all network adapters, in bytes for each second.</summary>
    public double? NetworkReceivedBytesPerSecond { get; init; }

    /// <summary>The send rate of all network adapters, in bytes for each second.</summary>
    public double? NetworkSentBytesPerSecond { get; init; }

    /// <summary>The IP addresses that the guest reports. Null when the sample did not read them.</summary>
    public IReadOnlyList<string>? GuestAddresses { get; init; }

    /// <summary>The name of the guest operating system, for example "Windows Server 2022 Datacenter". Null when not known.</summary>
    public string? GuestOperatingSystem { get; init; }
}
