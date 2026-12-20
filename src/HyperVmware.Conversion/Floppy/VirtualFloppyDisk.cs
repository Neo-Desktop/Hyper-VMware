using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// Makes a virtual floppy disk (.vfd file) for Hyper-V from a floppy disk image of another format or size.
/// </summary>
/// <remarks>
/// <para>The Hyper-V floppy drive accepts only .vfd files with a 720 KB or a 1.44 MB disk. A .vfd file is a raw sector image.</para>
/// <para>A smaller disk goes into the smallest Hyper-V disk that has sufficient cylinders, heads and sectors on each track.
/// Each track keeps its cylinder, head and sector numbers, and the remaining sectors stay zero. Thus the guest finds each sector at the
/// address that the boot sector of the disk tells. DOS, the BIOS and the boot loaders use these addresses.</para>
/// <para>When the two layouts have the same heads and sectors on each track (360 KB into 720 KB, for example), the copy is also
/// sector for sector, and each guest operating system can read it. For other sizes, a guest driver that uses the layout of the
/// Hyper-V disk, and not the layout in the boot sector, can read wrong sectors. The 32-bit Windows and Linux floppy drivers do this.</para>
/// </remarks>
public sealed class VirtualFloppyDisk
{
    /// <summary>The file name extension of a virtual floppy disk.</summary>
    public const string Extension = ".vfd";

    /// <summary>The disk layouts that the Hyper-V floppy drive accepts, from the smallest to the largest.</summary>
    public static readonly IReadOnlyList<FloppyGeometry> HyperVGeometries = new[] { FloppyGeometry.Dd720, FloppyGeometry.Hd1440 };

    private readonly HostFileMap _files;

    /// <summary>
    /// Makes the converter.
    /// </summary>
    /// <param name="files">Opens the files on the Hyper-V host.</param>
    public VirtualFloppyDisk(HostFileMap files)
    {
        _files = files;
    }

    /// <summary>
    /// Tells if Hyper-V can use a file without a conversion. Hyper-V uses only files with the extension .vfd.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>True when the file has the extension .vfd.</returns>
    public static bool IsVirtualFloppyDisk(string path) => path.Trim().EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives the path of the .vfd file that <see cref="Prepare"/> makes for an image: the image path with ".vfd" added,
    /// for example "D:\Floppy\dos.img.vfd". The new file is in the same folder as the image, so that the two stay together.
    /// </summary>
    /// <param name="imagePath">The path of the image on the host.</param>
    /// <returns>The path of the .vfd file on the host.</returns>
    public static string TargetPath(string imagePath) => imagePath.Trim() + Extension;

    /// <summary>
    /// Gives the Hyper-V disk layout for the layout of an image.
    /// </summary>
    /// <param name="source">The layout of the image.</param>
    /// <returns>The smallest Hyper-V layout that holds all tracks, or null when no Hyper-V layout is sufficiently large.</returns>
    public static FloppyGeometry? TargetGeometry(FloppyGeometry source)
    {
        foreach (FloppyGeometry target in HyperVGeometries)
        {
            if (source.Cylinders <= target.Cylinders && source.Heads <= target.Heads && source.SectorsPerTrack <= target.SectorsPerTrack)
            {
                return target;
            }
        }

        return null;
    }

    /// <summary>
    /// Tells if a guest can read the converted disk with each driver: the copy is sector for sector.
    /// This is true when the two layouts have the same heads and sectors on each track.
    /// </summary>
    /// <param name="source">The layout of the image.</param>
    /// <param name="target">The Hyper-V layout.</param>
    /// <returns>True when the sector order does not change.</returns>
    public static bool KeepsSectorOrder(FloppyGeometry source, FloppyGeometry target) =>
        source.Heads == target.Heads && source.SectorsPerTrack == target.SectorsPerTrack;

    /// <summary>
    /// Puts the sectors of an image into a Hyper-V disk.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns>The bytes of the .vfd file.</returns>
    /// <exception cref="ConversionException">The disk is too large for the Hyper-V floppy drive.</exception>
    public static byte[] Convert(FloppyImage image)
    {
        FloppyGeometry source = image.Geometry;
        FloppyGeometry target = TargetGeometry(source) ?? throw new ConversionException(
            $"The disk is {source}. The Hyper-V floppy drive accepts only disks of 720 KB and 1.44 MB, "
            + "with at most 80 cylinders, 2 heads and 18 sectors on each track.");

        if (source == target)
        {
            return image.Data;
        }

        byte[] data = new byte[target.Bytes];
        if (KeepsSectorOrder(source, target))
        {
            Buffer.BlockCopy(image.Data, 0, data, 0, image.Data.Length);
            return data;
        }

        int trackBytes = source.TrackBytes;
        for (int cylinder = 0; cylinder < source.Cylinders; cylinder++)
        {
            for (int head = 0; head < source.Heads; head++)
            {
                int from = ((cylinder * source.Heads) + head) * trackBytes;
                int to = ((cylinder * target.Heads) + head) * target.TrackBytes;
                Buffer.BlockCopy(image.Data, from, data, to, trackBytes);
            }
        }

        return data;
    }

    /// <summary>
    /// Gives the path of a .vfd file that Hyper-V can use for an image. A .vfd file stays as it is.
    /// For another file, the method reads the image, converts it and writes the .vfd file at <see cref="TargetPath"/>.
    /// When that file has the same contents, the method uses it and does not write it again.
    /// </summary>
    /// <param name="hostPath">The path of the image on the host.</param>
    /// <returns>The path of the .vfd file on the host.</returns>
    /// <exception cref="ConversionException">The method cannot read, convert or write the image.</exception>
    public string Prepare(string hostPath)
    {
        string path = hostPath.Trim();
        if (path.Length == 0 || IsVirtualFloppyDisk(path))
        {
            return path;
        }

        string fileName = Path.GetFileName(path.Replace('\\', '/'));
        string target = TargetPath(path);
        try
        {
            FloppyImage image;
            using (Stream stream = _files.OpenRead(path))
            {
                image = FloppyImageFormat.ReadImage(stream, fileName);
            }

            byte[] data = Convert(image);
            string local = _files.ToLocal(target);
            if (File.Exists(local) && new FileInfo(local).Length == data.Length && File.ReadAllBytes(local).AsSpan().SequenceEqual(data))
            {
                return target;
            }

            // Write a temporary file first, so that a failed write does not leave a damaged .vfd file.
            string temporary = local + ".tmp";
            File.WriteAllBytes(temporary, data);
            try
            {
                File.Move(temporary, local, overwrite: true);
            }
            catch
            {
                File.Delete(temporary);
                throw;
            }

            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConversionException($"Cannot make the virtual floppy disk {Path.GetFileName(target.Replace('\\', '/'))} from {fileName}: {ex.Message}", ex);
        }
    }
}
