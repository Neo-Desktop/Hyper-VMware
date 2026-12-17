namespace HyperVmware.Models;

/// <summary>
/// A picture of the desktop of a virtual machine, as raw pixels.
/// </summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Rgb565">The pixels: 2 bytes for each pixel, RGB 565, little-endian, row by row from the top.</param>
public sealed record VmThumbnail(int Width, int Height, byte[] Rgb565);
