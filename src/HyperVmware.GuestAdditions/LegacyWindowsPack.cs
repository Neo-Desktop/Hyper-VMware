using DiscUtils.Iso9660;

namespace HyperVmware.GuestAdditions;

/// <summary>
/// Reads the Microsoft integration services for older Windows (XP, Server 2003, Vista, Server 2008)
/// from a vmguest.iso that the user supplies. Hyper-VMware does not ship these Microsoft files.
/// </summary>
/// <remarks>
/// Windows Server 2012 R2 and older hosts have the image at C:\Windows\System32\vmguest.iso.
/// The files go into the folder <see cref="Folder"/> of the Guest Additions CD. setup.cmd runs
/// support\x86\setup.exe or support\amd64\setup.exe from that folder on an older Windows guest.
/// </remarks>
public static class LegacyWindowsPack
{
    /// <summary>The folder on the Guest Additions CD that holds the legacy files.</summary>
    public const string Folder = "windows/legacy";

    /// <summary>The installers that a usable vmguest.iso contains. One of them is necessary.</summary>
    private static readonly string[] Installers = { "support/x86/setup.exe", "support/amd64/setup.exe" };

    /// <summary>
    /// Reads all files of a vmguest.iso and gives them with paths in <see cref="Folder"/>.
    /// </summary>
    /// <param name="isoPath">The path of vmguest.iso.</param>
    /// <returns>The files, ready to add to a <see cref="GuestAdditionsImage"/>.</returns>
    /// <exception cref="InvalidDataException">The file is not an ISO image, or it has no integration services installer.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static IReadOnlyList<PayloadFile> Read(string isoPath)
    {
        using FileStream stream = File.OpenRead(isoPath);
        if (!CDReader.Detect(stream))
        {
            throw new InvalidDataException($"\"{isoPath}\" is not an ISO 9660 image.");
        }

        stream.Position = 0;
        using var reader = new CDReader(stream, joliet: true);
        var files = new List<PayloadFile>();

        foreach (string name in reader.GetFiles(@"\", "*.*", SearchOption.AllDirectories))
        {
            using Stream content = reader.OpenFile(name, FileMode.Open);
            using var memory = new MemoryStream();
            content.CopyTo(memory);
            files.Add(new PayloadFile($"{Folder}/{NormalizePath(name)}", memory.ToArray()));
        }

        bool hasInstaller = files.Any(f => Installers.Any(i =>
            string.Equals(f.Path, $"{Folder}/{i}", StringComparison.OrdinalIgnoreCase)));
        if (!hasInstaller)
        {
            throw new InvalidDataException(
                $"\"{isoPath}\" does not contain support\\x86\\setup.exe or support\\amd64\\setup.exe. It is not a vmguest.iso.");
        }

        return files;
    }

    /// <summary>
    /// Changes an ISO path, for example "\SUPPORT\X86\SETUP.EXE;1", to the form "SUPPORT/X86/SETUP.EXE".
    /// </summary>
    /// <param name="isoPath">The path that DiscUtils gives. It uses the directory separator of the build host.</param>
    /// <returns>The relative path with forward slashes and without a version suffix.</returns>
    private static string NormalizePath(string isoPath)
    {
        string path = isoPath.Replace('\\', '/').TrimStart('/');
        int version = path.LastIndexOf(';');
        return version >= 0 ? path[..version] : path;
    }
}
