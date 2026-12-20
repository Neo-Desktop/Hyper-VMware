using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// An ImageDisk (.imd) file. ImageDisk is a tool by Dave Dunfield that keeps an exact copy of each track of a floppy disk.
/// Software archives use it for old disks.
/// </summary>
/// <remarks>
/// <para>The file starts with the text "IMD ", a comment and the byte 0x1A. Then each track has this record:</para>
/// <para>mode (1 byte), cylinder (1), head (1, bit 7: cylinder map follows, bit 6: head map follows), sector count (1),
/// sector size code (1, the size is 128 shifted left by the code), the sector numbers (1 byte each), the optional maps,
/// then one data record for each sector.</para>
/// <para>Data record types: 0 no data; 1, 3, 5 and 7 a full sector; 2, 4, 6 and 8 one byte that fills the sector.</para>
/// <para>The reader accepts only 512-byte sectors, because a PC floppy disk and Hyper-V use only that size.
/// A sector that has no data stays zero.</para>
/// </remarks>
public sealed class ImageDiskFormat : FloppyImageFormat
{
    private const byte CommentEnd = 0x1A;
    private const byte CylinderMapFlag = 0x80;
    private const byte HeadMapFlag = 0x40;
    private const int MaxTracks = 2 * 100;
    private static readonly string[] FileExtensions = { ".imd" };

    /// <inheritdoc />
    public override string Name => "ImageDisk images";

    /// <inheritdoc />
    public override IReadOnlyList<string> Extensions => FileExtensions;

    /// <inheritdoc />
    protected override bool Identifies(ReadOnlySpan<byte> header) => header.StartsWith("IMD "u8);

    /// <inheritdoc />
    protected override FloppyImage Read(Stream stream, string fileName, int depth)
    {
        byte[] file = ReadAll(stream, fileName);
        int position = Array.IndexOf(file, CommentEnd);
        if (position < 0)
        {
            throw Damaged(fileName, "the comment has no end");
        }

        position++;
        var tracks = new List<(int Cylinder, int Head, byte[]?[] Sectors)>();
        int cylinders = 0, heads = 0, sectorsPerTrack = 0;
        while (position < file.Length)
        {
            (int cylinder, int head, byte[]?[] sectors) = ReadTrack(file, ref position, fileName);
            if (tracks.Count == MaxTracks)
            {
                throw Damaged(fileName, "it has too many tracks");
            }

            tracks.Add((cylinder, head, sectors));
            cylinders = Math.Max(cylinders, cylinder + 1);
            heads = Math.Max(heads, head + 1);
            sectorsPerTrack = Math.Max(sectorsPerTrack, sectors.Length);
        }

        if (tracks.Count == 0 || sectorsPerTrack == 0)
        {
            throw Damaged(fileName, "it has no sectors");
        }

        var geometry = new FloppyGeometry(cylinders, heads, sectorsPerTrack);
        if (geometry.Bytes > MaxImageBytes)
        {
            throw TooLarge(fileName);
        }

        byte[] data = new byte[geometry.Bytes];
        foreach ((int cylinder, int head, byte[]?[] sectors) in tracks)
        {
            int trackOffset = ((cylinder * heads) + head) * geometry.TrackBytes;
            for (int s = 0; s < sectors.Length; s++)
            {
                sectors[s]?.CopyTo(data, trackOffset + (s * FloppyGeometry.SectorBytes));
            }
        }

        return new FloppyImage(Name, geometry, data);
    }

    /// <summary>
    /// Reads one track record. The sectors go into the array by their sector number: sector 1 is at index 0.
    /// </summary>
    /// <param name="file">The bytes of the file.</param>
    /// <param name="position">The position of the record. The method moves it to the next record.</param>
    /// <param name="fileName">The name of the file, for the messages.</param>
    /// <returns>The cylinder, the head and the sectors. A sector without data is null.</returns>
    /// <exception cref="ConversionException">The record is damaged or does not have 512-byte sectors.</exception>
    private static (int Cylinder, int Head, byte[]?[] Sectors) ReadTrack(byte[] file, ref int position, string fileName)
    {
        ReadOnlySpan<byte> header = Take(file, ref position, 5, fileName);
        int cylinder = header[1];
        int headByte = header[2];
        int count = header[3];
        int sizeCode = header[4];
        if ((headByte & 0x0F) > 1)
        {
            throw Damaged(fileName, $"track {cylinder} has head {headByte & 0x0F}");
        }

        if (count > 0 && sizeCode != 2)
        {
            throw new ConversionException(
                $"{fileName} has sectors of {(sizeCode <= 6 ? (128 << sizeCode).ToString() : "different")} bytes on cylinder {cylinder}. "
                + "A PC floppy disk has sectors of 512 bytes.");
        }

        ReadOnlySpan<byte> numbers = Take(file, ref position, count, fileName);
        position += ((headByte & CylinderMapFlag) != 0 ? count : 0) + ((headByte & HeadMapFlag) != 0 ? count : 0);

        // PC disks number the sectors from 1. Some other systems start at 0.
        int first = 1, last = 0;
        foreach (byte number in numbers)
        {
            first = Math.Min(first, number);
            last = Math.Max(last, number);
        }

        var sectors = new byte[]?[count == 0 ? 0 : last - first + 1];
        if (sectors.Length > 63)
        {
            throw Damaged(fileName, $"track {cylinder} has sector numbers that are not in sequence");
        }

        for (int i = 0; i < count; i++)
        {
            byte type = Take(file, ref position, 1, fileName)[0];
            int index = numbers[i] - first;
            switch (type)
            {
                case 0:
                    break;
                case 1 or 3 or 5 or 7:
                    sectors[index] = Take(file, ref position, FloppyGeometry.SectorBytes, fileName).ToArray();
                    break;
                case 2 or 4 or 6 or 8:
                    byte fill = Take(file, ref position, 1, fileName)[0];
                    sectors[index] = fill == 0 ? new byte[FloppyGeometry.SectorBytes] : Enumerable.Repeat(fill, FloppyGeometry.SectorBytes).ToArray();
                    break;
                default:
                    throw Damaged(fileName, $"a sector on cylinder {cylinder} has the unknown data type {type}");
            }
        }

        return (cylinder, headByte & 0x0F, sectors);
    }

    /// <summary>
    /// Takes bytes from the file and moves the position after them.
    /// </summary>
    /// <param name="file">The bytes of the file.</param>
    /// <param name="position">The position. The method moves it.</param>
    /// <param name="count">The number of bytes.</param>
    /// <param name="fileName">The name of the file, for the messages.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ConversionException">The file ends before the bytes.</exception>
    private static ReadOnlySpan<byte> Take(byte[] file, ref int position, int count, string fileName)
    {
        if (position < 0 || count > file.Length - position)
        {
            throw Damaged(fileName, "the file ends in a track");
        }

        var span = new ReadOnlySpan<byte>(file, position, count);
        position += count;
        return span;
    }

    /// <summary>
    /// Makes the error for a damaged file.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="reason">The problem.</param>
    /// <returns>The error.</returns>
    private static ConversionException Damaged(string fileName, string reason) =>
        new($"{fileName} is not a correct ImageDisk file: {reason}.");
}
