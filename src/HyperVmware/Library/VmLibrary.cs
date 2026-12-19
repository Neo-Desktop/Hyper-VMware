namespace HyperVmware.Library;

/// <summary>
/// The library of one host: a folder tree and the folder and tags of each virtual machine.
/// The class does not use WPF, so that the unit tests can run on each operating system.
/// </summary>
/// <remarks>
/// The class keeps these rules:
/// <list type="bullet">
/// <item>Two folders with the same parent cannot have the same name (case is ignored).</item>
/// <item>A folder cannot move into itself or into one of its subfolders.</item>
/// <item>A virtual machine or a folder that refers to a folder that is not there is at the top level.</item>
/// </list>
/// </remarks>
public sealed partial class VmLibrary
{
    /// <summary>The text between the names in a folder path, for example "Lab / Web".</summary>
    public const string PathSeparator = " / ";

    private readonly Dictionary<string, LibraryFolder> _folders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LibraryEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _pathCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Makes an empty library.
    /// </summary>
    public VmLibrary()
    {
    }

    /// <summary>
    /// Makes a library from stored data. The constructor copies the data and repairs it:
    /// it removes empty names, references to folders that are not there and loops in the folder tree.
    /// </summary>
    /// <param name="data">The stored data. Null gives an empty library.</param>
    public VmLibrary(LibraryData? data)
    {
        if (data is null)
        {
            return;
        }

        foreach (LibraryFolder folder in data.Folders)
        {
            if (string.IsNullOrWhiteSpace(folder.Id) || string.IsNullOrWhiteSpace(folder.Name) || _folders.ContainsKey(folder.Id))
            {
                continue;
            }

            _folders[folder.Id] = new LibraryFolder
            {
                Id = folder.Id,
                Name = folder.Name.Trim(),
                ParentId = folder.ParentId,
                Team = LibraryTeam.Normalize(folder.Team),
            };
        }

        foreach (LibraryFolder folder in _folders.Values)
        {
            if (folder.ParentId is not null && (!_folders.ContainsKey(folder.ParentId) || IsInside(folder.ParentId, folder.Id)))
            {
                folder.ParentId = null;
            }
        }

        foreach ((string vmId, LibraryEntry entry) in data.VirtualMachines)
        {
            string? folderId = entry.FolderId is not null && _folders.ContainsKey(entry.FolderId) ? entry.FolderId : null;
            IReadOnlyList<string> tags = LibraryTags.Normalize(entry.Tags ?? Enumerable.Empty<string>());
            var clean = new LibraryEntry { FolderId = folderId, Tags = tags.ToList(), IsTemplate = entry.IsTemplate };
            if (!clean.IsEmpty)
            {
                _entries[vmId] = clean;
            }
        }
    }

    /// <summary>
    /// Occurs after each change of the folders, of a folder of a virtual machine or of the tags.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>All the folders, in no specified order.</summary>
    public IReadOnlyCollection<LibraryFolder> Folders => _folders.Values;

    /// <summary>
    /// Finds a folder.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <returns>The folder, or null when there is no folder with this identifier.</returns>
    public LibraryFolder? FindFolder(string? folderId)
    {
        return folderId is not null && _folders.TryGetValue(folderId, out LibraryFolder? folder) ? folder : null;
    }

    /// <summary>
    /// Makes a new folder. When the name is already in use in the parent, the method adds a number,
    /// for example "New Folder (2)".
    /// </summary>
    /// <param name="name">The name of the new folder.</param>
    /// <param name="parentId">The parent folder. Null for the top level.</param>
    /// <returns>The new folder.</returns>
    /// <exception cref="LibraryException">The name is empty.</exception>
    public LibraryFolder CreateFolder(string name, string? parentId)
    {
        string clean = CheckName(name);
        parentId = FindFolder(parentId)?.Id;
        string unique = clean;
        for (int i = 2; NameInUse(parentId, unique, null); i++)
        {
            unique = $"{clean} ({i})";
        }

        var folder = new LibraryFolder { Id = Guid.NewGuid().ToString("N"), Name = unique, ParentId = parentId };
        _folders[folder.Id] = folder;
        OnChanged();
        return folder;
    }

    /// <summary>
    /// Gives a new name to a folder.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <param name="name">The new name.</param>
    /// <exception cref="LibraryException">The folder is not there, the name is empty, or the parent has a folder with this name.</exception>
    public void RenameFolder(string folderId, string name)
    {
        LibraryFolder folder = GetFolder(folderId);
        string clean = CheckName(name);
        if (clean == folder.Name)
        {
            return;
        }

        if (NameInUse(folder.ParentId, clean, folder.Id))
        {
            throw new LibraryException($"There is already a folder with the name \"{clean}\" in this location.");
        }

        folder.Name = clean;
        OnChanged();
    }

    /// <summary>
    /// Deletes a folder. Its subfolders and its virtual machines move to the parent of the folder.
    /// The virtual machines on the host do not change.
    /// </summary>
    /// <param name="folderId">The folder identifier. The method does nothing when the folder is not there.</param>
    public void DeleteFolder(string folderId)
    {
        if (!_folders.Remove(folderId, out LibraryFolder? folder))
        {
            return;
        }

        foreach (LibraryFolder child in _folders.Values.Where(f => f.ParentId == folderId).ToList())
        {
            child.ParentId = folder.ParentId;
            child.Name = UniqueSiblingName(folder.ParentId, child.Name, child.Id);
        }

        foreach (LibraryEntry entry in _entries.Values)
        {
            if (entry.FolderId == folderId)
            {
                entry.FolderId = folder.ParentId;
            }
        }

        RemoveEmptyEntries();
        OnChanged();
    }

    /// <summary>
    /// Tells if a folder can move to a new parent.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <param name="newParentId">The new parent. Null for the top level.</param>
    /// <returns>True when the folder is there, the new parent is there (or null), and the new parent is not the folder or one of its subfolders.</returns>
    public bool CanMoveFolder(string folderId, string? newParentId)
    {
        if (!_folders.ContainsKey(folderId))
        {
            return false;
        }

        return newParentId is null || (_folders.ContainsKey(newParentId) && !IsInside(newParentId, folderId));
    }

    /// <summary>
    /// Moves a folder, with all its contents, to a new parent. When the new parent has a folder
    /// with the same name, the method adds a number to the name.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <param name="newParentId">The new parent. Null for the top level.</param>
    /// <exception cref="LibraryException">The move is not possible. See <see cref="CanMoveFolder"/>.</exception>
    public void MoveFolder(string folderId, string? newParentId)
    {
        if (!CanMoveFolder(folderId, newParentId))
        {
            throw new LibraryException("A folder cannot move into itself or into one of its subfolders.");
        }

        LibraryFolder folder = _folders[folderId];
        if (folder.ParentId == newParentId)
        {
            return;
        }

        folder.ParentId = newParentId;
        folder.Name = UniqueSiblingName(newParentId, folder.Name, folder.Id);
        OnChanged();
    }

    /// <summary>
    /// Gives the folder of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The folder identifier, or null when the virtual machine is at the top level.</returns>
    public string? GetFolderId(string vmId)
    {
        return _entries.TryGetValue(vmId, out LibraryEntry? entry) ? entry.FolderId : null;
    }

    /// <summary>
    /// Moves a virtual machine to a folder.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="folderId">The folder identifier. Null, or a folder that is not there, moves the virtual machine to the top level.</param>
    public void MoveVm(string vmId, string? folderId)
    {
        folderId = FindFolder(folderId)?.Id;
        if (GetFolderId(vmId) == folderId)
        {
            return;
        }

        Entry(vmId).FolderId = folderId;
        RemoveEmptyEntries();
        OnChanged();
    }

    /// <summary>
    /// Removes the folder and the tags of a virtual machine, for example after the virtual machine was deleted.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>True when the library had data for the virtual machine.</returns>
    public bool ForgetVm(string vmId)
    {
        if (!_entries.Remove(vmId))
        {
            return false;
        }

        OnChanged();
        return true;
    }

    /// <summary>
    /// Gives the tags of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The tags in sort order. An empty list when the virtual machine has no tags.</returns>
    public IReadOnlyList<string> GetTags(string vmId)
    {
        return _entries.TryGetValue(vmId, out LibraryEntry? entry) ? entry.Tags : Array.Empty<string>();
    }

    /// <summary>
    /// Replaces the tags of a virtual machine. The method removes empty and duplicate tags, then sorts them.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="tags">The new tags.</param>
    public void SetTags(string vmId, IEnumerable<string> tags)
    {
        IReadOnlyList<string> clean = LibraryTags.Normalize(tags);
        if (GetTags(vmId).SequenceEqual(clean, StringComparer.Ordinal))
        {
            return;
        }

        Entry(vmId).Tags = clean.ToList();
        RemoveEmptyEntries();
        OnChanged();
    }

    /// <summary>
    /// Adds one tag to a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="tag">The tag.</param>
    /// <returns>True when the tag was added. False when the virtual machine has the tag already or the tag is empty.</returns>
    public bool AddTag(string vmId, string tag)
    {
        IReadOnlyList<string> tags = GetTags(vmId);
        if (tags.Contains(tag, StringComparer.OrdinalIgnoreCase) || LibraryTags.Clean(tag).Length == 0)
        {
            return false;
        }

        SetTags(vmId, tags.Append(tag));
        return true;
    }

    /// <summary>
    /// Removes one tag from a virtual machine. Case is ignored.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="tag">The tag.</param>
    public void RemoveTag(string vmId, string tag)
    {
        SetTags(vmId, GetTags(vmId).Where(t => !t.Equals(tag, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Tells if template mode is on for a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>True when the virtual machine is a template.</returns>
    public bool IsTemplate(string vmId)
    {
        return _entries.TryGetValue(vmId, out LibraryEntry? entry) && entry.IsTemplate;
    }

    /// <summary>
    /// Turns template mode on or off for a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="isTemplate">True to turn template mode on.</param>
    /// <returns>True when the value changed.</returns>
    public bool SetTemplate(string vmId, bool isTemplate)
    {
        if (IsTemplate(vmId) == isTemplate)
        {
            return false;
        }

        Entry(vmId).IsTemplate = isTemplate;
        RemoveEmptyEntries();
        OnChanged();
        return true;
    }

    /// <summary>
    /// Gives the path of a folder, for example "Lab / Web". The method keeps the paths in a cache until the next change.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <returns>The path, or an empty string for the top level or a folder that is not there.</returns>
    public string GetFolderPath(string? folderId)
    {
        if (folderId is null || !_folders.TryGetValue(folderId, out LibraryFolder? folder))
        {
            return string.Empty;
        }

        if (_pathCache.TryGetValue(folderId, out string? cached))
        {
            return cached;
        }

        string parent = GetFolderPath(folder.ParentId);
        string path = parent.Length == 0 ? folder.Name : parent + PathSeparator + folder.Name;
        _pathCache[folderId] = path;
        return path;
    }

    /// <summary>
    /// Gives the folders in tree order: each folder comes after its parent, and the folders
    /// with the same parent are in name order.
    /// </summary>
    /// <returns>Each folder with its depth. The depth of a top-level folder is 0.</returns>
    public IReadOnlyList<(LibraryFolder Folder, int Depth)> GetFolderTree()
    {
        ILookup<string, LibraryFolder> byParent = _folders.Values.ToLookup(f => f.ParentId ?? string.Empty, StringComparer.Ordinal);
        var result = new List<(LibraryFolder, int)>(_folders.Count);
        AddChildren(string.Empty, 0);
        return result;

        void AddChildren(string parentKey, int depth)
        {
            foreach (LibraryFolder child in byParent[parentKey].OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                result.Add((child, depth));
                AddChildren(child.Id, depth + 1);
            }
        }
    }

    /// <summary>
    /// Copies the library to a data object that the store can write.
    /// </summary>
    /// <returns>A new data object. Changes to it do not change the library.</returns>
    public LibraryData ToData()
    {
        var data = new LibraryData();
        foreach (LibraryFolder folder in _folders.Values.OrderBy(f => f.Id, StringComparer.Ordinal))
        {
            data.Folders.Add(new LibraryFolder { Id = folder.Id, Name = folder.Name, ParentId = folder.ParentId, Team = folder.Team?.Clone() });
        }

        foreach ((string vmId, LibraryEntry entry) in _entries)
        {
            data.VirtualMachines[vmId] = entry.Clone();
        }

        return data;
    }

    /// <summary>
    /// Tells if a folder is the same as an other folder or is below it.
    /// </summary>
    /// <param name="folderId">The folder to examine.</param>
    /// <param name="ancestorId">The possible ancestor.</param>
    /// <returns>True when <paramref name="folderId"/> is <paramref name="ancestorId"/> or is below it.</returns>
    public bool IsInside(string? folderId, string ancestorId)
    {
        // The step limit stops a loop in data that is not repaired yet.
        for (int steps = 0; folderId is not null && steps <= _folders.Count; steps++)
        {
            if (folderId == ancestorId)
            {
                return true;
            }

            folderId = _folders.TryGetValue(folderId, out LibraryFolder? folder) ? folder.ParentId : null;
        }

        return false;
    }

    /// <summary>
    /// Gives a folder or an error.
    /// </summary>
    /// <param name="folderId">The folder identifier.</param>
    /// <returns>The folder.</returns>
    /// <exception cref="LibraryException">The folder is not there.</exception>
    private LibraryFolder GetFolder(string folderId)
    {
        return FindFolder(folderId) ?? throw new LibraryException("The folder is not in the library.");
    }

    /// <summary>
    /// Removes the spaces at the start and at the end of a folder name, and makes sure that it is not empty.
    /// </summary>
    /// <param name="name">The name that the user typed.</param>
    /// <returns>The clean name.</returns>
    /// <exception cref="LibraryException">The name is empty.</exception>
    private static string CheckName(string? name)
    {
        string clean = name?.Trim() ?? string.Empty;
        return clean.Length > 0 ? clean : throw new LibraryException("Type a name for the folder.");
    }

    /// <summary>
    /// Tells if a folder in a parent has a name. Case is ignored.
    /// </summary>
    /// <param name="parentId">The parent folder. Null for the top level.</param>
    /// <param name="name">The name.</param>
    /// <param name="exceptId">A folder to ignore, or null.</param>
    /// <returns>True when an other folder in the parent has the name.</returns>
    private bool NameInUse(string? parentId, string name, string? exceptId)
    {
        return _folders.Values.Any(f => f.ParentId == parentId && f.Id != exceptId && f.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// Gives a name that no other folder in the parent has, by adding a number when necessary.
    /// </summary>
    /// <param name="parentId">The parent folder. Null for the top level.</param>
    /// <param name="name">The name to start from.</param>
    /// <param name="folderId">The folder that gets the name.</param>
    /// <returns>The name, or the name with a number, for example "Lab (2)".</returns>
    private string UniqueSiblingName(string? parentId, string name, string folderId)
    {
        string unique = name;
        for (int i = 2; NameInUse(parentId, unique, folderId); i++)
        {
            unique = $"{name} ({i})";
        }

        return unique;
    }

    /// <summary>
    /// Gives the entry of a virtual machine, and makes a new entry when there is none.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The entry.</returns>
    private LibraryEntry Entry(string vmId)
    {
        if (!_entries.TryGetValue(vmId, out LibraryEntry? entry))
        {
            entry = new LibraryEntry();
            _entries[vmId] = entry;
        }

        return entry;
    }

    /// <summary>
    /// Removes each entry that has no data, so that the stored data stays small.
    /// </summary>
    private void RemoveEmptyEntries()
    {
        foreach (string vmId in _entries.Where(e => e.Value.IsEmpty).Select(e => e.Key).ToList())
        {
            _entries.Remove(vmId);
        }
    }

    /// <summary>
    /// Clears the path cache and sends the <see cref="Changed"/> event.
    /// </summary>
    private void OnChanged()
    {
        _pathCache.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
