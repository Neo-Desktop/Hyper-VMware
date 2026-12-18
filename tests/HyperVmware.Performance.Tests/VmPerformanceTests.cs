using HyperVmware.Performance;
using HyperVmware.Services;
using HyperVmware.Services.Performance;
using Xunit;

namespace HyperVmware.Performance.Tests;

/// <summary>
/// Tests for the graphs of a virtual machine and for the demo performance service.
/// </summary>
public class VmPerformanceTests
{
    private const string VmId = "6F1C3E2A-0B4D-4E8F-9A1B-2C3D4E5F6071";

    /// <summary>
    /// Makes sure that a sample goes to each graph, and that the guest data changes only when the sample has it.
    /// </summary>
    [Fact]
    public void AddsSamplesToGraphs()
    {
        var performance = new VmPerformance();
        performance.Add(new VmPerformanceSample
        {
            CpuPercent = 40,
            MemoryAssignedMB = 2048,
            DiskReadBytesPerSecond = 1000,
            DiskWriteBytesPerSecond = 2000,
            NetworkReceivedBytesPerSecond = 3000,
            NetworkSentBytesPerSecond = 4000,
            GuestAddresses = ["10.0.0.5"],
            GuestOperatingSystem = "Ubuntu 24.04",
        });
        performance.Add(new VmPerformanceSample { CpuPercent = 60 });

        Assert.True(performance.HasSamples);
        Assert.Equal(2, performance.Cpu.Primary.Count);
        Assert.Equal(60, performance.Cpu.Primary.Latest);
        Assert.Equal(100, performance.Cpu.Maximum);
        Assert.Equal(1000, performance.Disk.Primary[0]);
        Assert.Equal(2000, performance.Disk.Secondary![0]);
        Assert.Equal(4000, performance.Network.Secondary![0]);
        Assert.Equal(0, performance.Network.Secondary.Latest);
        Assert.Equal("10.0.0.5", performance.GuestAddressesText);
        Assert.Equal("Ubuntu 24.04", performance.GuestOperatingSystemText);
    }

    /// <summary>
    /// Makes sure that the memory scale is not less than the startup memory, and that it grows with the values.
    /// </summary>
    [Fact]
    public void MemoryScaleUsesStartupMemory()
    {
        var performance = new VmPerformance();
        performance.SetMemoryScale(4096);
        performance.Add(new VmPerformanceSample { MemoryAssignedMB = 1024 });
        Assert.Equal(4096, performance.Memory.Maximum);

        performance.Add(new VmPerformanceSample { MemoryAssignedMB = 6144 });
        Assert.Equal(6144, performance.Memory.Maximum);
    }

    /// <summary>
    /// Makes sure that the rate scale has a floor of 64 KB/s and rounds up to 1, 2 or 5 times a power of ten.
    /// </summary>
    [Fact]
    public void RateScaleIsRound()
    {
        var performance = new VmPerformance();
        performance.Add(new VmPerformanceSample { DiskReadBytesPerSecond = 10 });
        Assert.Equal(100_000, performance.Disk.Maximum);

        performance.Add(new VmPerformanceSample { DiskWriteBytesPerSecond = 300_000 });
        Assert.Equal(500_000, performance.Disk.Maximum);
    }

    /// <summary>
    /// Makes sure that clear empties the graphs and resets the guest data, and that the revision changes so that the graph draws again.
    /// </summary>
    [Fact]
    public void ClearResetsEverything()
    {
        var performance = new VmPerformance();
        performance.Add(new VmPerformanceSample { CpuPercent = 10, GuestAddresses = ["10.0.0.5"] });
        int revision = performance.Cpu.Revision;
        var changed = new List<string?>();
        performance.Cpu.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        performance.Clear();

        Assert.False(performance.HasSamples);
        Assert.Equal(0, performance.Cpu.Primary.Count);
        Assert.Equal(VmPerformance.NoAddressText, performance.GuestAddressesText);
        Assert.Equal("-", performance.GuestOperatingSystemText);
        Assert.NotEqual(revision, performance.Cpu.Revision);
        Assert.Contains(nameof(PerformanceGraph.Revision), changed);
    }

    /// <summary>
    /// Makes sure that the demo service gives the same values for the same time, values in range, and guest data only on request.
    /// </summary>
    [Fact]
    public async Task DemoServiceIsStableAndInRange()
    {
        var time = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var service = new DemoVmPerformanceService(() => time);

        VmPerformanceSample first = await service.GetSampleAsync(VmId, "web", includeGuestData: false);
        VmPerformanceSample second = await service.GetSampleAsync(VmId, "web", includeGuestData: true);

        Assert.Equal(first.CpuPercent, second.CpuPercent);
        Assert.InRange(first.CpuPercent!.Value, 0, 100);
        Assert.True(first.DiskReadBytesPerSecond >= 0 && first.NetworkSentBytesPerSecond >= 0);
        Assert.Null(first.GuestAddresses);
        Assert.NotNull(second.GuestAddresses);
        Assert.StartsWith("192.168.50.", GuestAddressFormat.Select(second.GuestAddresses)[0]);
    }

    /// <summary>
    /// Makes sure that an overview sample changes only the CPU and memory graphs.
    /// </summary>
    [Fact]
    public void OverviewSampleChangesOnlyCpuAndMemory()
    {
        var performance = new VmPerformance();
        performance.AddOverview(new VmPerformanceSample { CpuPercent = 30, MemoryAssignedMB = 1024, DiskReadBytesPerSecond = 500 });

        Assert.True(performance.HasSamples);
        Assert.Equal(30, performance.Cpu.Primary.Latest);
        Assert.Equal(1024, performance.Memory.Primary.Latest);
        Assert.Equal(0, performance.Disk.Primary.Count);
        Assert.Equal(0, performance.Network.Primary.Count);
    }

    /// <summary>
    /// Makes sure that the demo overview gives one sample for each GUID, keyed in upper case, with only CPU and memory.
    /// </summary>
    [Fact]
    public async Task DemoOverviewGivesEachMachine()
    {
        var time = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        var service = new DemoVmPerformanceService(() => time);
        string other = "1A2B3C4D-0000-4000-8000-000000000001";

        IReadOnlyDictionary<string, VmPerformanceSample> samples =
            await service.GetOverviewSamplesAsync([VmId.ToLowerInvariant(), other, VmId]);

        Assert.Equal(2, samples.Count);
        VmPerformanceSample sample = samples[VmId];
        Assert.Equal(DemoVmPerformanceService.Sample(VmId, time, false).CpuPercent, sample.CpuPercent);
        Assert.NotNull(sample.MemoryAssignedMB);
        Assert.Null(sample.DiskReadBytesPerSecond);
        Assert.Null(sample.GuestAddresses);
        Assert.Empty(await service.GetOverviewSamplesAsync([]));
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.GetOverviewSamplesAsync(["bad"]));
    }

    /// <summary>
    /// Makes sure that the service base refuses an identifier that is not a GUID.
    /// </summary>
    [Fact]
    public async Task ServiceRefusesBadId()
    {
        var service = new DemoVmPerformanceService();
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.GetSampleAsync("not-a-guid", "web", false));
    }
}
