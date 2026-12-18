using System.Xml;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Ovf;
using HyperVmware.Conversion.Vmware;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Import;

/// <summary>
/// The base class of the readers of VMware and OVF sources. A subclass reads one format into a <see cref="ForeignVm"/>.
/// <see cref="Load"/> selects the reader from the file extension.
/// </summary>
public abstract class ForeignVmReader
{
    /// <summary>The file extensions that the import accepts, with the dot.</summary>
    public static readonly IReadOnlyList<string> Extensions = new[] { ".vmx", ".ovf", ".ova", ".vmdk" };

    /// <summary>
    /// Makes the reader.
    /// </summary>
    /// <param name="files">Opens the files on the host.</param>
    protected ForeignVmReader(HostFileMap files)
    {
        Files = files;
    }

    /// <summary>Opens the files on the host.</summary>
    protected HostFileMap Files { get; }

    /// <summary>
    /// Tells if a path has an extension that the import accepts.
    /// </summary>
    /// <param name="hostPath">The path.</param>
    /// <returns>True for .vmx, .ovf, .ova and .vmdk.</returns>
    public static bool IsSupported(string hostPath) =>
        Extensions.Any(e => hostPath.Trim().EndsWith(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads a source with the reader for its file extension.
    /// </summary>
    /// <param name="hostPath">The full path of the .vmx, .ovf, .ova or .vmdk file on the host.</param>
    /// <param name="files">Opens the files on the host.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="ConversionException">The file cannot be read, or its format is not supported.</exception>
    public static ForeignVm Load(string hostPath, HostFileMap files)
    {
        string path = hostPath.Trim();
        if (!HostPath.IsFullPath(path))
        {
            throw new ConversionException("Type the full path of the file on the host, for example D:\\VMware\\Web01\\Web01.vmx.");
        }

        ForeignVmReader reader = HostPath.GetFileName(path).ToLowerInvariant() switch
        {
            var n when n.EndsWith(".vmx", StringComparison.Ordinal) => new VmxReader(files),
            var n when n.EndsWith(".ovf", StringComparison.Ordinal) || n.EndsWith(".ova", StringComparison.Ordinal) => new OvfReader(files),
            var n when n.EndsWith(".vmdk", StringComparison.Ordinal) => new VmdkReader(files),
            _ => throw new ConversionException("Select a VMware configuration file (.vmx), an OVF package (.ovf or .ova) or a VMware disk (.vmdk)."),
        };

        if (!files.FileExists(path))
        {
            throw new ConversionException($"The file \"{path}\" is not on the host.");
        }

        try
        {
            return reader.Read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or InvalidDataException or FormatException)
        {
            throw new ConversionException($"Cannot read \"{HostPath.GetFileName(path)}\": {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Reads one source file.
    /// </summary>
    /// <param name="hostPath">The full path of the file on the host. The file exists.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="ConversionException">The file has an error that the user must correct.</exception>
    public abstract ForeignVm Read(string hostPath);

    /// <summary>
    /// Opens a disk to find its capacity and to make sure that all its files are present.
    /// </summary>
    /// <param name="label">The display text of the disk.</param>
    /// <param name="source">Where to read the disk.</param>
    /// <param name="bus">The controller type.</param>
    /// <param name="controller">The controller number.</param>
    /// <param name="unit">The location on the controller.</param>
    /// <returns>The disk with its capacity.</returns>
    /// <exception cref="ConversionException">The disk cannot be opened.</exception>
    protected static ForeignDisk Probe(string label, DiskImageSource source, ForeignBus bus, int controller, int unit)
    {
        using DiskImage disk = source.Open();
        return new ForeignDisk(label, source, disk.Capacity, bus, controller, unit);
    }

    /// <summary>
    /// Makes a valid Hyper-V virtual machine name from a source name: removes the characters that Windows does not
    /// accept in a folder name, and shortens the name to 100 characters.
    /// </summary>
    /// <param name="name">The source name.</param>
    /// <param name="fallback">The name to use when nothing is left, for example the file name.</param>
    /// <returns>The name.</returns>
    public static string CleanName(string? name, string fallback)
    {
        string clean = new string((name ?? string.Empty).Where(c => !char.IsControl(c) && c is not ('\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|')).ToArray())
            .Trim().TrimEnd('.').Trim();
        if (clean.Length > 100)
        {
            clean = clean[..100].TrimEnd('.', ' ');
        }

        return clean.Length > 0 ? clean : fallback;
    }
}
