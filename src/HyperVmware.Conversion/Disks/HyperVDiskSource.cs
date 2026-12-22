using DiscUtils;
using DiscUtils.Streams;

namespace HyperVmware.Conversion.Disks;

/// <summary>
/// A Hyper-V virtual hard disk in a file: .vhdx, .vhd, or the .avhdx and .avhd files of snapshots.
/// The base class follows the parent links, so the result is the current state.
/// </summary>
public sealed class HyperVDiskSource : ChainedFileSource
{
    /// <summary>The only logical sector size that VMware guests can use.</summary>
    private const int SupportedSectorSize = 512;

    /// <summary>
    /// Makes the source.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <param name="toLocal">Changes a host path to a path that this computer can open, see <see cref="Import.HostFileMap.ToLocal"/>.</param>
    public HyperVDiskSource(string hostPath, Func<string, string> toLocal)
        : base(hostPath, toLocal)
    {
    }

    /// <summary>
    /// Tells if a path has the extension of a disk that this class can open. A VHD Set (.vhds) is not such a disk.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>True for .vhdx, .avhdx, .vhd and .avhd.</returns>
    public static bool IsSupported(string hostPath) => IsVhdx(hostPath) || HasExtension(hostPath, ".vhd", ".avhd");

    /// <summary>
    /// Tells if a disk file is the file of a snapshot (.avhdx or .avhd).
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>True for a snapshot file.</returns>
    public static bool IsSnapshotFile(string hostPath) => HasExtension(hostPath, ".avhdx", ".avhd");

    /// <inheritdoc />
    protected override VirtualDiskLayer OpenLayer(string hostPath)
    {
        // FileShare.Read: Hyper-V cannot start the virtual machine and change the disk while the disk is read.
        var file = new FileStream(ToLocal(hostPath), FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, FileOptions.RandomAccess);
        try
        {
            if (!IsVhdx(hostPath))
            {
                return new DiscUtils.Vhd.DiskImageFile(file, Ownership.Dispose);
            }

            var layer = new DiscUtils.Vhdx.DiskImageFile(file, Ownership.Dispose);
            if (layer.LogicalSectorSize != SupportedSectorSize)
            {
                throw new InvalidDataException(
                    $"The disk has {layer.LogicalSectorSize}-byte logical sectors. VMware supports only disks with {SupportedSectorSize}-byte logical sectors.");
            }

            return layer;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The disk gives an absolute path and a relative path. After a move of the virtual machine one of them can be old,
    /// so the method uses the first path that exists. The last choice is the file name in the folder of the child.
    /// </remarks>
    protected override string FindParent(string childPath, VirtualDiskLayer child)
    {
        string folder = EasyInstall.Provisioning.HostPath.GetFolder(childPath);
        string[] names = child.GetParentLocations().Select(n => n.Replace('/', '\\')).ToArray();
        if (names.Length == 0)
        {
            throw NoParent(childPath);
        }

        string[] candidates = names
            .Select(n => EasyInstall.Provisioning.HostPath.IsFullPath(n) ? n : Resolve(folder, n))
            .Concat(names.Select(n => EasyInstall.Provisioning.HostPath.Combine(folder, EasyInstall.Provisioning.HostPath.GetFileName(n))))
            .ToArray();
        return candidates.FirstOrDefault(c => File.Exists(ToLocal(c)))
            ?? throw new InvalidDataException($"The parent disk \"{candidates[0]}\" is not on the host.");
    }

    /// <inheritdoc />
    protected override void CheckLink(VirtualDiskLayer child, VirtualDiskLayer parent, string parentPath)
    {
        // The child keeps the identifier of its parent. A different identifier tells that the parent changed after the snapshot.
        (Guid expected, Guid actual) = (child, parent) switch
        {
            (DiscUtils.Vhdx.DiskImageFile c, DiscUtils.Vhdx.DiskImageFile p) => (c.ParentUniqueId, p.UniqueId),
            (DiscUtils.Vhd.DiskImageFile c, DiscUtils.Vhd.DiskImageFile p) => (c.ParentUniqueId, p.UniqueId),
            _ => (Guid.Empty, Guid.Empty),
        };
        if (expected != actual)
        {
            throw new InvalidDataException(
                $"The parent disk \"{EasyInstall.Provisioning.HostPath.GetFileName(parentPath)}\" changed after the snapshot. The snapshot chain is damaged.");
        }
    }

    /// <summary>
    /// Joins a folder and a relative path, and removes the "." and ".." parts.
    /// </summary>
    /// <param name="folder">The folder on the host.</param>
    /// <param name="relative">The relative path.</param>
    /// <returns>The path on the host.</returns>
    internal static string Resolve(string folder, string relative)
    {
        string result = folder;
        foreach (string part in relative.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            result = part switch
            {
                "." => result,
                ".." => EasyInstall.Provisioning.HostPath.GetFolder(result),
                _ => EasyInstall.Provisioning.HostPath.Combine(result, part),
            };
        }

        return result;
    }

    /// <summary>
    /// Tells if a path has the extension of the VHDX format.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>True for .vhdx and .avhdx.</returns>
    private static bool IsVhdx(string hostPath) => HasExtension(hostPath, ".vhdx", ".avhdx");

    /// <summary>
    /// Tells if a path ends with one of some extensions.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <param name="extensions">The extensions with the dot.</param>
    /// <returns>True when the path has one of the extensions.</returns>
    private static bool HasExtension(string hostPath, params string[] extensions) =>
        extensions.Any(e => hostPath.EndsWith(e, StringComparison.OrdinalIgnoreCase));
}
