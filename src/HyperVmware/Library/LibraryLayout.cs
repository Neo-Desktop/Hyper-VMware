namespace HyperVmware.Library;

/// <summary>
/// The contents of the library tree for one search: the visible folders, the virtual machines in each folder,
/// and the virtual machines with each tag. The view model changes the tree to agree with the layout.
/// </summary>
/// <typeparam name="T">The virtual machine type.</typeparam>
public sealed class LibraryLayout<T>
    where T : class, ILibrarySearchable
{
    private static readonly IReadOnlyList<string> NoFolders = Array.Empty<string>();
    private static readonly IReadOnlyList<T> NoVms = Array.Empty<T>();

    private readonly Dictionary<string, List<string>> _childFolders;
    private readonly Dictionary<string, List<T>> _vms;

    /// <summary>
    /// Makes a layout. Use <see cref="Build"/>.
    /// </summary>
    private LibraryLayout(
        Dictionary<string, List<string>> childFolders,
        Dictionary<string, List<T>> vms,
        IReadOnlyList<(string Tag, IReadOnlyList<T> Vms)> tags,
        int matchCount)
    {
        _childFolders = childFolders;
        _vms = vms;
        Tags = tags;
        MatchCount = matchCount;
    }

    /// <summary>
    /// The tags of the found virtual machines in sort order, each with the found virtual machines that have it.
    /// </summary>
    public IReadOnlyList<(string Tag, IReadOnlyList<T> Vms)> Tags { get; }

    /// <summary>The number of virtual machines that the search found.</summary>
    public int MatchCount { get; }

    /// <summary>
    /// Arranges the virtual machines in the folder tree of a library and applies a search.
    /// </summary>
    /// <remarks>
    /// When the query is empty, all folders are visible, also empty folders. When the query has terms,
    /// only the folders that hold a found virtual machine (directly or in a subfolder) are visible.
    /// The time is linear in the number of virtual machines plus the number of folders.
    /// </remarks>
    /// <param name="library">The library.</param>
    /// <param name="vms">All virtual machines of the host. The layout keeps their order in each folder.</param>
    /// <param name="query">The search.</param>
    /// <returns>The layout.</returns>
    public static LibraryLayout<T> Build(VmLibrary library, IReadOnlyList<T> vms, LibraryQuery query)
    {
        var vmsByFolder = new Dictionary<string, List<T>>(StringComparer.Ordinal);
        var visible = new HashSet<string>(StringComparer.Ordinal);
        var tagged = new Dictionary<string, List<T>>(StringComparer.OrdinalIgnoreCase);
        var tagNames = new List<string>();
        int matches = 0;

        for (int i = 0; i < vms.Count; i++)
        {
            T vm = vms[i];
            string? folderId = library.FindFolder(library.GetFolderId(vm.Id))?.Id;
            IReadOnlyList<string> tags = library.GetTags(vm.Id);
            if (!query.Matches(vm, tags, library.GetFolderPath(folderId)))
            {
                continue;
            }

            matches++;
            Add(vmsByFolder, folderId ?? string.Empty, vm);
            ShowWithParents(library, visible, folderId);
            foreach (string tag in tags)
            {
                if (!tagged.ContainsKey(tag))
                {
                    tagNames.Add(tag);
                }

                Add(tagged, tag, vm);
            }
        }

        var childFolders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((LibraryFolder folder, _) in library.GetFolderTree())
        {
            if (query.IsEmpty || visible.Contains(folder.Id))
            {
                Add(childFolders, folder.ParentId ?? string.Empty, folder.Id);
            }
        }

        tagNames.Sort(StringComparer.CurrentCultureIgnoreCase);
        var tagList = tagNames.Select(t => (t, (IReadOnlyList<T>)tagged[t])).ToList();
        return new LibraryLayout<T>(childFolders, vmsByFolder, tagList, matches);
    }

    /// <summary>
    /// Gives the visible subfolders of a folder, in name order.
    /// </summary>
    /// <param name="folderId">The folder. Null for the top level.</param>
    /// <returns>The folder identifiers.</returns>
    public IReadOnlyList<string> GetChildFolders(string? folderId)
    {
        return _childFolders.TryGetValue(folderId ?? string.Empty, out List<string>? list) ? list : NoFolders;
    }

    /// <summary>
    /// Gives the found virtual machines directly in a folder.
    /// </summary>
    /// <param name="folderId">The folder. Null for the top level.</param>
    /// <returns>The virtual machines, in the order of the input list.</returns>
    public IReadOnlyList<T> GetVms(string? folderId)
    {
        return _vms.TryGetValue(folderId ?? string.Empty, out List<T>? list) ? list : NoVms;
    }

    /// <summary>
    /// Marks a folder and all its parents as visible. The walk stops at the first folder that is visible already.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="visible">The visible folders.</param>
    /// <param name="folderId">The folder. Null does nothing.</param>
    private static void ShowWithParents(VmLibrary library, HashSet<string> visible, string? folderId)
    {
        while (folderId is not null && visible.Add(folderId))
        {
            folderId = library.FindFolder(folderId)?.ParentId;
        }
    }

    /// <summary>
    /// Adds a value to the list of a key, and makes the list when necessary.
    /// </summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="map">The lists by key.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    private static void Add<TValue>(Dictionary<string, List<TValue>> map, string key, TValue value)
    {
        if (!map.TryGetValue(key, out List<TValue>? list))
        {
            list = new List<TValue>();
            map[key] = list;
        }

        list.Add(value);
    }
}
