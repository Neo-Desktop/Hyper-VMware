using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// A raw sector image: the sectors of the disk, one after the other, without a header. Hyper-V (.vfd), VMware (.flp),
/// WinImage (.ima), QEMU, VirtualBox and dd (.img) use this format.
/// </summary>
/// <remarks>
/// The reader gets the layout from the FAT boot sector when the boot sector agrees with the file size.
/// A file that is shorter than the boot sector tells gets zero sectors at the end, because some tools do not write the empty
/// sectors at the end of the disk. Other files must have the size of a standard disk (see <see cref="FloppyGeometry.Standard"/>).
/// </remarks>
public sealed class RawFloppyFormat : FloppyImageFormat
{
    private static readonly string[] FileExtensions = { ".img", ".ima", ".flp", ".dsk", ".vfd" };

    /// <inheritdoc />
    public override string Name => "Raw sector images";

    /// <inheritdoc />
    public override IReadOnlyList<string> Extensions => FileExtensions;

    /// <summary>
    /// Gives the layout of a raw image from its first sector and its size.
    /// </summary>
    /// <param name="bootSector">The first sector of the image.</param>
    /// <param name="length">The size of the image, in bytes.</param>
    /// <returns>The layout, or null when the size and the boot sector do not agree with a floppy disk.</returns>
    public static FloppyGeometry? GeometryOf(ReadOnlySpan<byte> bootSector, long length)
    {
        if (length <= 0)
        {
            return null;
        }

        if (FloppyGeometry.FromBootSector(bootSector) is { } fromBoot && fromBoot.Bytes >= length
            && fromBoot.Bytes <= MaxImageBytes && (FloppyGeometry.FromSize(length) is not { } bySize || bySize == fromBoot))
        {
            return fromBoot;
        }

        return FloppyGeometry.FromSize(length);
    }

    /// <inheritdoc />
    protected override bool Identifies(ReadOnlySpan<byte> header) => true;

    /// <inheritdoc />
    protected override FloppyImage Read(Stream stream, string fileName, int depth)
    {
        byte[] bytes = ReadAll(stream, fileName);
        FloppyGeometry geometry = GeometryOf(bytes, bytes.Length)
            ?? throw new ConversionException(
                $"{fileName} has {bytes.Length:N0} bytes. This is not the size of a floppy disk, and the file has no FAT boot sector that tells its size.");

        if (bytes.Length != geometry.Bytes)
        {
            Array.Resize(ref bytes, checked((int)geometry.Bytes));
        }

        return new FloppyImage(Name, geometry, bytes);
    }
}
