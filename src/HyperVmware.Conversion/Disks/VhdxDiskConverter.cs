using System.Buffers;
using DiscUtils.Streams;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Disks;

/// <summary>
/// The result of one disk conversion.
/// </summary>
/// <param name="CapacityBytes">The size of the disk as the guest sees it.</param>
/// <param name="ReadBytes">The bytes that the converter read: the allocated parts of the source.</param>
/// <param name="WrittenBytes">The bytes that the converter wrote. Blocks with only zeros are not written.</param>
public readonly record struct DiskConversionResult(long CapacityBytes, long ReadBytes, long WrittenBytes);

/// <summary>
/// Converts a virtual disk to a dynamically expanding VHDX file.
/// </summary>
/// <remarks>
/// <para>The converter reads only the allocated parts of the source (the extents of the sparse stream), in chunks of 4 MiB.
/// It does not write a 1 MiB slice that has only zeros, because a new dynamic VHDX reads zeros where no block is allocated.
/// Thus the VHDX file is about the size of the data, and an empty part of a large disk costs no time.</para>
/// <para>bench/HyperVmware.Benchmarks/ConversionBenchmarks.cs compares this method with a full copy.</para>
/// </remarks>
public sealed class VhdxDiskConverter
{
    /// <summary>The VHDX block size of Hyper-V for most guests: 32 MiB.</summary>
    public const long DefaultBlockSize = 32L * 1024 * 1024;

    /// <summary>The VHDX block size that Microsoft recommends for Linux guests: 1 MiB. The ext4 file system then uses less space.</summary>
    public const long LinuxBlockSize = 1024L * 1024;

    /// <summary>The size of one read: 4 MiB. The benchmark shows that reads of 4 MiB are about 20 % faster than reads of 1 MiB for flat disks.</summary>
    public const int DefaultChunkSize = 4 * 1024 * 1024;

    /// <summary>The size of one zero test and one write: 1 MiB, the smallest VHDX block. A smaller part with data does not allocate more blocks.</summary>
    public const int DefaultSliceSize = 1024 * 1024;

    /// <summary>The VHDX block size. A power of 2 from 1 MiB to 256 MiB.</summary>
    public long BlockSize { get; init; } = DefaultBlockSize;

    /// <summary>The size of one read, in bytes. A multiple of 512.</summary>
    public int ChunkSize { get; init; } = DefaultChunkSize;

    /// <summary>The size of one zero test and one write, in bytes. A multiple of 512. Not larger than <see cref="ChunkSize"/>.</summary>
    public int SliceSize { get; init; } = DefaultSliceSize;

    /// <summary>
    /// Converts a disk.
    /// </summary>
    /// <param name="source">The open source disk.</param>
    /// <param name="target">An empty, writable and seekable stream for the VHDX file.</param>
    /// <param name="progress">Gets the fraction complete, from 0 to 1. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the conversion.</param>
    /// <returns>The sizes.</returns>
    /// <exception cref="ConversionException">The source cannot be read.</exception>
    public DiskConversionResult Convert(DiskImage source, Stream target, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        long capacity = source.Capacity;
        SparseStream content = source.Content;
        StreamExtent[] extents = content.Extents.ToArray();
        long total = 0;
        foreach (StreamExtent extent in extents)
        {
            total += extent.Length;
        }

        using DiscUtils.Vhdx.Disk vhdx = DiscUtils.Vhdx.Disk.InitializeDynamic(target, Ownership.None, capacity, null, BlockSize);
        Stream output = vhdx.Content;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        int slice = Math.Clamp(SliceSize, 512, ChunkSize);
        long read = 0;
        long written = 0;
        double reported = -1;
        try
        {
            foreach (StreamExtent extent in extents)
            {
                long position = extent.Start;
                long end = Math.Min(extent.Start + extent.Length, capacity);
                while (position < end)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int count = (int)Math.Min(ChunkSize, end - position);
                    content.Position = position;
                    ReadFully(content, buffer, count, position);
                    for (int offset = 0; offset < count; offset += slice)
                    {
                        int length = Math.Min(slice, count - offset);
                        if (buffer.AsSpan(offset, length).IndexOfAnyExcept((byte)0) >= 0)
                        {
                            output.Position = position + offset;
                            output.Write(buffer, offset, length);
                            written += length;
                        }
                    }

                    position += count;
                    read += count;

                    // Report at most each 0.5 %, so that the UI thread does not get millions of reports.
                    double fraction = total == 0 ? 1 : (double)read / total;
                    if (progress is not null && fraction - reported >= 0.005)
                    {
                        reported = fraction;
                        progress.Report(fraction);
                    }
                }
            }

            output.Flush();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        progress?.Report(1);
        return new DiskConversionResult(capacity, read, written);
    }

    /// <summary>
    /// Gives the VHDX block size for a guest: <see cref="LinuxBlockSize"/> for Linux, otherwise <see cref="DefaultBlockSize"/>.
    /// </summary>
    /// <param name="family">The guest operating system group.</param>
    /// <returns>The block size in bytes.</returns>
    public static long BlockSizeFor(EasyInstall.GuestOs.GuestOsFamily family) =>
        Vmware.VmwareGuestOs.IsLinux(family) ? LinuxBlockSize : DefaultBlockSize;

    /// <summary>
    /// Reads exactly <paramref name="count"/> bytes.
    /// </summary>
    /// <param name="stream">The source content.</param>
    /// <param name="buffer">The buffer.</param>
    /// <param name="count">The number of bytes.</param>
    /// <param name="position">The disk offset, for the error text.</param>
    /// <exception cref="ConversionException">The source ends too early.</exception>
    private static void ReadFully(Stream stream, byte[] buffer, int count, long position)
    {
        int offset = 0;
        while (offset < count)
        {
            int n = stream.Read(buffer, offset, count - offset);
            if (n <= 0)
            {
                throw new ConversionException($"The source disk ends at byte {position + offset}, before the end of its data.");
            }

            offset += n;
        }
    }
}
