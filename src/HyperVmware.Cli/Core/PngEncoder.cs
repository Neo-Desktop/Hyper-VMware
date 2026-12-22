using System.Buffers.Binary;
using System.IO.Compression;
using HyperVmware.Models;

namespace HyperVmware.Cli.Core;

/// <summary>
/// Writes the raw pixels of a desktop picture as a PNG file: 8 bits for each color, no transparency.
/// The application uses the WPF encoder, which hvrun does not have.
/// </summary>
public static class PngEncoder
{
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = MakeCrcTable();

    /// <summary>
    /// Writes a picture.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="stream">The output.</param>
    public static void Write(VmThumbnail picture, Stream stream)
    {
        stream.Write(Signature);

        // The last five bytes: 8 bits, RGB, and the default compression, filter and interlace methods.
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, picture.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), picture.Height);
        header[8] = 8;
        header[9] = 2;
        WriteChunk(stream, "IHDR"u8, header);

        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            WriteRows(picture, zlib);
        }

        WriteChunk(stream, "IDAT"u8, data.GetBuffer().AsSpan(0, (int)data.Length));
        WriteChunk(stream, "IEND"u8, []);
    }

    /// <summary>
    /// Changes the RGB 565 pixels to rows of 8-bit RGB. Each row starts with the filter byte 0 (no filter).
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="output">Gets the rows.</param>
    private static void WriteRows(VmThumbnail picture, Stream output)
    {
        var row = new byte[1 + (picture.Width * 3)];
        ReadOnlySpan<byte> pixels = picture.Rgb565;
        for (int y = 0; y < picture.Height; y++)
        {
            int target = 1;
            for (int x = 0; x < picture.Width; x++)
            {
                int pixel = BinaryPrimitives.ReadUInt16LittleEndian(pixels);
                pixels = pixels[2..];
                int red = pixel >> 11, green = (pixel >> 5) & 0x3F, blue = pixel & 0x1F;

                // Copy the high bits to the low bits, so that the brightest value is 255.
                row[target++] = (byte)((red << 3) | (red >> 2));
                row[target++] = (byte)((green << 2) | (green >> 4));
                row[target++] = (byte)((blue << 3) | (blue >> 2));
            }

            output.Write(row);
        }
    }

    /// <summary>
    /// Writes one PNG chunk: the length, the type, the data and the CRC of the type and the data.
    /// </summary>
    /// <param name="stream">The output.</param>
    /// <param name="type">The four letters of the chunk type.</param>
    /// <param name="data">The data.</param>
    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~UpdateCrc(UpdateCrc(uint.MaxValue, type), data));
        stream.Write(number);
    }

    /// <summary>
    /// Adds bytes to a CRC-32 value.
    /// </summary>
    /// <param name="crc">The value before the bytes.</param>
    /// <param name="data">The bytes.</param>
    /// <returns>The value after the bytes.</returns>
    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
        }

        return crc;
    }

    /// <summary>
    /// Makes the table for the CRC-32 of PNG (polynomial 0xEDB88320).
    /// </summary>
    /// <returns>The value for each byte.</returns>
    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[i] = value;
        }

        return table;
    }
}
