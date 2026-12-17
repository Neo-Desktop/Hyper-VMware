using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DiscUtils.Iso9660;

namespace HyperVmware.GuestAdditions;

/// <summary>
/// The Hyper-VMware Guest Additions CD. This class holds the guest installers and
/// writes them to an ISO 9660 image with Joliet names.
/// </summary>
/// <remarks>
/// The image name contains a version. The version is a hash of the contents. Thus, a
/// changed installer gives a new file name, and a host never uses an old image by mistake.
/// </remarks>
public sealed class GuestAdditionsImage
{
    /// <summary>
    /// The volume label. The guest shows it as the name of the CD.
    /// </summary>
    /// <remarks>
    /// The label has exactly 16 characters, the Joliet maximum. DiscUtils pads a shorter Joliet
    /// label with single-byte spaces, and Windows then shows wrong characters at the end.
    /// </remarks>
    public const string VolumeLabel = "HYPERVMWARE_ADDS";

    /// <summary>The prefix of the resource names that hold the guest installers.</summary>
    private const string ResourcePrefix = "GuestAdditions/";

    private static readonly Lazy<GuestAdditionsImage> DefaultImage = new(LoadEmbedded);

    private readonly Lazy<string> _version;

    /// <summary>
    /// Makes an image from a list of files.
    /// </summary>
    /// <param name="files">The files of the CD. Each path uses forward slashes and is relative to the root of the CD.</param>
    /// <exception cref="ArgumentException">The list is empty, or two files have the same path.</exception>
    public GuestAdditionsImage(IEnumerable<PayloadFile> files)
    {
        var sorted = files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        if (sorted.Count == 0)
        {
            throw new ArgumentException("The image must contain one or more files.", nameof(files));
        }

        for (int i = 1; i < sorted.Count; i++)
        {
            if (string.Equals(sorted[i - 1].Path, sorted[i].Path, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Two files have the path \"{sorted[i].Path}\".", nameof(files));
            }
        }

        Files = sorted;
        _version = new Lazy<string>(ComputeVersion);
    }

    /// <summary>The image with the guest installers that are in this assembly.</summary>
    public static GuestAdditionsImage Default => DefaultImage.Value;

    /// <summary>The files of the CD, sorted by path.</summary>
    public IReadOnlyList<PayloadFile> Files { get; }

    /// <summary>
    /// The version of the image: the first 12 hexadecimal digits of a SHA-256 hash of all paths and contents.
    /// </summary>
    public string Version => _version.Value;

    /// <summary>The file name of the image, for example "HyperVmware-GuestAdditions-0123456789ab.iso".</summary>
    public string FileName => $"HyperVmware-GuestAdditions-{Version}.iso";

    /// <summary>
    /// Makes a new image with the files of this image and more files.
    /// </summary>
    /// <param name="extra">The files to add. A path must not be in this image already.</param>
    /// <returns>The new image. It has a different <see cref="Version"/>.</returns>
    /// <exception cref="ArgumentException">Two files have the same path.</exception>
    public GuestAdditionsImage WithFiles(IEnumerable<PayloadFile> extra) => new(Files.Concat(extra));

    /// <summary>
    /// Makes a new image that also contains the legacy Windows integration services from a vmguest.iso.
    /// </summary>
    /// <param name="vmguestIsoPath">The path of vmguest.iso.</param>
    /// <returns>The new image.</returns>
    /// <exception cref="InvalidDataException">The file is not a usable vmguest.iso.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public GuestAdditionsImage WithLegacyWindows(string vmguestIsoPath) => WithFiles(LegacyWindowsPack.Read(vmguestIsoPath));

    /// <summary>True when the image contains the legacy Windows integration services.</summary>
    public bool HasLegacyWindows => Files.Any(f => f.Path.StartsWith(LegacyWindowsPack.Folder + "/", StringComparison.Ordinal));

    /// <summary>
    /// Writes the ISO image to a stream.
    /// </summary>
    /// <param name="output">The stream to write to. It must be writable and seekable.</param>
    public void WriteTo(Stream output)
    {
        var builder = new CDBuilder
        {
            UseJoliet = true,
            VolumeIdentifier = VolumeLabel,
        };

        foreach (PayloadFile file in Files)
        {
            // DiscUtils uses the backslash as the directory separator.
            builder.AddFile(file.Path.Replace('/', '\\'), file.Content);
        }

        builder.Build(output);
    }

    /// <summary>
    /// Makes sure that the image is in a directory. The method writes the image only when the file is not there.
    /// </summary>
    /// <param name="directory">The directory for the image. The method makes the directory if it does not exist.</param>
    /// <returns>The full path of the image.</returns>
    public string EnsureBuilt(string directory)
    {
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, FileName);
        if (File.Exists(target))
        {
            return target;
        }

        // Write to a temporary file first, so that no other process sees a part of the image.
        string temporary = Path.Combine(directory, $"{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                WriteTo(stream);
            }

            try
            {
                File.Move(temporary, target);
            }
            catch (IOException) when (File.Exists(target))
            {
                // A different process wrote the same image at the same time. Its file is equal to ours.
            }
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        return target;
    }

    /// <summary>
    /// Reads the guest installers from the resources of this assembly.
    /// </summary>
    /// <returns>The image with the embedded files.</returns>
    private static GuestAdditionsImage LoadEmbedded()
    {
        Assembly assembly = typeof(GuestAdditionsImage).Assembly;
        var files = new List<PayloadFile>();

        foreach (string name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            using Stream stream = assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"The resource \"{name}\" cannot be read.");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);

            // A build on Windows puts backslashes in the resource name.
            string path = name[ResourcePrefix.Length..].Replace('\\', '/');
            files.Add(new PayloadFile(path, memory.ToArray()));
        }

        return new GuestAdditionsImage(files);
    }

    /// <summary>
    /// Calculates <see cref="Version"/> from the paths and the contents of all files.
    /// </summary>
    /// <returns>Twelve lowercase hexadecimal digits.</returns>
    private string ComputeVersion()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[sizeof(long)];

        foreach (PayloadFile file in Files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file.Path));
            BitConverter.TryWriteBytes(length, (long)file.Content.Length);
            hash.AppendData(length);
            hash.AppendData(file.Content);
        }

        return Convert.ToHexString(hash.GetHashAndReset(), 0, 6).ToLowerInvariant();
    }
}

/// <summary>
/// One file on the Guest Additions CD.
/// </summary>
/// <param name="Path">The path relative to the root of the CD, with forward slashes. Example: "linux/install.sh".</param>
/// <param name="Content">The bytes of the file.</param>
public sealed record PayloadFile(string Path, byte[] Content);
