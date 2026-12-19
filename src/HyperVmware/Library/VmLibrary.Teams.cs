namespace HyperVmware.Library;

/// <summary>
/// The team part of <see cref="VmLibrary"/>: team settings of folders, the members of a group in start order,
/// and the transfer of library data when a virtual machine moves to a different host.
/// </summary>
public sealed partial class VmLibrary
{
    /// <summary>
    /// Gives true when a folder is a team.
    /// </summary>
    /// <param name="folderId">The folder identifier. Null gives false.</param>
    /// <returns>True when the folder is there and has team settings.</returns>
    public bool IsTeam(string? folderId) => FindFolder(folderId)?.Team is not null;

    /// <summary>
    /// Gives a copy of the team settings of a folder.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <returns>A copy of the settings, or null when the folder is not a team or is not there.</returns>
    public LibraryTeam? GetTeam(string? folderId) => FindFolder(folderId)?.Team?.Clone();

    /// <summary>
    /// Makes a folder a team, changes its team settings, or makes it a usual folder again.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <param name="team">The new settings. Null makes the folder a usual folder. The library keeps a clean copy.</param>
    /// <exception cref="LibraryException">The folder is not there.</exception>
    public void SetTeam(string folderId, LibraryTeam? team)
    {
        LibraryFolder folder = GetFolder(folderId);
        LibraryTeam? clean = LibraryTeam.Normalize(team);
        if (LibraryTeam.AreEqual(folder.Team, clean))
        {
            return;
        }

        folder.Team = clean;
        OnChanged();
    }

    /// <summary>
    /// Finds the team of a virtual machine: the nearest folder, from the folder of the virtual machine up to the top level, that is a team.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The team folder, or null when the virtual machine is not in a team.</returns>
    public LibraryFolder? FindTeamOf(string vmId)
    {
        string? folderId = GetFolderId(vmId);

        // The step limit stops a loop in data that is not repaired yet.
        for (int steps = 0; folderId is not null && steps <= _folders.Count; steps++)
        {
            if (!_folders.TryGetValue(folderId, out LibraryFolder? folder))
            {
                return null;
            }

            if (folder.Team is not null)
            {
                return folder;
            }

            folderId = folder.ParentId;
        }

        return null;
    }

    /// <summary>
    /// Gives the members of a folder group in start order: the virtual machines in the folder and in its subfolders.
    /// For a team, the members in <see cref="LibraryTeam.StartOrder"/> come first, in that order, and the other
    /// members follow in name order. For a usual folder, all members are in name order.
    /// </summary>
    /// <typeparam name="T">The virtual machine type.</typeparam>
    /// <param name="folderId">The folder identifier. Null gives all the virtual machines of the host.</param>
    /// <param name="vms">All the virtual machines of the host.</param>
    /// <returns>The members in start order. Empty when the folder is not there.</returns>
    public IReadOnlyList<T> GetGroupMembers<T>(string? folderId, IEnumerable<T> vms)
        where T : ILibrarySearchable
    {
        if (folderId is not null && !_folders.ContainsKey(folderId))
        {
            return Array.Empty<T>();
        }

        List<T> members = folderId is null
            ? vms.ToList()
            : vms.Where(vm => IsInside(GetFolderId(vm.Id), folderId)).ToList();
        return OrderMembers(members, FindFolder(folderId)?.Team?.StartOrder);
    }

    /// <summary>
    /// Gives the virtual machines that have a tag, in name order. A tag group has no start order.
    /// </summary>
    /// <typeparam name="T">The virtual machine type.</typeparam>
    /// <param name="tag">The tag. Case is ignored.</param>
    /// <param name="vms">All the virtual machines of the host.</param>
    /// <returns>The virtual machines with the tag, in name order.</returns>
    public IReadOnlyList<T> GetTagMembers<T>(string tag, IEnumerable<T> vms)
        where T : ILibrarySearchable =>
        OrderMembers(vms.Where(vm => GetTags(vm.Id).Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList(), null);

    /// <summary>
    /// Finds a folder by its path, for example "Lab / Web". Case is ignored.
    /// </summary>
    /// <param name="path">The folder path. An empty path gives null (the top level).</param>
    /// <returns>The folder identifier, or null when no folder has the path.</returns>
    public string? FindFolderByPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        foreach (LibraryFolder folder in _folders.Values)
        {
            if (GetFolderPath(folder.Id).Equals(path, StringComparison.CurrentCultureIgnoreCase))
            {
                return folder.Id;
            }
        }

        return null;
    }

    /// <summary>
    /// Moves the library data of a virtual machine to the library of a different host, after the virtual machine
    /// moved to that host. The target keeps the tags and the template mode, and puts the virtual machine in the folder with the same path,
    /// or at the top level when the target has no such folder. The source forgets the virtual machine and removes it
    /// from the start order of its teams.
    /// </summary>
    /// <param name="source">The library of the old host.</param>
    /// <param name="target">The library of the new host.</param>
    /// <param name="vmId">The virtual machine GUID. A migration keeps the GUID.</param>
    public static void TransferEntry(VmLibrary source, VmLibrary target, string vmId)
    {
        if (ReferenceEquals(source, target))
        {
            return;
        }

        IReadOnlyList<string> tags = source.GetTags(vmId).ToList();
        string path = source.GetFolderPath(source.GetFolderId(vmId));
        bool isTemplate = source.IsTemplate(vmId);

        target.MoveVm(vmId, target.FindFolderByPath(path));
        target.SetTags(vmId, tags);
        target.SetTemplate(vmId, isTemplate);
        source.Forget(vmId);
    }

    /// <summary>
    /// Removes all library data of a virtual machine: its folder, its tags and its place in the start order of each team.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    public void Forget(string vmId)
    {
        bool changed = _entries.Remove(vmId);
        foreach (LibraryFolder folder in _folders.Values)
        {
            if (folder.Team is { } team && team.StartOrder.RemoveAll(id => id.Equals(vmId, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                changed = true;
            }
        }

        if (changed)
        {
            OnChanged();
        }
    }

    /// <summary>
    /// Puts members in start order: first the members in <paramref name="startOrder"/>, in that order,
    /// then the other members in name order.
    /// </summary>
    /// <typeparam name="T">The virtual machine type.</typeparam>
    /// <param name="members">The members. The method sorts this list.</param>
    /// <param name="startOrder">The start order, or null for name order only.</param>
    /// <returns>The sorted list.</returns>
    private static IReadOnlyList<T> OrderMembers<T>(List<T> members, IReadOnlyList<string>? startOrder)
        where T : ILibrarySearchable
    {
        Dictionary<string, int>? rank = null;
        if (startOrder is { Count: > 0 })
        {
            rank = new Dictionary<string, int>(startOrder.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < startOrder.Count; i++)
            {
                rank.TryAdd(startOrder[i], i);
            }
        }

        // A rank lookup for each comparison is cheaper than a second list and a merge, and the lists are small.
        members.Sort((a, b) =>
        {
            int ra = rank is not null && rank.TryGetValue(a.Id, out int x) ? x : int.MaxValue;
            int rb = rank is not null && rank.TryGetValue(b.Id, out int y) ? y : int.MaxValue;
            int byRank = ra.CompareTo(rb);
            if (byRank != 0)
            {
                return byRank;
            }

            int byName = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            return byName != 0 ? byName : StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id);
        });
        return members;
    }
}
