using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Ovf;

/// <summary>
/// The files of an OVF package. <see cref="OvfDirectoryPackage"/> reads an .ovf file and the files next to it.
/// <see cref="OvaPackage"/> reads the files in an .ova tar archive. The reader and the manifest check use only this class.
/// </summary>
public abstract class OvfPackage
{
    /// <summary>The name of the OVF descriptor in the package, for example "web01.ovf".</summary>
    public abstract string DescriptorName { get; }

    /// <summary>
    /// Opens the descriptor.
    /// </summary>
    /// <returns>A readable stream. The caller disposes it.</returns>
    public Stream OpenDescriptor() => OpenFile(DescriptorName);

    /// <summary>
    /// Tells if the package has a file.
    /// </summary>
    /// <param name="href">The file name from the descriptor (ovf:href).</param>
    /// <returns>True when the file is in the package.</returns>
    public abstract bool Contains(string href);

    /// <summary>
    /// Opens a file of the package.
    /// </summary>
    /// <param name="href">The file name from the descriptor or the manifest.</param>
    /// <returns>A readable, seekable stream. The caller disposes it.</returns>
    /// <exception cref="ConversionException">The file is not in the package.</exception>
    public abstract Stream OpenFile(string href);

    /// <summary>
    /// Gives the source of a VMDK disk in the package.
    /// </summary>
    /// <param name="href">The file name from the descriptor.</param>
    /// <returns>The disk source.</returns>
    public abstract DiskImageSource DiskSource(string href);

    /// <summary>
    /// Gives the name of the manifest: the name of the descriptor with ".mf". Null when the package has no manifest.
    /// </summary>
    /// <returns>The manifest name, or null.</returns>
    public string? ManifestName()
    {
        string name = Path.ChangeExtension(DescriptorName, ".mf");
        return Contains(name) ? name : null;
    }

    /// <summary>
    /// Makes sure that a file name from the descriptor is a plain relative name. A name with ".." or a full path could
    /// read a file outside the package.
    /// </summary>
    /// <param name="href">The file name.</param>
    /// <returns>The name with "\" changed to "/".</returns>
    /// <exception cref="ConversionException">The name is not a relative name in the package.</exception>
    protected static string CheckHref(string href)
    {
        string name = href.Replace('\\', '/');
        if (name.Length == 0 || name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(p => p == ".."))
        {
            throw new ConversionException($"The OVF package refers to the file \"{href}\" outside the package. The import uses only files in the package.");
        }

        return name;
    }
}

/// <summary>
/// An OVF package as an .ovf file with the disk and manifest files in the same folder.
/// </summary>
public sealed class OvfDirectoryPackage : OvfPackage
{
    private readonly HostFileMap _files;
    private readonly string _folder;

    /// <summary>
    /// Makes the package.
    /// </summary>
    /// <param name="ovfHostPath">The path of the .ovf file on the host.</param>
    /// <param name="files">Opens the files on the host.</param>
    public OvfDirectoryPackage(string ovfHostPath, HostFileMap files)
    {
        _files = files;
        _folder = HostPath.GetFolder(ovfHostPath);
        DescriptorName = HostPath.GetFileName(ovfHostPath);
    }

    /// <inheritdoc />
    public override string DescriptorName { get; }

    /// <inheritdoc />
    public override bool Contains(string href) => _files.FileExists(PathOf(href));

    /// <inheritdoc />
    public override Stream OpenFile(string href) =>
        Contains(href) ? _files.OpenRead(PathOf(href)) : throw new ConversionException($"The file \"{href}\" of the OVF package is not in the folder \"{_folder}\".");

    /// <inheritdoc />
    public override DiskImageSource DiskSource(string href)
    {
        return new VmdkFileSource(PathOf(href), _files.ToLocal);
    }

    /// <summary>
    /// Gives the host path of a package file.
    /// </summary>
    /// <param name="href">The file name.</param>
    /// <returns>The path on the host.</returns>
    private string PathOf(string href) => HostPath.Combine(_folder, CheckHref(href));
}

/// <summary>
/// An OVF package in one .ova file (a tar archive). The disks are read in place, without extraction.
/// </summary>
public sealed class OvaPackage : OvfPackage
{
    private readonly HostFileMap _files;
    private readonly string _hostPath;
    private readonly Dictionary<string, TarEntry> _entries;

    /// <summary>
    /// Makes the package and reads the list of files.
    /// </summary>
    /// <param name="ovaHostPath">The path of the .ova file on the host.</param>
    /// <param name="files">Opens the files on the host.</param>
    /// <exception cref="ConversionException">The archive has no .ovf descriptor.</exception>
    public OvaPackage(string ovaHostPath, HostFileMap files)
    {
        _files = files;
        _hostPath = ovaHostPath;
        using (Stream archive = files.OpenRead(ovaHostPath))
        {
            _entries = new Dictionary<string, TarEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (TarEntry entry in TarArchive.ReadEntries(archive))
            {
                _entries[NormalizeName(entry.Name)] = entry;
            }
        }

        // The OVF standard puts the descriptor first. Accept it at any position, but only in the top folder.
        DescriptorName = _entries.Keys.FirstOrDefault(n => n.EndsWith(".ovf", StringComparison.OrdinalIgnoreCase) && !n.Contains('/'))
            ?? throw new ConversionException("The OVA package has no .ovf descriptor.");
    }

    /// <inheritdoc />
    public override string DescriptorName { get; }

    /// <inheritdoc />
    public override bool Contains(string href) => _entries.ContainsKey(NormalizeName(CheckHref(href)));

    /// <inheritdoc />
    public override Stream OpenFile(string href)
    {
        if (!_entries.TryGetValue(NormalizeName(CheckHref(href)), out TarEntry entry))
        {
            throw new ConversionException($"The file \"{href}\" is not in the OVA package.");
        }

        return new StreamWindow(_files.OpenRead(_hostPath), entry.Offset, entry.Size, ownsParent: true);
    }

    /// <inheritdoc />
    public override DiskImageSource DiskSource(string href) => new VmdkStreamSource(href, () => OpenFile(href));

    /// <summary>
    /// Removes a leading "./" from an archive name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The name without "./".</returns>
    private static string NormalizeName(string name) => name.StartsWith("./", StringComparison.Ordinal) ? name[2..] : name;
}
