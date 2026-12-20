using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// One file format for a floppy disk image. Each subclass identifies its files by their first bytes and reads the sectors.
/// <see cref="Detect"/> selects the format for a file, and <see cref="ReadImage"/> reads it.
/// </summary>
/// <remarks>
/// The formats: raw sector images (.img, .ima, .flp, .dsk, .vfd), ImageDisk (.imd), WinImage compressed images (.imz and .zip)
/// and gzip compressed images (.gz). A compressed format unpacks the file and reads the image in it with the other formats.
/// </remarks>
public abstract class FloppyImageFormat
{
    /// <summary>The largest image that a reader accepts, in bytes. A 2.88 MB disk is the largest standard floppy disk.</summary>
    public const int MaxImageBytes = 4 << 20;

    /// <summary>The number of bytes that <see cref="Detect"/> reads from the start of the file.</summary>
    protected const int HeaderBytes = 16;

    /// <summary>The raw sector format. It accepts all files, so it is the last format in <see cref="All"/>.</summary>
    public static readonly FloppyImageFormat Raw = new RawFloppyFormat();

    /// <summary>All formats, in the order that <see cref="Detect"/> tries them.</summary>
    public static readonly IReadOnlyList<FloppyImageFormat> All = new FloppyImageFormat[]
    {
        new ImageDiskFormat(), new ZipFloppyFormat(), new GzipFloppyFormat(), Raw,
    };

    /// <summary>The file name extensions of all formats, in lower case, with the dot.</summary>
    public static readonly IReadOnlyList<string> AllExtensions = All.SelectMany(f => f.Extensions).Distinct().ToArray();

    /// <summary>
    /// The filter for a Windows file dialog that shows all floppy disk images.
    /// </summary>
    public static readonly string DialogFilter =
        $"Floppy disk images ({string.Join(";", AllExtensions.Select(e => "*" + e))})|{string.Join(";", AllExtensions.Select(e => "*" + e))}|"
        + string.Join("|", All.Select(f => $"{f.Name} ({string.Join(";", f.Extensions.Select(e => "*" + e))})|{string.Join(";", f.Extensions.Select(e => "*" + e))}"))
        + "|All files (*.*)|*.*";

    /// <summary>The name of the format for the user, for example "ImageDisk".</summary>
    public abstract string Name { get; }

    /// <summary>The file name extensions of the format, in lower case, with the dot.</summary>
    public abstract IReadOnlyList<string> Extensions { get; }

    /// <summary>
    /// Tells if a file name has an extension of a floppy disk image format.
    /// </summary>
    /// <param name="path">The file name or path.</param>
    /// <returns>True when a format reads files with this extension.</returns>
    public static bool HasImageExtension(string path) =>
        AllExtensions.Contains(Path.GetExtension(path.Trim()).ToLowerInvariant());

    /// <summary>
    /// Selects the format of a file from its first bytes.
    /// </summary>
    /// <param name="header">The first bytes of the file. It can be shorter than <see cref="HeaderBytes"/>.</param>
    /// <returns>The format. It is <see cref="Raw"/> when no other format identifies the bytes.</returns>
    public static FloppyImageFormat Detect(ReadOnlySpan<byte> header)
    {
        foreach (FloppyImageFormat format in All)
        {
            if (format.Identifies(header))
            {
                return format;
            }
        }

        return Raw;
    }

    /// <summary>
    /// Reads a floppy disk image of any format.
    /// </summary>
    /// <param name="stream">The file. The stream must be readable and seekable.</param>
    /// <param name="fileName">The name of the file. The messages use it.</param>
    /// <returns>The sectors.</returns>
    /// <exception cref="ConversionException">The file is not a floppy disk image that the formats can read.</exception>
    public static FloppyImage ReadImage(Stream stream, string fileName) => ReadNested(stream, fileName, depth: 0);

    /// <summary>
    /// Tells if the first bytes of a file are of this format.
    /// </summary>
    /// <param name="header">The first bytes of the file.</param>
    /// <returns>True when the bytes are of this format.</returns>
    protected abstract bool Identifies(ReadOnlySpan<byte> header);

    /// <summary>
    /// Reads the sectors from a file of this format.
    /// </summary>
    /// <param name="stream">The file, at its start.</param>
    /// <param name="fileName">The name of the file, for the messages.</param>
    /// <param name="depth">The number of compressed files that contain this file. It stops a file that contains itself.</param>
    /// <returns>The sectors.</returns>
    protected abstract FloppyImage Read(Stream stream, string fileName, int depth);

    /// <summary>
    /// Reads a floppy disk image of any format. A compressed format calls this method for the file that it contains.
    /// </summary>
    /// <param name="stream">The file. The stream must be readable and seekable.</param>
    /// <param name="fileName">The name of the file, for the messages.</param>
    /// <param name="depth">The number of compressed files that contain this file.</param>
    /// <returns>The sectors.</returns>
    /// <exception cref="ConversionException">The file is not a floppy disk image, or it is in too many compressed files.</exception>
    protected static FloppyImage ReadNested(Stream stream, string fileName, int depth)
    {
        if (depth > 2)
        {
            throw new ConversionException($"{fileName} is in too many compressed files.");
        }

        Span<byte> header = stackalloc byte[HeaderBytes];
        long start = stream.Position;
        int count = stream.ReadAtLeast(header, HeaderBytes, throwOnEndOfStream: false);
        stream.Position = start;
        return Detect(header[..count]).Read(stream, fileName, depth);
    }

    /// <summary>
    /// Reads all bytes of a stream into memory. The method stops when the stream has more than <see cref="MaxImageBytes"/>,
    /// so that a damaged or wrong file cannot use all memory. A seekable stream goes into one array of its length.
    /// A stream without a length (a decompression stream) goes into a buffer that grows.
    /// </summary>
    /// <param name="stream">The stream, at the first byte to read.</param>
    /// <param name="fileName">The name of the file, for the messages.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ConversionException">The stream is larger than <see cref="MaxImageBytes"/>.</exception>
    protected static byte[] ReadAll(Stream stream, string fileName)
    {
        if (stream.CanSeek)
        {
            // A file stream knows its length: one array of the correct size, without the copies of a growing buffer.
            long remaining = stream.Length - stream.Position;
            if (remaining > MaxImageBytes)
            {
                throw TooLarge(fileName);
            }

            byte[] bytes = new byte[remaining];
            stream.ReadExactly(bytes);
            return bytes;
        }

        using var memory = new MemoryStream();
        byte[] buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (memory.Length + read > MaxImageBytes)
            {
                throw TooLarge(fileName);
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    /// <summary>
    /// Makes the error for a file that is too large for a floppy disk.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <returns>The error.</returns>
    protected static ConversionException TooLarge(string fileName) =>
        new($"{fileName} is too large for a floppy disk image. The largest floppy disk has 2.88 MB.");
}
