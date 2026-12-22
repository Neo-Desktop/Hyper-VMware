using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;
using DiscUtils.Streams;
using HyperVmware.Conversion.Disks;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the compression levels and the number of threads of <see cref="StreamOptimizedVmdkWriter"/>, the slow step of an OVF export.
/// </summary>
/// <remarks>
/// The synthetic disk is a 4 GiB dynamic VHDX with 256 MiB of data in 64 places: one half is text-like data that compresses well,
/// and the other half is random data, as compressed or encrypted files. The source file is in the temporary folder.
/// The target counts the bytes and calculates the hash, so the result does not depend on the speed of the target disk.
/// </remarks>
[MemoryDiagnoser]
public class OvfExportBenchmarks
{
    private string _source = string.Empty;

    /// <summary>The compression level.</summary>
    [Params(CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize)]
    public CompressionLevel Level { get; set; }

    /// <summary>The number of compression threads.</summary>
    [Params(1, 4)]
    public int Threads { get; set; }

    /// <summary>
    /// Makes the synthetic source disk.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = Path.Combine(Path.GetTempPath(), "hvm-ovf-export-bench.vhdx");
        const int Blocks = 64;
        const long Size = 4L << 30;
        var random = new Random(1);
        byte[] block = new byte[4 << 20];
        using var file = new FileStream(_source, FileMode.Create, FileAccess.ReadWrite);
        using DiscUtils.Vhdx.Disk disk = DiscUtils.Vhdx.Disk.InitializeDynamic(file, Ownership.None, Size, null, 1L << 20);
        for (int i = 0; i < Blocks; i++)
        {
            Fill(block, random, text: i % 2 == 0);
            disk.Content.Position = i * (Size / Blocks);
            disk.Content.Write(block, 0, block.Length);
        }
    }

    /// <summary>
    /// Deletes the source disk.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => File.Delete(_source);

    /// <summary>
    /// Converts the disk to a stream-optimized VMDK.
    /// </summary>
    /// <returns>The size of the VMDK file.</returns>
    [Benchmark]
    public long Convert()
    {
        using DiskImage source = new HyperVDiskSource(_source, p => p).Open();
        using var target = new HashingWriteStream(Stream.Null);
        return new StreamOptimizedVmdkWriter { Level = Level, Threads = Threads }.Convert(source, "bench.vmdk", target).WrittenBytes;
    }

    /// <summary>
    /// Fills a block with words in random order, or with random bytes.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <param name="random">The random numbers.</param>
    /// <param name="text">True for words.</param>
    private static void Fill(byte[] block, Random random, bool text)
    {
        random.NextBytes(block);
        if (!text)
        {
            return;
        }

        byte[][] words = "the virtual machine disk config error system32 0x0000 driver.sys service <key> value=true \r\n kernel \0\0\0\0\0\0\0\0"
            .Split(' ').Select(w => Encoding.ASCII.GetBytes(w + " ")).ToArray();
        for (int i = 0; i < block.Length;)
        {
            byte[] word = words[random.Next(words.Length)];
            int length = Math.Min(word.Length, block.Length - i);
            word.AsSpan(0, length).CopyTo(block.AsSpan(i));

            // Leave some random bytes between the words, so that the data is not too regular.
            i += length + random.Next(3);
        }
    }
}
