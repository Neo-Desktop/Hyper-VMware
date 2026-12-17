using System.Security.Cryptography;
using HyperVmware.GuestAdditions;

namespace HyperVmware.Tools.GuestAdditionsIso;

/// <summary>
/// Writes the Hyper-VMware Guest Additions ISO image and its SHA-256 checksum file.
/// The release workflow uses this tool. It does not need Windows.
/// </summary>
/// <remarks>
/// Usage: GuestAdditionsIso [--output DIR] [--name FILE] [--legacy VMGUEST_ISO]
/// <list type="bullet">
/// <item><c>--output DIR</c>: the folder for the files. The default is "artifacts".</item>
/// <item><c>--name FILE</c>: the file name of the image. The default has the content version, for example "HyperVmware-GuestAdditions-0123456789ab.iso".</item>
/// <item><c>--legacy VMGUEST_ISO</c>: adds the Microsoft integration services for older Windows from this vmguest.iso.</item>
/// </list>
/// </remarks>
internal static class Program
{
    /// <summary>
    /// Reads the command line, writes the image and the checksum file, and prints their paths.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <returns>0 when the files are written, 1 when the vmguest.iso is not usable, 64 when the command line is not correct.</returns>
    private static int Main(string[] args)
    {
        string output = "artifacts";
        string? name = null;
        string? legacy = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--output" when i + 1 < args.Length:
                    output = args[++i];
                    break;
                case "--name" when i + 1 < args.Length:
                    name = args[++i];
                    break;
                case "--legacy" when i + 1 < args.Length:
                    legacy = args[++i];
                    break;
                default:
                    Console.Error.WriteLine("Usage: GuestAdditionsIso [--output DIR] [--name FILE] [--legacy VMGUEST_ISO]");
                    return 64;
            }
        }

        GuestAdditionsImage image = GuestAdditionsImage.Default;
        if (legacy is not null)
        {
            try
            {
                image = image.WithLegacyWindows(legacy);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                Console.Error.WriteLine($"Cannot add the legacy Windows files: {ex.Message}");
                return 1;
            }
        }
        string path = name is null
            ? image.EnsureBuilt(Path.GetFullPath(output))
            : WriteNamed(image, Path.GetFullPath(output), name);

        string checksum = WriteChecksum(path);
        Console.WriteLine($"Version:  {image.Version}");
        Console.WriteLine($"Legacy:   {(image.HasLegacyWindows ? "included" : "not included")}");
        Console.WriteLine($"Image:    {path}");
        Console.WriteLine($"Checksum: {checksum}");
        return 0;
    }

    /// <summary>
    /// Writes the image with a given file name. An existing file with that name is replaced.
    /// </summary>
    /// <param name="image">The image to write.</param>
    /// <param name="directory">The output folder.</param>
    /// <param name="fileName">The file name of the image.</param>
    /// <returns>The full path of the image.</returns>
    private static string WriteNamed(GuestAdditionsImage image, string directory, string fileName)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, fileName);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        image.WriteTo(stream);
        return path;
    }

    /// <summary>
    /// Writes a checksum file in the format of sha256sum, next to the image.
    /// </summary>
    /// <param name="path">The path of the image.</param>
    /// <returns>The path of the checksum file.</returns>
    private static string WriteChecksum(string path)
    {
        using FileStream stream = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        string checksumPath = path + ".sha256";
        File.WriteAllText(checksumPath, $"{hash}  {Path.GetFileName(path)}\n");
        return checksumPath;
    }
}
