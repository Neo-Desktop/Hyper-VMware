using BenchmarkDotNet.Attributes;
using DiscUtils.Streams;
using HyperVmware.Conversion.Disks;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the VMDK to VHDX conversion of <see cref="VhdxDiskConverter"/> (allocated extents only, zero slices skipped)
/// with a full copy of the disk, for a sparse disk and a flat disk with scattered data.
/// </summary>
/// <remarks>
/// The synthetic disks: "sparse" is a 2 GiB monolithic sparse VMDK with 64 random blocks of 4 MiB (256 MiB of data).
/// "flat" is a 1 GiB monolithic flat VMDK with 16 random blocks of 4 MiB (64 MiB of data). The files are in the temporary folder.
/// </remarks>
[MemoryDiagnoser]
public class ConversionBenchmarks
{
    private string _folder = string.Empty;
    private string _source = string.Empty;
    private string _target = string.Empty;

    /// <summary>The source disk type: "sparse" or "flat".</summary>
    [Params("sparse", "flat")]
    public string Disk { get; set; } = "sparse";

    /// <summary>The read size of the converter, in KiB.</summary>
    [Params(1024, 4096)]
    public int ChunkKiB { get; set; } = 4096;

    /// <summary>
    /// Makes the synthetic source disk.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _folder = Path.Combine(Path.GetTempPath(), "hvm-conversion-bench");
        Directory.CreateDirectory(_folder);
        _source = Path.Combine(_folder, Disk + ".vmdk");
        _target = Path.Combine(_folder, Disk + ".vhdx");
        if (File.Exists(_source))
        {
            return;
        }

        bool sparse = Disk == "sparse";
        long capacity = sparse ? 2L << 30 : 1L << 30;
        int blocks = sparse ? 64 : 16;
        var random = new Random(1);
        byte[] block = new byte[4 << 20];
        using DiscUtils.Vmdk.Disk disk = DiscUtils.Vmdk.Disk.Initialize(
            _source, capacity, sparse ? DiscUtils.Vmdk.DiskCreateType.MonolithicSparse : DiscUtils.Vmdk.DiskCreateType.MonolithicFlat);
        for (int i = 0; i < blocks; i++)
        {
            random.NextBytes(block);
            disk.Content.Position = i * (capacity / blocks);
            disk.Content.Write(block, 0, block.Length);
        }
    }

    /// <summary>
    /// Deletes the target before each run, because the converter makes a new file.
    /// </summary>
    [IterationSetup]
    public void DeleteTarget() => File.Delete(_target);

    /// <summary>
    /// The converter of the application.
    /// </summary>
    /// <returns>The bytes written.</returns>
    [Benchmark]
    public long Converter()
    {
        using DiskImage source = new VmdkFileSource(_source, p => p).Open();
        using var target = new FileStream(_target, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.RandomAccess);
        return new VhdxDiskConverter { ChunkSize = ChunkKiB * 1024 }.Convert(source, target).WrittenBytes;
    }

    /// <summary>
    /// The baseline: a full copy of the content (all bytes, zeros too) into a dynamic VHDX.
    /// </summary>
    /// <returns>The bytes copied.</returns>
    [Benchmark(Baseline = true)]
    public long FullCopy()
    {
        using DiskImage source = new VmdkFileSource(_source, p => p).Open();
        using var target = new FileStream(_target, FileMode.CreateNew, FileAccess.ReadWrite);
        using DiscUtils.Vhdx.Disk vhdx = DiscUtils.Vhdx.Disk.InitializeDynamic(target, Ownership.None, source.Capacity, null, VhdxDiskConverter.DefaultBlockSize);
        source.Content.Position = 0;
        vhdx.Content.Position = 0;
        source.Content.CopyTo(vhdx.Content, ChunkKiB * 1024);
        return source.Capacity;
    }
}
