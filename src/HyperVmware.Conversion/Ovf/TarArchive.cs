using System.Buffers.Binary;
using System.Text;

namespace HyperVmware.Conversion.Ovf;

/// <summary>
/// One file in a tar archive.
/// </summary>
/// <param name="Name">The path in the archive, with "/" as the separator.</param>
/// <param name="Offset">The offset of the file data in the archive.</param>
/// <param name="Size">The size of the file data.</param>
public readonly record struct TarEntry(string Name, long Offset, long Size);

/// <summary>
/// Reads the list of files of a tar archive (ustar, GNU and pax formats) without a copy of the data, and makes headers for a new archive.
/// An OVA package is a tar archive. The reader reads only the 512-byte headers, so a large package is fast to list.
/// </summary>
public static class TarArchive
{
    /// <summary>The size of a tar block.</summary>
    internal const int BlockSize = 512;

    /// <summary>
    /// Reads the regular files of an archive.
    /// </summary>
    /// <param name="archive">The seekable archive stream.</param>
    /// <returns>The files, in the order of the archive.</returns>
    /// <exception cref="InvalidDataException">The archive is not a tar archive.</exception>
    public static IReadOnlyList<TarEntry> ReadEntries(Stream archive)
    {
        var entries = new List<TarEntry>();
        byte[] header = new byte[BlockSize];
        long position = 0;
        string? longName = null;
        while (true)
        {
            archive.Position = position;
            if (archive.ReadAtLeast(header, BlockSize, throwOnEndOfStream: false) < BlockSize)
            {
                break;
            }

            if (header.AsSpan().IndexOfAnyExcept((byte)0) < 0)
            {
                break;
            }

            if (!IsValidChecksum(header))
            {
                throw new InvalidDataException(entries.Count == 0 ? "The file is not a tar archive (OVA package)." : $"The tar archive has a damaged header at byte {position}.");
            }

            long size = ReadNumber(header.AsSpan(124, 12));
            long dataOffset = position + BlockSize;
            char type = (char)header[156];
            switch (type)
            {
                case 'L':
                    // GNU long name: the data is the name of the next entry.
                    longName = ReadData(archive, dataOffset, size).TrimEnd('\0');
                    break;
                case 'x':
                    // pax extended header: "path" replaces the name of the next entry.
                    longName = PaxPath(ReadData(archive, dataOffset, size)) ?? longName;
                    break;
                case '0' or '\0' or '7':
                    entries.Add(new TarEntry(longName ?? HeaderName(header), dataOffset, size));
                    longName = null;
                    break;
                default:
                    longName = null;
                    break;
            }

            position = dataOffset + ((size + BlockSize - 1) / BlockSize * BlockSize);
        }

        return entries;
    }

    /// <summary>
    /// Makes the ustar header of a regular file. A size of 8 GiB or more is a base-256 number (a GNU extension),
    /// because the ustar field has space for only 11 octal digits.
    /// </summary>
    /// <param name="name">The file name. At most 100 ASCII characters.</param>
    /// <param name="size">The size of the file data.</param>
    /// <param name="modified">The time of the file.</param>
    /// <returns>The header block.</returns>
    /// <exception cref="ArgumentException">The name is too long.</exception>
    public static byte[] CreateHeader(string name, long size, DateTimeOffset modified)
    {
        if (name.Length > 100)
        {
            throw new ArgumentException("The name is too long for a tar header.", nameof(name));
        }

        byte[] header = new byte[BlockSize];
        Encoding.ASCII.GetBytes(name, header);
        WriteOctal(header.AsSpan(100, 8), 0x1A4); // Mode 0644.
        WriteOctal(header.AsSpan(108, 8), 0);
        WriteOctal(header.AsSpan(116, 8), 0);
        if (size < 1L << 33)
        {
            WriteOctal(header.AsSpan(124, 12), size);
        }
        else
        {
            BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(128, 8), size);
            header[124] = 0x80;
        }

        WriteOctal(header.AsSpan(136, 12), modified.ToUnixTimeSeconds());
        header[156] = (byte)'0';
        "ustar\0"u8.CopyTo(header.AsSpan(257));
        "00"u8.CopyTo(header.AsSpan(263));

        // The checksum field has six digits, a zero byte and a space.
        WriteOctal(header.AsSpan(148, 7), Checksum(header));
        header[155] = (byte)' ';
        return header;
    }

    /// <summary>
    /// Writes a number as octal digits with a zero byte at the end.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="value">The number.</param>
    private static void WriteOctal(Span<byte> field, long value)
    {
        field[^1] = 0;
        for (int i = field.Length - 2; i >= 0; i--)
        {
            field[i] = (byte)('0' + (value & 7));
            value >>= 3;
        }
    }

    /// <summary>
    /// Gives the name of a header: the ustar prefix, "/" and the name.
    /// </summary>
    /// <param name="header">The header block.</param>
    /// <returns>The name.</returns>
    private static string HeaderName(byte[] header)
    {
        string name = Text(header.AsSpan(0, 100));
        // Only POSIX ustar ("ustar" and a zero byte) has the prefix field. GNU ("ustar ") keeps other data at that offset.
        bool ustar = header.AsSpan(257, 6).SequenceEqual("ustar\0"u8);
        string prefix = ustar ? Text(header.AsSpan(345, 155)) : string.Empty;
        return prefix.Length > 0 ? prefix + "/" + name : name;
    }

    /// <summary>
    /// Reads a numeric header field: octal text, or a base-256 number when the first byte has the high bit (GNU format, for files over 8 GiB).
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The number.</returns>
    internal static long ReadNumber(ReadOnlySpan<byte> field)
    {
        if ((field[0] & 0x80) != 0)
        {
            long value = field[0] & 0x7F;
            for (int i = 1; i < field.Length; i++)
            {
                value = (value << 8) | field[i];
            }

            return value;
        }

        long result = 0;
        foreach (byte b in field)
        {
            if (b is >= (byte)'0' and <= (byte)'7')
            {
                result = (result * 8) + (b - '0');
            }
            else if (b is 0 || (b == ' ' && result > 0))
            {
                break;
            }
        }

        return result;
    }

    /// <summary>
    /// Tells if the checksum of a header is correct. The checksum is the sum of all bytes, with the checksum field as spaces.
    /// </summary>
    /// <param name="header">The header block.</param>
    /// <returns>True when the checksum is correct.</returns>
    private static bool IsValidChecksum(byte[] header) => Checksum(header) == ReadNumber(header.AsSpan(148, 8));

    /// <summary>
    /// Calculates the checksum of a header.
    /// </summary>
    /// <param name="header">The header block.</param>
    /// <returns>The checksum.</returns>
    private static long Checksum(byte[] header)
    {
        long sum = 0;
        for (int i = 0; i < BlockSize; i++)
        {
            sum += i is >= 148 and < 156 ? (byte)' ' : header[i];
        }

        return sum;
    }

    /// <summary>
    /// Reads the data of a small entry (a long name or a pax header) as UTF-8 text.
    /// </summary>
    /// <param name="archive">The archive.</param>
    /// <param name="offset">The data offset.</param>
    /// <param name="size">The data size.</param>
    /// <returns>The text.</returns>
    private static string ReadData(Stream archive, long offset, long size)
    {
        if (size > 1024 * 1024)
        {
            throw new InvalidDataException("A tar header entry is too large.");
        }

        byte[] data = new byte[size];
        archive.Position = offset;
        archive.ReadExactly(data);
        return Encoding.UTF8.GetString(data);
    }

    /// <summary>
    /// Finds the "path" record of a pax extended header. Each record is "&lt;length&gt; &lt;key&gt;=&lt;value&gt;\n".
    /// </summary>
    /// <param name="pax">The header text.</param>
    /// <returns>The path, or null when the header has no path.</returns>
    private static string? PaxPath(string pax)
    {
        foreach (string record in pax.Split('\n'))
        {
            int space = record.IndexOf(' ');
            if (space > 0 && record[(space + 1)..].StartsWith("path=", StringComparison.Ordinal))
            {
                return record[(space + 6)..];
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a text field that ends with a zero byte.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The text.</returns>
    private static string Text(ReadOnlySpan<byte> field)
    {
        int end = field.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? field : field[..end]);
    }
}
