using HyperVmware.ViewModels;

namespace HyperVmware.Performance;

/// <summary>
/// The live performance data and the guest data of one virtual machine, for the summary page:
/// CPU, memory, disk and network graphs, the guest IP addresses and the guest operating system.
/// </summary>
public sealed class VmPerformance : ObservableObject
{
    /// <summary>The number of samples in each graph.</summary>
    public const int Capacity = 60;

    /// <summary>The text when the guest reports no IP address.</summary>
    public const string NoAddressText = "Not available";

    /// <summary>The smallest top of the disk and network scales: 64 KB/s, so that a quiet guest gives a flat graph.</summary>
    private const double MinimumRateScale = 64 * 1024;

    private double _memoryScaleMB = 1024;
    private bool _hasSamples;
    private string _guestAddressesText = NoAddressText;
    private string _guestOperatingSystemText = "-";

    /// <summary>
    /// Makes empty performance data.
    /// </summary>
    public VmPerformance()
    {
        Cpu = new PerformanceGraph("CPU", Capacity, PerformanceFormat.Percent, _ => 100);
        Memory = new PerformanceGraph("Memory", Capacity, PerformanceFormat.Memory, max => Math.Max(max, _memoryScaleMB));
        Disk = new PerformanceGraph("Disk", Capacity, PerformanceFormat.Rate, max => PerformanceFormat.NiceCeiling(max, MinimumRateScale), "Read", "Write");
        Network = new PerformanceGraph("Network", Capacity, PerformanceFormat.Rate, max => PerformanceFormat.NiceCeiling(max, MinimumRateScale), "Received", "Sent");
    }

    /// <summary>The processor load graph, from 0 to 100 percent.</summary>
    public PerformanceGraph Cpu { get; }

    /// <summary>The assigned memory graph.</summary>
    public PerformanceGraph Memory { get; }

    /// <summary>The disk graph: read rate and write rate.</summary>
    public PerformanceGraph Disk { get; }

    /// <summary>The network graph: receive rate and send rate.</summary>
    public PerformanceGraph Network { get; }

    /// <summary>True when the graphs have one or more samples.</summary>
    public bool HasSamples
    {
        get => _hasSamples;
        private set => SetProperty(ref _hasSamples, value);
    }

    /// <summary>The IP addresses of the guest as one line. <see cref="NoAddressText"/> when the guest reports none.</summary>
    public string GuestAddressesText
    {
        get => _guestAddressesText;
        private set => SetProperty(ref _guestAddressesText, value);
    }

    /// <summary>The guest operating system. A dash when not known.</summary>
    public string GuestOperatingSystemText
    {
        get => _guestOperatingSystemText;
        private set => SetProperty(ref _guestOperatingSystemText, value);
    }

    /// <summary>
    /// Sets the smallest top of the memory scale, normally the startup memory of the virtual machine.
    /// </summary>
    /// <param name="megabytes">The memory in megabytes. A value of zero or less is ignored.</param>
    public void SetMemoryScale(double megabytes)
    {
        if (megabytes > 0 && megabytes != _memoryScaleMB)
        {
            _memoryScaleMB = megabytes;
            Memory.Rescale();
        }
    }

    /// <summary>
    /// Adds one sample to the graphs. A value that the host did not give is drawn as zero.
    /// The guest data changes only when the sample has it.
    /// </summary>
    /// <param name="sample">The sample.</param>
    public void Add(VmPerformanceSample sample)
    {
        Cpu.Add(sample.CpuPercent ?? 0);
        Memory.Add(sample.MemoryAssignedMB ?? 0);
        Disk.Add(sample.DiskReadBytesPerSecond ?? 0, sample.DiskWriteBytesPerSecond ?? 0);
        Network.Add(sample.NetworkReceivedBytesPerSecond ?? 0, sample.NetworkSentBytesPerSecond ?? 0);
        HasSamples = true;

        if (sample.GuestAddresses is { } addresses)
        {
            GuestAddressesText = GuestAddressFormat.Text(addresses, NoAddressText);
        }

        if (!string.IsNullOrWhiteSpace(sample.GuestOperatingSystem))
        {
            GuestOperatingSystemText = sample.GuestOperatingSystem.Trim();
        }
    }

    /// <summary>
    /// Adds an overview sample, which has only the processor load and the memory, to the CPU and memory graphs.
    /// The disk and network graphs do not change, so that they do not get false zero values.
    /// The Home tab uses this method for the running virtual machines in its list.
    /// </summary>
    /// <param name="sample">The sample.</param>
    public void AddOverview(VmPerformanceSample sample)
    {
        Cpu.Add(sample.CpuPercent ?? 0);
        Memory.Add(sample.MemoryAssignedMB ?? 0);
        HasSamples = true;
    }

    /// <summary>
    /// Removes all samples and the guest data, for example when the virtual machine stops.
    /// </summary>
    public void Clear()
    {
        if (!_hasSamples && _guestAddressesText == NoAddressText && _guestOperatingSystemText == "-")
        {
            return;
        }

        Cpu.Clear();
        Memory.Clear();
        Disk.Clear();
        Network.Clear();
        HasSamples = false;
        GuestAddressesText = NoAddressText;
        GuestOperatingSystemText = "-";
    }
}
