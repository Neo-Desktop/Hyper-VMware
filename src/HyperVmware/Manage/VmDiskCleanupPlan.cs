namespace HyperVmware.Manage;

/// <summary>
/// Decides which virtual hard disk files Delete from Disk can remove.
/// A disk of the deleted virtual machine is kept when another virtual machine uses it directly,
/// or when it is a parent in the differencing chain of a disk of another virtual machine (for example a linked clone).
/// The class does not use Hyper-V, so that the tests can run on all platforms.
/// </summary>
/// <param name="Delete">The disks to delete, in the order of the input.</param>
/// <param name="Keep">The disks to keep, in the order of the input.</param>
public sealed record VmDiskCleanupPlan(IReadOnlyList<string> Delete, IReadOnlyList<string> Keep)
{
    /// <summary>The comparer for disk paths. Windows paths do not use case.</summary>
    public static StringComparer PathComparer { get; } = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Makes the plan. Each disk path goes to <paramref name="parentOf"/> one time at most,
    /// because a parent query is a slow call to the host.
    /// </summary>
    /// <param name="ownDisks">The disks of the virtual machine to delete: the current disks and the disks of all its snapshots.</param>
    /// <param name="otherDisks">The disks of all the other virtual machines and snapshots on the host.</param>
    /// <param name="parentOf">Gives the parent of a differencing disk, or null for a disk without a parent or a disk that is not there.</param>
    /// <returns>The plan.</returns>
    public static VmDiskCleanupPlan Create(
        IEnumerable<string> ownDisks,
        IEnumerable<string> otherDisks,
        Func<string, string?> parentOf)
    {
        var own = new List<string>();
        var ownKeys = new HashSet<string>(PathComparer);
        foreach (string disk in ownDisks)
        {
            string key = Normalize(disk);
            if (key.Length > 0 && ownKeys.Add(key))
            {
                own.Add(disk.Trim());
            }
        }

        if (own.Count == 0)
        {
            return new VmDiskCleanupPlan(Array.Empty<string>(), Array.Empty<string>());
        }

        HashSet<string> used = UsedByOthers(otherDisks, parentOf);
        var delete = new List<string>();
        var keep = new List<string>();
        foreach (string disk in own)
        {
            (used.Contains(Normalize(disk)) ? keep : delete).Add(disk);
        }

        return new VmDiskCleanupPlan(delete, keep);
    }

    /// <summary>
    /// Gives the normal form of a disk path for comparison: no spaces at the ends and backslashes as separators.
    /// </summary>
    /// <param name="path">The disk path.</param>
    /// <returns>The normal path. Empty for an empty path.</returns>
    public static string Normalize(string? path) =>
        string.IsNullOrWhiteSpace(path) ? string.Empty : path.Trim().Replace('/', '\\');

    /// <summary>
    /// Gives all the disks that the other virtual machines need: their disks and all the parents of their disks.
    /// A loop in the parent chain stops the walk.
    /// </summary>
    /// <param name="otherDisks">The disks of the other virtual machines.</param>
    /// <param name="parentOf">Gives the parent of a differencing disk, or null.</param>
    /// <returns>The normal paths of the disks.</returns>
    private static HashSet<string> UsedByOthers(IEnumerable<string> otherDisks, Func<string, string?> parentOf)
    {
        var used = new HashSet<string>(PathComparer);
        foreach (string disk in otherDisks)
        {
            string current = Normalize(disk);

            // Add returns false for a disk that is known already. Its parents are known too.
            while (current.Length > 0 && used.Add(current))
            {
                current = Normalize(parentOf(current));
            }
        }

        return used;
    }
}
