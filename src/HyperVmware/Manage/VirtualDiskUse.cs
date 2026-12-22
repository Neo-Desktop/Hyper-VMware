namespace HyperVmware.Manage;

/// <summary>
/// A virtual machine that uses a disk.
/// </summary>
/// <param name="Id">The virtual machine GUID.</param>
/// <param name="Name">The display name.</param>
public sealed record DiskUser(string Id, string Name);

/// <summary>
/// A disk that a virtual machine or one of its snapshots refers to.
/// </summary>
/// <param name="User">The virtual machine.</param>
/// <param name="Path">The disk path.</param>
public sealed record VmDiskReference(DiskUser User, string Path);

/// <summary>
/// The virtual machines that need one disk file.
/// The class does not use Hyper-V, so that the tests can run on all platforms.
/// </summary>
/// <param name="Direct">The virtual machines that refer to the disk.</param>
/// <param name="AsParent">The virtual machines that use a child of the disk, for example a snapshot or a linked clone.</param>
public sealed record VirtualDiskUse(IReadOnlyList<DiskUser> Direct, IReadOnlyList<DiskUser> AsParent)
{
    /// <summary>A disk that no virtual machine uses.</summary>
    public static VirtualDiskUse None { get; } = new(Array.Empty<DiskUser>(), Array.Empty<DiskUser>());

    /// <summary>
    /// Finds the virtual machines that need a disk. Each disk goes to <paramref name="parentOf"/> one time at most,
    /// because a parent query is a slow call to the host.
    /// </summary>
    /// <param name="path">The disk.</param>
    /// <param name="references">The disks of all the virtual machines and snapshots of the host.</param>
    /// <param name="parentOf">Gives the parent of a disk, or null for a disk without a parent or a disk that the host cannot read.</param>
    /// <returns>The virtual machines, sorted by name.</returns>
    public static VirtualDiskUse Find(string path, IEnumerable<VmDiskReference> references, Func<string, string?> parentOf)
    {
        string wanted = VmDiskCleanupPlan.Normalize(path);
        var direct = new Dictionary<string, DiskUser>(StringComparer.OrdinalIgnoreCase);
        var asParent = new Dictionary<string, DiskUser>(StringComparer.OrdinalIgnoreCase);

        // True when the chain above the disk has the wanted disk. The disks that share a parent use the result again.
        var hasWantedParent = new Dictionary<string, bool>(VmDiskCleanupPlan.PathComparer);
        foreach (VmDiskReference reference in references)
        {
            string current = VmDiskCleanupPlan.Normalize(reference.Path);
            if (VmDiskCleanupPlan.PathComparer.Equals(current, wanted))
            {
                direct.TryAdd(reference.User.Id, reference.User);
                continue;
            }

            var walked = new List<string>();
            bool found = false;
            while (current.Length > 0 && !found && !hasWantedParent.TryGetValue(current, out found))
            {
                // The value is false until the walk ends. Thus, a loop in the parents stops the walk.
                hasWantedParent[current] = false;
                walked.Add(current);
                current = VmDiskCleanupPlan.Normalize(parentOf(current));
                found = VmDiskCleanupPlan.PathComparer.Equals(current, wanted);
            }

            if (found)
            {
                asParent.TryAdd(reference.User.Id, reference.User);
                walked.ForEach(disk => hasWantedParent[disk] = true);
            }
        }

        return new VirtualDiskUse(Sorted(direct), Sorted(asParent));
    }

    /// <summary>
    /// Makes a text with the names of virtual machines, for example "Web01, Web02 and 3 more".
    /// </summary>
    /// <param name="users">The virtual machines.</param>
    /// <returns>The text.</returns>
    public static string Names(IReadOnlyCollection<DiskUser> users)
    {
        const int Shown = 3;
        string names = string.Join(", ", users.Take(Shown).Select(u => u.Name));
        return users.Count > Shown ? $"{names} and {users.Count - Shown} more" : names;
    }

    /// <summary>
    /// Sorts the virtual machines by name.
    /// </summary>
    /// <param name="users">The virtual machines by GUID.</param>
    /// <returns>The sorted list.</returns>
    private static List<DiskUser> Sorted(Dictionary<string, DiskUser> users) =>
        users.Values.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();
}
