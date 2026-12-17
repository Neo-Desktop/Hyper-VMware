using System.Text;
using DiscUtils;
using DiscUtils.Iso9660;
using DiscUtils.Udf;

namespace HyperVmware.EasyInstall.Iso;

/// <summary>
/// Reads the volume label, the root folder and the Windows image list of an installer disc image.
/// </summary>
/// <remarks>
/// The inspector reads only some sectors: the volume descriptors, the root folder and,
/// for Windows, the header and the XML of install.wim. Thus, it is fast also for a disc
/// image of some gigabytes on a network share.
/// </remarks>
public static class IsoInspector
{
    /// <summary>The size of one sector of a disc image.</summary>
    internal const int SectorSize = 2048;

    /// <summary>The sector of the primary volume descriptor.</summary>
    private const int PrimaryDescriptorSector = 16;

    /// <summary>The Windows image files, in the order of preference.</summary>
    private static readonly string[] WindowsImagePaths = { @"sources\install.wim", @"sources\install.esd" };

    /// <summary>
    /// Reads a disc image.
    /// </summary>
    /// <param name="stream">The disc image. It must be readable and seekable.</param>
    /// <returns>The disc data, or null when the stream is not a disc image.</returns>
    public static IsoVolumeInfo? Inspect(Stream stream)
    {
        string? primaryLabel = ReadPrimaryLabel(stream);
        if (primaryLabel is null)
        {
            return null;
        }

        string label = primaryLabel;

        try
        {
            stream.Position = 0;

            // Windows discs keep their files in UDF. The ISO 9660 part has only a README file.
            using DiscFileSystem fileSystem = UdfReader.Detect(stream)
                ? new UdfReader(stream)
                : new CDReader(stream, joliet: true);

            if (fileSystem is UdfReader && string.IsNullOrWhiteSpace(label))
            {
                label = fileSystem.VolumeLabel ?? string.Empty;
            }

            var entries = fileSystem.GetFileSystemEntries(string.Empty)
                .Select(StripName)
                .Where(n => n.Length > 0)
                .ToList();

            return new IsoVolumeInfo(label, entries, ReadWindowsImages(fileSystem));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            // A damaged or unusual file system. The label is enough for the detection.
            return new IsoVolumeInfo(label, Array.Empty<string>());
        }
    }

    /// <summary>
    /// Reads the volume label from the primary volume descriptor (sector 16).
    /// </summary>
    /// <param name="stream">The disc image.</param>
    /// <returns>The label without the padding spaces, or null when there is no primary volume descriptor.</returns>
    internal static string? ReadPrimaryLabel(Stream stream)
    {
        if (stream.Length < (PrimaryDescriptorSector + 1) * SectorSize)
        {
            return null;
        }

        Span<byte> sector = stackalloc byte[SectorSize];
        stream.Position = PrimaryDescriptorSector * SectorSize;
        stream.ReadExactly(sector);

        // Type 1 is the primary volume descriptor. "CD001" is the standard identifier.
        if (sector[0] != 1 || !sector.Slice(1, 5).SequenceEqual("CD001"u8))
        {
            return null;
        }

        return Encoding.ASCII.GetString(sector.Slice(40, 32)).TrimEnd(' ', '\0');
    }

    /// <summary>
    /// Reads the image list of sources\install.wim or sources\install.esd.
    /// </summary>
    /// <param name="fileSystem">The file system of the disc.</param>
    /// <returns>The images. Empty when the disc has no Windows image file.</returns>
    private static IReadOnlyList<WimImage> ReadWindowsImages(DiscFileSystem fileSystem)
    {
        foreach (string path in WindowsImagePaths)
        {
            if (fileSystem.FileExists(path))
            {
                using Stream wim = fileSystem.OpenFile(path, FileMode.Open, FileAccess.Read);
                return WimReader.ReadImages(wim);
            }
        }

        return Array.Empty<WimImage>();
    }

    /// <summary>
    /// Gets the last part of a path and removes the ISO 9660 version suffix, for example "BOOT.CAT;1" to "BOOT.CAT".
    /// </summary>
    /// <param name="path">The path that the file system gives.</param>
    /// <returns>The name.</returns>
    private static string StripName(string path)
    {
        string name = path.TrimEnd('\\', '/');
        int slash = name.LastIndexOfAny(new[] { '\\', '/' });
        name = slash >= 0 ? name[(slash + 1)..] : name;
        int version = name.IndexOf(';');
        name = version >= 0 ? name[..version] : name;
        return name.TrimEnd('.');
    }
}
