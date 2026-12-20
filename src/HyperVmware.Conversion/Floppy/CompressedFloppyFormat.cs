using System.IO.Compression;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// A compressed file that contains a floppy disk image. The subclass unpacks the image into memory.
/// Then this class reads the image with the format that agrees with its first bytes.
/// </summary>
public abstract class CompressedFloppyFormat : FloppyImageFormat
{
    /// <inheritdoc />
    protected sealed override FloppyImage Read(Stream stream, string fileName, int depth)
    {
        (byte[] bytes, string innerName) = Unpack(stream, fileName);
        using var memory = new MemoryStream(bytes, writable: false);
        FloppyImage image = ReadNested(memory, innerName, depth + 1);
        return image with { Format = $"{image.Format} in {Name}" };
    }

    /// <summary>
    /// Unpacks the floppy disk image from the compressed file.
    /// </summary>
    /// <param name="stream">The compressed file, at its start.</param>
    /// <param name="fileName">The name of the compressed file.</param>
    /// <returns>The bytes of the image and its file name.</returns>
    /// <exception cref="ConversionException">The file is damaged, has no image, or the image is too large.</exception>
    protected abstract (byte[] Bytes, string Name) Unpack(Stream stream, string fileName);
}

/// <summary>
/// A ZIP file that contains a floppy disk image. WinImage makes compressed images (.imz) in this format.
/// </summary>
/// <remarks>
/// The reader takes the first entry with a floppy image extension. When no entry has such an extension
/// and the file has one entry only, the reader takes that entry.
/// </remarks>
public sealed class ZipFloppyFormat : CompressedFloppyFormat
{
    private static readonly string[] FileExtensions = { ".imz", ".zip" };

    /// <inheritdoc />
    public override string Name => "WinImage compressed images";

    /// <inheritdoc />
    public override IReadOnlyList<string> Extensions => FileExtensions;

    /// <inheritdoc />
    protected override bool Identifies(ReadOnlySpan<byte> header) => header.StartsWith("PK\u0003\u0004"u8);

    /// <inheritdoc />
    protected override (byte[] Bytes, string Name) Unpack(Stream stream, string fileName)
    {
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            List<ZipArchiveEntry> files = zip.Entries.Where(e => e.Length > 0 && !e.FullName.EndsWith('/')).ToList();
            ZipArchiveEntry entry = files.FirstOrDefault(e => HasImageExtension(e.Name))
                ?? (files.Count == 1 ? files[0] : throw new ConversionException($"{fileName} does not contain a floppy disk image."));
            if (entry.Length > MaxImageBytes)
            {
                throw TooLarge(entry.Name);
            }

            using Stream content = entry.Open();
            return (ReadAll(content, entry.Name), entry.Name);
        }
        catch (InvalidDataException ex)
        {
            throw new ConversionException($"{fileName} is not a correct ZIP file: {ex.Message}", ex);
        }
    }
}

/// <summary>
/// A gzip file that contains a floppy disk image, for example "disk.img.gz".
/// </summary>
public sealed class GzipFloppyFormat : CompressedFloppyFormat
{
    private static readonly string[] FileExtensions = { ".gz" };

    /// <inheritdoc />
    public override string Name => "gzip compressed images";

    /// <inheritdoc />
    public override IReadOnlyList<string> Extensions => FileExtensions;

    /// <inheritdoc />
    protected override bool Identifies(ReadOnlySpan<byte> header) => header.Length >= 2 && header[0] == 0x1F && header[1] == 0x8B;

    /// <inheritdoc />
    protected override (byte[] Bytes, string Name) Unpack(Stream stream, string fileName)
    {
        try
        {
            using var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
            string inner = fileName.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? fileName[..^3] : fileName;
            return (ReadAll(gzip, fileName), inner);
        }
        catch (InvalidDataException ex)
        {
            throw new ConversionException($"{fileName} is not a correct gzip file: {ex.Message}", ex);
        }
    }
}
