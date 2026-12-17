namespace HyperVmware.EasyInstall.Iso;

/// <summary>
/// The data that the wizard reads from an installer disc to find the operating system.
/// </summary>
public sealed class IsoVolumeInfo
{
    private readonly HashSet<string> _rootEntries;

    /// <summary>
    /// Makes the disc data.
    /// </summary>
    /// <param name="label">The volume label of the primary volume descriptor.</param>
    /// <param name="rootEntries">The names of the files and folders in the root folder.</param>
    /// <param name="windowsImages">The images in sources\install.wim or install.esd. Empty when there are none.</param>
    public IsoVolumeInfo(string label, IEnumerable<string> rootEntries, IReadOnlyList<WimImage>? windowsImages = null)
    {
        Label = label;
        _rootEntries = new HashSet<string>(rootEntries, StringComparer.OrdinalIgnoreCase);
        WindowsImages = windowsImages ?? Array.Empty<WimImage>();
    }

    /// <summary>The volume label, for example "Ubuntu-Server 24.04.1 LTS amd64".</summary>
    public string Label { get; }

    /// <summary>The names in the root folder, without ISO 9660 version suffixes.</summary>
    public IReadOnlyCollection<string> RootEntries => _rootEntries;

    /// <summary>The Windows images on the disc. Empty for a disc that is not a Windows installer.</summary>
    public IReadOnlyList<WimImage> WindowsImages { get; }

    /// <summary>
    /// Tells if the root folder has a file or a folder with a name. Case is ignored.
    /// </summary>
    /// <param name="name">The name, for example "casper".</param>
    /// <returns>True when the entry is there.</returns>
    public bool HasRootEntry(string name) => _rootEntries.Contains(name);
}
