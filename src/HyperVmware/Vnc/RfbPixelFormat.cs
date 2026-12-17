using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperVmware.Vnc;

/// <summary>
/// An RFB pixel format (RFC 6143, section 7.4). The server keeps frames as 32-bit 0x00RRGGBB values,
/// and this type writes them in the format that the client asks for.
/// </summary>
/// <param name="BitsPerPixel">8, 16 or 32.</param>
/// <param name="Depth">The number of useful bits in a pixel.</param>
/// <param name="BigEndian">True when multi-byte pixels are big-endian.</param>
/// <param name="TrueColor">True for true color. Color maps are not supported.</param>
/// <param name="RedMax">The largest red value.</param>
/// <param name="GreenMax">The largest green value.</param>
/// <param name="BlueMax">The largest blue value.</param>
/// <param name="RedShift">The left shift of red.</param>
/// <param name="GreenShift">The left shift of green.</param>
/// <param name="BlueShift">The left shift of blue.</param>
public readonly record struct RfbPixelFormat(
    byte BitsPerPixel, byte Depth, bool BigEndian, bool TrueColor,
    ushort RedMax, ushort GreenMax, ushort BlueMax,
    byte RedShift, byte GreenShift, byte BlueShift)
{
    /// <summary>The server format: 32 bits, little-endian, 0x00RRGGBB.</summary>
    public static RfbPixelFormat Native { get; } = new(32, 24, false, true, 255, 255, 255, 16, 8, 0);

    /// <summary>The number of bytes for each pixel.</summary>
    public int BytesPerPixel => BitsPerPixel / 8;

    /// <summary>True when the format is the same as <see cref="Native"/>. Then pixels copy without change.</summary>
    public bool IsNative => this == Native;

    /// <summary>
    /// Reads a pixel format from its 16-byte wire form.
    /// </summary>
    /// <param name="b">The 16 bytes.</param>
    /// <returns>The pixel format.</returns>
    public static RfbPixelFormat Read(ReadOnlySpan<byte> b) => new(
        b[0], b[1], b[2] != 0, b[3] != 0,
        BinaryPrimitives.ReadUInt16BigEndian(b[4..]),
        BinaryPrimitives.ReadUInt16BigEndian(b[6..]),
        BinaryPrimitives.ReadUInt16BigEndian(b[8..]),
        b[10], b[11], b[12]);

    /// <summary>
    /// Writes the pixel format in its 16-byte wire form.
    /// </summary>
    /// <param name="b">The destination. It must have 16 bytes.</param>
    public void Write(Span<byte> b)
    {
        b[0] = BitsPerPixel;
        b[1] = Depth;
        b[2] = (byte)(BigEndian ? 1 : 0);
        b[3] = (byte)(TrueColor ? 1 : 0);
        BinaryPrimitives.WriteUInt16BigEndian(b[4..], RedMax);
        BinaryPrimitives.WriteUInt16BigEndian(b[6..], GreenMax);
        BinaryPrimitives.WriteUInt16BigEndian(b[8..], BlueMax);
        b[10] = RedShift;
        b[11] = GreenShift;
        b[12] = BlueShift;
        b[13] = b[14] = b[15] = 0;
    }

    /// <summary>
    /// Gives true when this server can write the format: true color with 8, 16 or 32 bits for each pixel.
    /// </summary>
    public bool IsSupported => TrueColor && BitsPerPixel is 8 or 16 or 32;

    /// <summary>
    /// Writes a rectangle of a frame in this format.
    /// </summary>
    /// <param name="frame">The frame pixels, 0x00RRGGBB, row by row.</param>
    /// <param name="frameWidth">The frame width.</param>
    /// <param name="x">The rectangle left edge.</param>
    /// <param name="y">The rectangle top edge.</param>
    /// <param name="w">The rectangle width.</param>
    /// <param name="h">The rectangle height.</param>
    /// <param name="destination">The destination. It must have w * h * <see cref="BytesPerPixel"/> bytes.</param>
    public void WriteRect(ReadOnlySpan<uint> frame, int frameWidth, int x, int y, int w, int h, Span<byte> destination)
    {
        int rowBytes = w * BytesPerPixel;
        for (int row = 0; row < h; row++)
        {
            ReadOnlySpan<uint> source = frame.Slice((y + row) * frameWidth + x, w);
            Span<byte> target = destination.Slice(row * rowBytes, rowBytes);
            if (IsNative && BitConverter.IsLittleEndian)
            {
                MemoryMarshal.AsBytes(source).CopyTo(target);
            }
            else
            {
                WriteRow(source, target);
            }
        }
    }

    /// <summary>
    /// Changes one row of pixels to this format. This is the slow path for formats that are not native.
    /// </summary>
    /// <param name="source">The pixels, 0x00RRGGBB.</param>
    /// <param name="target">The destination bytes.</param>
    private void WriteRow(ReadOnlySpan<uint> source, Span<byte> target)
    {
        int bpp = BytesPerPixel;
        for (int i = 0; i < source.Length; i++)
        {
            uint p = source[i];
            uint r = ((p >> 16) & 0xFF) * RedMax / 255;
            uint g = ((p >> 8) & 0xFF) * GreenMax / 255;
            uint b = (p & 0xFF) * BlueMax / 255;
            uint value = (r << RedShift) | (g << GreenShift) | (b << BlueShift);
            Span<byte> cell = target.Slice(i * bpp, bpp);
            switch (bpp)
            {
                case 1:
                    cell[0] = (byte)value;
                    break;
                case 2:
                    if (BigEndian)
                    {
                        BinaryPrimitives.WriteUInt16BigEndian(cell, (ushort)value);
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(cell, (ushort)value);
                    }

                    break;
                default:
                    if (BigEndian)
                    {
                        BinaryPrimitives.WriteUInt32BigEndian(cell, value);
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(cell, value);
                    }

                    break;
            }
        }
    }
}
