using BenchmarkDotNet.Attributes;
using HyperVmware.Conversion.Floppy;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the track copy of <see cref="VirtualFloppyDisk.Convert"/> with a copy of one sector at a time,
/// and measures the read of a raw image and a gzip compressed image.
/// </summary>
/// <remarks>
/// The synthetic disks have random bytes. "1200" is a 1.2 MB disk that goes into a 1.44 MB disk with a new layout.
/// "180" is a 180 KB single-sided disk that goes into a 720 KB disk with a new layout.
/// </remarks>
[MemoryDiagnoser]
public class FloppyBenchmarks
{
    private FloppyImage _image = null!;
    private byte[] _raw = Array.Empty<byte>();
    private byte[] _gzip = Array.Empty<byte>();

    /// <summary>The size of the source disk, in KiB.</summary>
    [Params(180, 1200)]
    public int SizeKiB { get; set; } = 1200;

    /// <summary>
    /// Makes the synthetic disk and its gzip copy.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        FloppyGeometry geometry = FloppyGeometry.FromSize(SizeKiB * 1024L)!.Value;
        _raw = new byte[geometry.Bytes];
        new Random(1).NextBytes(_raw);
        _image = new FloppyImage("raw", geometry, _raw);
        using var memory = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(memory, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(_raw);
        }

        _gzip = memory.ToArray();
    }

    /// <summary>
    /// The converter: one block copy for each track.
    /// </summary>
    /// <returns>The .vfd bytes.</returns>
    [Benchmark(Baseline = true)]
    public byte[] ConvertByTrack() => VirtualFloppyDisk.Convert(_image);

    /// <summary>
    /// The alternative: the address of each sector is calculated and the sector is copied alone.
    /// </summary>
    /// <returns>The .vfd bytes.</returns>
    [Benchmark]
    public byte[] ConvertBySector()
    {
        FloppyGeometry source = _image.Geometry;
        FloppyGeometry target = VirtualFloppyDisk.TargetGeometry(source)!.Value;
        byte[] data = new byte[target.Bytes];
        for (int c = 0; c < source.Cylinders; c++)
        {
            for (int h = 0; h < source.Heads; h++)
            {
                for (int s = 0; s < source.SectorsPerTrack; s++)
                {
                    int from = (((c * source.Heads) + h) * source.SectorsPerTrack + s) * FloppyGeometry.SectorBytes;
                    int to = (((c * target.Heads) + h) * target.SectorsPerTrack + s) * FloppyGeometry.SectorBytes;
                    _image.Data.AsSpan(from, FloppyGeometry.SectorBytes).CopyTo(data.AsSpan(to));
                }
            }
        }

        return data;
    }

    /// <summary>
    /// Reads the raw image: format detection, geometry and the copy into memory.
    /// </summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public FloppyImage ReadRaw()
    {
        using var stream = new MemoryStream(_raw, writable: false);
        return FloppyImageFormat.ReadImage(stream, "disk.img");
    }

    /// <summary>
    /// Reads the gzip compressed image.
    /// </summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public FloppyImage ReadGzip()
    {
        using var stream = new MemoryStream(_gzip, writable: false);
        return FloppyImageFormat.ReadImage(stream, "disk.img.gz");
    }
}
