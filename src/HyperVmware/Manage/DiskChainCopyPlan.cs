using System.IO;

namespace HyperVmware.Manage;

/// <summary>
/// One disk file to copy.
/// </summary>
/// <param name="Source">The path of the source file.</param>
/// <param name="Target">The path of the new file.</param>
/// <param name="TargetParent">The new path of the parent disk, or null for a disk without a parent.</param>
public sealed record DiskChainCopy(string Source, string Target, string? TargetParent);

/// <summary>
/// Decides how to copy the disks of a virtual machine with snapshots to one folder, so that the snapshots stay.
/// A snapshot disk keeps only the changes to its parent. Thus, the plan has each file of each chain one time,
/// and gives the new parent of each copy. The parents come before their children.
/// The class does not use Hyper-V, so that the tests can run on all platforms.
/// </summary>
public sealed class DiskChainCopyPlan
{
    private readonly Dictionary<string, DiskChainCopy> _bySource = new(VmDiskCleanupPlan.PathComparer);
    private readonly List<DiskChainCopy> _copies = new();

    private DiskChainCopyPlan()
    {
    }

    /// <summary>The files to copy. A parent comes before its children.</summary>
    public IReadOnlyList<DiskChainCopy> Copies => _copies;

    /// <summary>
    /// Makes the plan. Each disk goes to <paramref name="parentOf"/> one time, because a parent query is a slow call to the host.
    /// </summary>
    /// <param name="disks">The disks of the current state and of all the snapshots. A disk can be in the list more than one time.</param>
    /// <param name="parentOf">Gives the parent of a disk, or null for a disk without a parent. It must throw when it cannot read the disk.</param>
    /// <param name="targetFolder">The folder for the copies.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="InvalidOperationException">The parents of a disk make a loop.</exception>
    public static DiskChainCopyPlan Create(IEnumerable<string> disks, Func<string, string?> parentOf, string targetFolder)
    {
        var plan = new DiskChainCopyPlan();
        var usedNames = new HashSet<string>(VmDiskCleanupPlan.PathComparer);
        string folder = targetFolder.TrimEnd('\\', '/');

        foreach (string disk in disks)
        {
            // Walk from the disk to the first file that has no parent or that the plan has already.
            var chain = new Stack<string>();
            var walked = new HashSet<string>(VmDiskCleanupPlan.PathComparer);
            string current = VmDiskCleanupPlan.Normalize(disk);
            while (current.Length > 0 && !plan._bySource.ContainsKey(current))
            {
                if (!walked.Add(current))
                {
                    throw new InvalidOperationException($"The parent disks of {disk} make a loop.");
                }

                chain.Push(current);
                current = VmDiskCleanupPlan.Normalize(parentOf(current));
            }

            string? parentTarget = current.Length > 0 ? plan._bySource[current].Target : null;
            while (chain.TryPop(out string? source))
            {
                string name = source[(source.LastIndexOf('\\') + 1)..];
                var copy = new DiskChainCopy(source, $@"{folder}\{UniqueFileName(name, usedNames)}", parentTarget);
                plan._bySource.Add(source, copy);
                plan._copies.Add(copy);
                parentTarget = copy.Target;
            }
        }

        return plan;
    }

    /// <summary>
    /// Gives the new path of a disk.
    /// </summary>
    /// <param name="source">The path of the source disk.</param>
    /// <returns>The path of the copy.</returns>
    /// <exception cref="KeyNotFoundException">The plan does not have the disk.</exception>
    public string TargetOf(string source) => _bySource[VmDiskCleanupPlan.Normalize(source)].Target;

    /// <summary>
    /// Gives a file name that is not used by another disk of the same operation: "disk.vhdx", then "disk (2).vhdx".
    /// </summary>
    /// <param name="name">The wanted file name.</param>
    /// <param name="usedNames">The names that are used. The method adds the new name.</param>
    /// <returns>The unique file name.</returns>
    public static string UniqueFileName(string name, ISet<string> usedNames)
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        string candidate = name;
        for (int n = 2; !usedNames.Add(candidate); n++)
        {
            candidate = $"{stem} ({n}){extension}";
        }

        return candidate;
    }
}
