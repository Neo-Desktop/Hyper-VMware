using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DiscUtils.Streams;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Disks;

/// <summary>
/// Converts a virtual disk to a stream-optimized VMDK file, the disk format of OVF packages.
/// </summary>
/// <remarks>
/// <para>The file has these parts: the header, the text descriptor, the compressed grains (64 KiB of disk data each) with a grain
/// table after each 512 grains, the grain directory, the footer and the end marker. The writer never goes back,
/// so the target can be a part of a larger file, and its hash can be calculated during the write.</para>
/// <para>The writer reads only the allocated parts of the source and does not write a grain that has only zeros.
/// It compresses the grains of one batch in parallel, and reads the next batch at the same time.
/// bench/HyperVmware.Benchmarks/OvfExportBenchmarks.cs compares the compression levels and the number of threads.</para>
/// <para>Format: "Virtual Disk Format 5.0" from VMware.</para>
/// </remarks>
public sealed class StreamOptimizedVmdkWriter
{
    /// <summary>The size of a sector.</summary>
    private const int SectorSize = 512;

    /// <summary>The size of a grain, the unit of compression.</summary>
    public const int GrainSize = 128 * SectorSize;

    /// <summary>The number of grains in one grain table.</summary>
    private const int GrainsPerTable = 512;

    /// <summary>The first sector of the text descriptor, and the number of its sectors.</summary>
    private const int DescriptorOffset = 1;
    private const int DescriptorSectors = 20;

    /// <summary>The number of sectors before the first grain.</summary>
    private const int OverheadSectors = 128;

    /// <summary>The number of grains in one batch: 16 MiB of disk data.</summary>
    private const int BatchGrains = 256;

    /// <summary>The size of the grain marker: the sector number (8 bytes) and the compressed size (4 bytes).</summary>
    private const int GrainMarkerSize = 12;

    /// <summary>The header value that tells that the grain directory is at the end of the file.</summary>
    private const ulong DirectoryAtEnd = ulong.MaxValue;

    /// <summary>The types of the metadata markers.</summary>
    private enum Marker : uint
    {
        EndOfStream = 0,
        GrainTable = 1,
        GrainDirectory = 2,
        Footer = 3,
    }

    /// <summary>The compression level. The benchmark gives the reason for the default.</summary>
    public CompressionLevel Level { get; init; } = CompressionLevel.Fastest;

    /// <summary>The number of threads for the compression.</summary>
    public int Threads { get; init; } = Environment.ProcessorCount;

    /// <summary>True for a disk on an IDE controller. The descriptor of the disk tells the controller type.</summary>
    public bool Ide { get; init; }

    /// <summary>
    /// Rounds a disk size up to full grains, as the format needs.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The size of the VMDK disk in bytes.</returns>
    public static long RoundCapacity(long bytes) => (bytes + GrainSize - 1) / GrainSize * GrainSize;

    /// <summary>
    /// Converts a disk.
    /// </summary>
    /// <param name="source">The open source disk.</param>
    /// <param name="fileName">The name of the VMDK file, for the descriptor.</param>
    /// <param name="target">A writable stream. The writer writes from the current position and does not seek.</param>
    /// <param name="progress">Gets the fraction complete, from 0 to 1. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the conversion.</param>
    /// <returns>The sizes. The written bytes are the size of the VMDK file.</returns>
    /// <exception cref="ConversionException">The source cannot be read, or the VMDK file is too large for the format.</exception>
    public DiskConversionResult Convert(DiskImage source, string fileName, Stream target, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        long capacity = RoundCapacity(source.Capacity);
        var reader = new GrainReader(source);
        var output = new Output(target, capacity);
        output.WriteStart(DescriptorText(fileName, capacity));

        Batch current = new();
        Batch next = new();
        reader.Fill(current);
        double reported = -1;
        while (current.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task read = Task.Run(() => reader.Fill(next), CancellationToken.None);
            try
            {
                Compress(current);
                output.WriteGrains(current);
            }
            finally
            {
                // The read uses the source. Wait for it also after an error, before the caller closes the source.
                read.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            }

            read.GetAwaiter().GetResult();

            // Report at most each 0.5 %, so that the UI thread does not get millions of reports.
            double fraction = (double)current.GrainsDone / reader.TotalGrains;
            if (progress is not null && fraction - reported >= 0.005)
            {
                reported = fraction;
                progress.Report(fraction);
            }

            (current, next) = (next, current);
        }

        output.WriteEnd();
        progress?.Report(1);
        return new DiskConversionResult(source.Capacity, reader.TotalGrains * GrainSize, output.Position);
    }

    /// <summary>
    /// Compresses the grains of a batch in parallel. A grain that has only zeros gets the length 0.
    /// </summary>
    /// <param name="batch">The batch.</param>
    private void Compress(Batch batch)
    {
        Parallel.For(0, batch.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Threads) }, i =>
        {
            ReadOnlySpan<byte> grain = batch.Data.AsSpan(i * GrainSize, GrainSize);
            MemoryStream packed = batch.Packed[i];
            packed.SetLength(0);
            if (grain.IndexOfAnyExcept((byte)0) < 0)
            {
                return;
            }

            // Keep space for the marker, so that the grain goes to the target in one write.
            packed.SetLength(GrainMarkerSize);
            packed.Position = GrainMarkerSize;
            using (var zlib = new ZLibStream(packed, Level, leaveOpen: true))
            {
                zlib.Write(grain);
            }

            int size = (int)packed.Length - GrainMarkerSize;
            packed.SetLength((packed.Length + SectorSize - 1) / SectorSize * SectorSize);
            Span<byte> marker = packed.GetBuffer();
            BinaryPrimitives.WriteUInt64LittleEndian(marker, (ulong)batch.Grains[i] * (GrainSize / SectorSize));
            BinaryPrimitives.WriteUInt32LittleEndian(marker[8..], (uint)size);
        });
    }

    /// <summary>
    /// Makes the text descriptor of the disk.
    /// </summary>
    /// <param name="fileName">The name of the VMDK file.</param>
    /// <param name="capacity">The size of the disk in bytes.</param>
    /// <returns>The descriptor.</returns>
    private string DescriptorText(string fileName, long capacity)
    {
        long sectors = capacity / SectorSize;
        int heads = Ide ? 16 : 255;
        long cylinders = Math.Clamp(sectors / (heads * 63), 1, Ide ? 16383 : 65535);
        uint contentId = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4)) & 0xFFFFFFFE; // 0xFFFFFFFF means "no parent".
        return string.Create(CultureInfo.InvariantCulture, $"""
            # Disk DescriptorFile
            version=1
            CID={contentId:x8}
            parentCID=ffffffff
            createType="streamOptimized"

            # Extent description
            RW {sectors} SPARSE "{fileName}"

            # The Disk Data Base
            #DDB

            ddb.adapterType = "{(Ide ? "ide" : "lsilogic")}"
            ddb.geometry.cylinders = "{cylinders}"
            ddb.geometry.heads = "{heads}"
            ddb.geometry.sectors = "63"
            ddb.virtualHWVersion = "14"

            """).ReplaceLineEndings("\n");
    }

    /// <summary>
    /// One batch of grains: the disk data and the compressed data.
    /// </summary>
    private sealed class Batch
    {
        /// <summary>The disk data of the grains, one after the other.</summary>
        public byte[] Data { get; } = new byte[BatchGrains * GrainSize];

        /// <summary>The grain numbers on the disk, in ascending order.</summary>
        public long[] Grains { get; } = new long[BatchGrains];

        /// <summary>The marker, the compressed data and the padding of each grain. Empty for a grain that has only zeros.</summary>
        public MemoryStream[] Packed { get; } = Enumerable.Range(0, BatchGrains).Select(_ => new MemoryStream(GrainSize / 2)).ToArray();

        /// <summary>The number of grains in the batch.</summary>
        public int Count { get; set; }

        /// <summary>The number of grains that the reader gave up to the end of this batch.</summary>
        public long GrainsDone { get; set; }
    }

    /// <summary>
    /// Reads the grains that have allocated data, in ascending order.
    /// </summary>
    private sealed class GrainReader
    {
        private readonly DiskImage _source;
        private readonly List<(long First, long End)> _ranges = new();
        private int _range;
        private long _offset;
        private long _done;

        /// <summary>
        /// Makes the reader and finds the grain ranges.
        /// </summary>
        /// <param name="source">The source disk.</param>
        public GrainReader(DiskImage source)
        {
            _source = source;
            foreach (StreamExtent extent in source.Content.Extents)
            {
                long first = extent.Start / GrainSize;
                long end = (Math.Min(extent.Start + extent.Length, source.Capacity) + GrainSize - 1) / GrainSize;

                // Two extents can be in the same grain. Join them, so that the grain is written one time.
                if (_ranges.Count > 0 && first <= _ranges[^1].End)
                {
                    _ranges[^1] = (_ranges[^1].First, Math.Max(end, _ranges[^1].End));
                }
                else if (end > first)
                {
                    _ranges.Add((first, end));
                }
            }

            TotalGrains = _ranges.Sum(r => r.End - r.First);
        }

        /// <summary>The number of grains with allocated data.</summary>
        public long TotalGrains { get; }

        /// <summary>
        /// Reads the next grains into a batch. The batch is empty at the end of the disk.
        /// </summary>
        /// <param name="batch">The batch.</param>
        public void Fill(Batch batch)
        {
            batch.Count = 0;
            while (batch.Count < BatchGrains && _range < _ranges.Count)
            {
                (long first, long end) = _ranges[_range];
                long start = first + _offset;
                int count = (int)Math.Min(BatchGrains - batch.Count, end - start);
                Read(start * GrainSize, batch.Data.AsSpan(batch.Count * GrainSize, count * GrainSize));
                for (int i = 0; i < count; i++)
                {
                    batch.Grains[batch.Count++] = start + i;
                }

                _offset += count;
                _done += count;
                if (start + count == end)
                {
                    _range++;
                    _offset = 0;
                }
            }

            batch.GrainsDone = _done;
        }

        /// <summary>
        /// Reads disk data. The part after the end of the disk (in the last grain) becomes zeros.
        /// </summary>
        /// <param name="position">The disk offset.</param>
        /// <param name="buffer">Gets the data.</param>
        /// <exception cref="ConversionException">The source ends too early.</exception>
        private void Read(long position, Span<byte> buffer)
        {
            int available = (int)Math.Min(buffer.Length, _source.Capacity - position);
            buffer[available..].Clear();
            _source.Content.Position = position;
            int read = _source.Content.ReadAtLeast(buffer[..available], available, throwOnEndOfStream: false);
            if (read < available)
            {
                throw new ConversionException($"The source disk ends at byte {position + read}, before the end of its data.");
            }
        }
    }

    /// <summary>
    /// Writes the parts of the VMDK file, and keeps the grain table and the grain directory.
    /// </summary>
    private sealed class Output
    {
        private readonly Stream _target;
        private readonly long _capacity;
        private readonly uint[] _directory;
        private readonly byte[] _table = new byte[GrainsPerTable * sizeof(uint)];
        private long _tableIndex = -1;

        /// <summary>
        /// Makes the output.
        /// </summary>
        /// <param name="target">The target stream.</param>
        /// <param name="capacity">The size of the disk in bytes.</param>
        public Output(Stream target, long capacity)
        {
            _target = target;
            _capacity = capacity;
            _directory = new uint[((capacity / GrainSize) + GrainsPerTable - 1) / GrainsPerTable];
        }

        /// <summary>The number of bytes written.</summary>
        public long Position { get; private set; }

        /// <summary>
        /// Writes the header and the descriptor.
        /// </summary>
        /// <param name="descriptor">The descriptor text.</param>
        public void WriteStart(string descriptor)
        {
            byte[] start = new byte[OverheadSectors * SectorSize];
            WriteHeader(start, DirectoryAtEnd);
            Encoding.UTF8.GetBytes(descriptor, start.AsSpan(DescriptorOffset * SectorSize, DescriptorSectors * SectorSize));
            Write(start);
        }

        /// <summary>
        /// Writes the compressed grains of a batch. After the last grain of a grain table, the method writes the table.
        /// </summary>
        /// <param name="batch">The batch.</param>
        public void WriteGrains(Batch batch)
        {
            for (int i = 0; i < batch.Count; i++)
            {
                MemoryStream packed = batch.Packed[i];
                if (packed.Length == 0)
                {
                    continue;
                }

                long table = batch.Grains[i] / GrainsPerTable;
                if (table != _tableIndex)
                {
                    FlushTable();
                    _tableIndex = table;
                }

                BinaryPrimitives.WriteUInt32LittleEndian(_table.AsSpan((int)(batch.Grains[i] % GrainsPerTable) * sizeof(uint)), Sector());
                Write(packed.GetBuffer().AsSpan(0, (int)packed.Length));
            }
        }

        /// <summary>
        /// Writes the last grain table, the grain directory, the footer and the end marker.
        /// </summary>
        public void WriteEnd()
        {
            FlushTable();

            byte[] directory = new byte[((_directory.Length * sizeof(uint)) + SectorSize - 1) / SectorSize * SectorSize];
            for (int i = 0; i < _directory.Length; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(directory.AsSpan(i * sizeof(uint)), _directory[i]);
            }

            WriteMarker(Marker.GrainDirectory, directory.Length / SectorSize);
            uint directorySector = Sector();
            Write(directory);

            byte[] footer = new byte[SectorSize];
            WriteHeader(footer, directorySector);
            WriteMarker(Marker.Footer, 1);
            Write(footer);
            WriteMarker(Marker.EndOfStream, 0);
        }

        /// <summary>
        /// Writes the current grain table, when it has grains, and starts a new one.
        /// </summary>
        private void FlushTable()
        {
            if (_tableIndex < 0)
            {
                return;
            }

            WriteMarker(Marker.GrainTable, _table.Length / SectorSize);
            _directory[_tableIndex] = Sector();
            Write(_table);
            Array.Clear(_table);
            _tableIndex = -1;
        }

        /// <summary>
        /// Writes a metadata marker (one sector).
        /// </summary>
        /// <param name="type">The type of the metadata after the marker.</param>
        /// <param name="sectors">The number of sectors of the metadata.</param>
        private void WriteMarker(Marker type, int sectors)
        {
            byte[] marker = new byte[SectorSize];
            BinaryPrimitives.WriteUInt64LittleEndian(marker, (ulong)sectors);
            BinaryPrimitives.WriteUInt32LittleEndian(marker.AsSpan(12), (uint)type);
            Write(marker);
        }

        /// <summary>
        /// Writes the sparse extent header into a buffer. The footer is the same header with the position of the grain directory.
        /// </summary>
        /// <param name="buffer">Gets the header.</param>
        /// <param name="directorySector">The sector of the grain directory, or <see cref="DirectoryAtEnd"/>.</param>
        private void WriteHeader(Span<byte> buffer, ulong directorySector)
        {
            "KDMV"u8.CopyTo(buffer);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[4..], 3); // The version for compressed grains.
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[8..], 0x30001); // New line test, compressed grains, markers.
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[12..], (ulong)(_capacity / SectorSize));
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[20..], GrainSize / SectorSize);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[28..], DescriptorOffset);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[36..], DescriptorSectors);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[44..], GrainsPerTable);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[48..], 0); // No redundant grain directory.
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[56..], directorySector);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[64..], OverheadSectors);
            "\n \r\n"u8.CopyTo(buffer[73..]); // These bytes change when a text-mode transfer damages the file.
            BinaryPrimitives.WriteUInt16LittleEndian(buffer[77..], 1); // Deflate.
        }

        /// <summary>
        /// Gives the current sector number.
        /// </summary>
        /// <returns>The sector number.</returns>
        /// <exception cref="ConversionException">The position is after 2 TB, the limit of the 32-bit sector numbers.</exception>
        private uint Sector()
        {
            long sector = Position / SectorSize;
            return sector <= uint.MaxValue
                ? (uint)sector
                : throw new ConversionException("The compressed disk is larger than 2 TB, the maximum size of a disk file in an OVF package.");
        }

        /// <summary>
        /// Writes data and counts the bytes.
        /// </summary>
        /// <param name="data">The data. Its length is a multiple of the sector size.</param>
        private void Write(ReadOnlySpan<byte> data)
        {
            _target.Write(data);
            Position += data.Length;
        }
    }
}
