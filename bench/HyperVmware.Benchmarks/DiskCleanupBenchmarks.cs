using BenchmarkDotNet.Attributes;
using HyperVmware.Manage;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the disk choice of Delete from Disk (<see cref="VmDiskCleanupPlan"/>, which reads each parent one time)
/// with a simple walk of the full parent chain of each disk. On a real host each parent read is a WMI call,
/// so the benchmark adds a fixed cost to each read, and the number of reads is the important value.
/// </summary>
[MemoryDiagnoser]
public class DiskCleanupBenchmarks
{
    private string[] _own = Array.Empty<string>();
    private string[] _others = Array.Empty<string>();
    private Dictionary<string, string> _parents = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The number of other virtual machines on the host. Each one is a linked clone of one source.</summary>
    [Params(10, 100, 1000)]
    public int Clones { get; set; }

    /// <summary>The number of snapshots of the source. The chain of each clone is this long.</summary>
    [Params(8)]
    public int ChainLength { get; set; }

    /// <summary>
    /// Makes the host: one source with a chain of snapshot disks, and clones whose disks have the last snapshot disk as parent.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _parents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var own = new List<string> { @"D:\VMs\Src\base.vhdx" };
        for (int i = 1; i <= ChainLength; i++)
        {
            string disk = $@"D:\VMs\Src\snap{i}.avhdx";
            _parents[disk] = own[^1];
            own.Add(disk);
        }

        _own = own.ToArray();
        _others = Enumerable.Range(0, Clones).Select(i => $@"D:\VMs\Clone{i}\clone.avhdx").ToArray();
        foreach (string clone in _others)
        {
            _parents[clone] = _own[^1];
        }
    }

    /// <summary>Reads one parent, with a small fixed cost in place of the WMI call.</summary>
    /// <param name="path">The disk path.</param>
    /// <returns>The parent, or null.</returns>
    private string? ReadParent(string path)
    {
        Thread.SpinWait(200);
        return _parents.GetValueOrDefault(path);
    }

    /// <summary>The walk of the full chain of each disk, without memory of the disks that were read.</summary>
    /// <returns>The number of disks to keep.</returns>
    [Benchmark(Baseline = true)]
    public int FullChainEachDisk()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string disk in _others)
        {
            int guard = 0;
            for (string? current = disk; current is not null && guard++ < 1000; current = ReadParent(current))
            {
                used.Add(current);
            }
        }

        return _own.Count(used.Contains);
    }

    /// <summary>The walk of <see cref="VmDiskCleanupPlan"/>, which stops at a disk that is known.</summary>
    /// <returns>The number of disks to keep.</returns>
    [Benchmark]
    public int CleanupPlan() => VmDiskCleanupPlan.Create(_own, _others, ReadParent).Keep.Count;
}
