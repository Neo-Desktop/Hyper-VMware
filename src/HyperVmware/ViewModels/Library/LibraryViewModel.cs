using System.Collections.ObjectModel;
using HyperVmware.Library;

namespace HyperVmware.ViewModels.Library;

/// <summary>
/// The view model of the library pane: the host node with its folders and virtual machines,
/// the "Tags" node, and the search box. It keeps the folders and tags of each host in an <see cref="ILibraryStore"/>.
/// </summary>
public sealed class LibraryViewModel : ObservableObject
{
    private const string DialogTitle = "Library";

    private readonly IReadOnlyList<VmItemViewModel> _vms;
    private readonly ILibraryStore _store;
    private readonly Dictionary<string, FolderNodeViewModel> _folderNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TagNodeViewModel> _tagNodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<object> _scratch = new();
    private HashSet<LibraryNodeViewModel>? _collapsedBeforeSearch;
    private VmLibrary _library = new();
    private LibraryQuery _query = LibraryQuery.All;
    private string _host = string.Empty;
    private string _searchText = string.Empty;
    private string _searchStatus = string.Empty;

    /// <summary>
    /// Makes the library view model.
    /// </summary>
    /// <param name="vms">The virtual machines of the host. The library reads the list at each <see cref="Sync"/>.</param>
    /// <param name="store">The store for the folders and tags.</param>
    public LibraryViewModel(IReadOnlyList<VmItemViewModel> vms, ILibraryStore store)
    {
        _vms = vms;
        _store = store;
        HostNode = new HostNodeViewModel(this);
        TagGroup = new TagGroupNodeViewModel(this);
        Roots.Add(HostNode);
        _library.Changed += OnLibraryChanged;

        NewFolderCommand = new RelayCommand(p => NewFolder(p as ContainerNodeViewModel ?? HostNode), _ => HostName.Length > 0);
        RenameFolderCommand = new RelayCommand(p => RenameFolder((FolderNodeViewModel)p!), p => p is FolderNodeViewModel);
        DeleteFolderCommand = new RelayCommand(p => DeleteFolder((FolderNodeViewModel)p!), p => p is FolderNodeViewModel);
        EditTagsCommand = new RelayCommand(p => EditTags((VmItemViewModel)p!), p => p is VmItemViewModel);
        ClearSearchCommand = new RelayCommand(_ => SearchText = string.Empty, _ => _searchText.Length > 0);
    }

    /// <summary>The root nodes of the tree: the host node, then the "Tags" node when a virtual machine has a tag.</summary>
    public ObservableCollection<LibraryNodeViewModel> Roots { get; } = new();

    /// <summary>The host node.</summary>
    public HostNodeViewModel HostNode { get; }

    /// <summary>The "Tags" node.</summary>
    public TagGroupNodeViewModel TagGroup { get; }

    /// <summary>The library data of the connected host.</summary>
    public VmLibrary Library => _library;

    /// <summary>The host name. An empty string before the first connection.</summary>
    public string HostName => _host;

    /// <summary>The dialogs for names, tags and errors. Null shows no dialogs: the commands that need text do nothing.</summary>
    public ILibraryDialogs? Dialogs { get; set; }

    /// <summary>
    /// The text in the search box. A change updates the tree at once. See <see cref="LibraryQuery"/> for the syntax.
    /// </summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value ?? string.Empty))
            {
                return;
            }

            LibraryQuery query = LibraryQuery.Parse(_searchText);
            if (query.IsEmpty != _query.IsEmpty)
            {
                RememberOrRestoreExpansion(query.IsEmpty);
            }

            _query = query;
            OnPropertyChanged(nameof(IsSearching));
            Sync();
        }
    }

    /// <summary>True when the search box has a query.</summary>
    public bool IsSearching => !_query.IsEmpty;

    /// <summary>The result of the search, for example "2 of 5 virtual machines found". An empty string when there is no search.</summary>
    public string SearchStatus
    {
        get => _searchStatus;
        private set => SetProperty(ref _searchStatus, value);
    }

    /// <summary>Makes a folder in the container node in the parameter (the host node when it is null).</summary>
    public RelayCommand NewFolderCommand { get; }

    /// <summary>Gives a new name to the folder node in the parameter.</summary>
    public RelayCommand RenameFolderCommand { get; }

    /// <summary>Deletes the folder node in the parameter. Its contents move to its parent.</summary>
    public RelayCommand DeleteFolderCommand { get; }

    /// <summary>Asks for the tags of the virtual machine in the parameter.</summary>
    public RelayCommand EditTagsCommand { get; }

    /// <summary>Clears the search box.</summary>
    public RelayCommand ClearSearchCommand { get; }

    /// <summary>
    /// Reads the library of a host from the store, and shows it. Call this after each new connection.
    /// </summary>
    /// <param name="host">The host name.</param>
    public void Load(string host)
    {
        _library.Changed -= OnLibraryChanged;
        _library = new VmLibrary(_store.Load(host));
        _library.Changed += OnLibraryChanged;
        _host = host;
        _folderNodes.Clear();
        _tagNodes.Clear();
        HostNode.Children.Clear();
        TagGroup.Children.Clear();
        OnPropertyChanged(nameof(HostName));
        OnPropertyChanged(nameof(Library));
        HostNode.RefreshText();
        Sync();
    }

    /// <summary>
    /// Changes the tree to agree with the virtual machine list, the library data and the search.
    /// The same node and virtual machine instances stay in the tree, so the selection and the expanded state stay the same.
    /// </summary>
    public void Sync()
    {
        foreach (VmItemViewModel vm in _vms)
        {
            vm.SetLibraryInfo(_library.GetTags(vm.Id), _library.GetFolderPath(_library.GetFolderId(vm.Id)));
        }

        LibraryLayout<VmItemViewModel> layout = LibraryLayout<VmItemViewModel>.Build(_library, _vms, _query);

        SyncContainer(HostNode, layout);
        foreach (string gone in _folderNodes.Keys.Where(id => _library.FindFolder(id) is null).ToList())
        {
            _folderNodes.Remove(gone);
        }

        SyncTags(layout);

        int total = _vms.Count;
        SearchStatus = _query.IsEmpty
            ? string.Empty
            : layout.MatchCount == 0
                ? "No virtual machines found."
                : $"{layout.MatchCount} of {total} virtual machines found.";
    }

    /// <summary>
    /// Asks for a name and makes a folder in a container.
    /// </summary>
    /// <param name="parent">The host node or a folder node.</param>
    /// <returns>The new folder node, or null when the user cancels.</returns>
    public FolderNodeViewModel? NewFolder(ContainerNodeViewModel parent)
    {
        string? name = Dialogs?.AskText("New Folder", "Type a name for the new folder.", "New Folder");
        if (name is null)
        {
            return null;
        }

        string? id = Run(() => _library.CreateFolder(name, parent.FolderId).Id);
        parent.IsExpanded = true;
        return id is not null && _folderNodes.TryGetValue(id, out FolderNodeViewModel? node) ? node : null;
    }

    /// <summary>
    /// Asks for a new name for a folder and applies it.
    /// </summary>
    /// <param name="folder">The folder node.</param>
    public void RenameFolder(FolderNodeViewModel folder)
    {
        string? name = Dialogs?.AskText("Rename Folder", "Type a new name for the folder.", folder.Name);
        if (name is not null)
        {
            Run(() => _library.RenameFolder(folder.FolderId, name));
        }
    }

    /// <summary>
    /// Deletes a folder. Its subfolders and virtual machines move to its parent. The virtual machines on the host do not change.
    /// </summary>
    /// <param name="folder">The folder node.</param>
    public void DeleteFolder(FolderNodeViewModel folder) => _library.DeleteFolder(folder.FolderId);

    /// <summary>
    /// Moves a virtual machine to a folder.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="folderId">The folder. Null for the top level.</param>
    public void MoveVm(VmItemViewModel vm, string? folderId) => _library.MoveVm(vm.Id, folderId);

    /// <summary>
    /// Moves a folder, with its contents, to a new parent.
    /// </summary>
    /// <param name="folder">The folder node.</param>
    /// <param name="parentId">The new parent folder. Null for the top level.</param>
    public void MoveFolder(FolderNodeViewModel folder, string? parentId) => Run(() => _library.MoveFolder(folder.FolderId, parentId));

    /// <summary>
    /// Adds a tag to a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="tag">The tag.</param>
    public void AddTag(VmItemViewModel vm, string tag) => _library.AddTag(vm.Id, tag);

    /// <summary>
    /// Asks for the tags of a virtual machine and applies them. The message shows the tags in use, so that the user can type the same form.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    public void EditTags(VmItemViewModel vm)
    {
        string inUse = LibraryTags.Format(_tagNodes.Values.Select(t => t.Tag).OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase));
        string message = $"Type the tags for \"{vm.Name}\". Put a comma between the tags.";
        if (inUse.Length > 0)
        {
            message += $"\n\nTags in use: {inUse}";
        }

        string? text = Dialogs?.AskText("Edit Tags", message, vm.TagsText);
        if (text is not null)
        {
            _library.SetTags(vm.Id, LibraryTags.Parse(text));
        }
    }

    /// <summary>
    /// Gives the targets for the "Move to Folder" menu: the top level, then each folder in tree order.
    /// </summary>
    /// <returns>Each target with its folder identifier (null for the top level), its display name and its depth.</returns>
    public IReadOnlyList<(string? FolderId, string Name, int Depth)> GetFolderChoices()
    {
        var result = new List<(string?, string, int)> { (null, string.IsNullOrEmpty(_host) ? "Top level" : _host, 0) };
        result.AddRange(_library.GetFolderTree().Select(t => ((string?)t.Folder.Id, t.Folder.Name, t.Depth + 1)));
        return result;
    }

    /// <summary>
    /// Saves the library and updates the tree after each change of the library data.
    /// </summary>
    /// <param name="sender">The library.</param>
    /// <param name="e">Not used.</param>
    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (_host.Length > 0)
        {
            _store.Save(_host, _library.ToData());
        }

        foreach (FolderNodeViewModel node in _folderNodes.Values)
        {
            node.RefreshText();
        }

        Sync();
    }

    /// <summary>
    /// Changes the children of a container node: first the visible subfolders, then the found virtual machines.
    /// The method calls itself for each subfolder.
    /// </summary>
    /// <param name="node">The container node.</param>
    /// <param name="layout">The layout.</param>
    private void SyncContainer(ContainerNodeViewModel node, LibraryLayout<VmItemViewModel> layout)
    {
        IReadOnlyList<string> folderIds = layout.GetChildFolders(node.FolderId);
        var children = new List<object>(folderIds.Count + layout.GetVms(node.FolderId).Count);
        foreach (string id in folderIds)
        {
            if (!_folderNodes.TryGetValue(id, out FolderNodeViewModel? child))
            {
                child = new FolderNodeViewModel(this, id);
                _folderNodes[id] = child;
            }

            if (!_query.IsEmpty)
            {
                // Show all the results.
                child.IsExpanded = true;
            }

            children.Add(child);
            SyncContainer(child, layout);
        }

        children.AddRange(layout.GetVms(node.FolderId));
        CollectionSync.Apply(node.Children, children);
    }

    /// <summary>
    /// Changes the "Tags" node and its tag nodes. The "Tags" node is in the tree only when there is a tag.
    /// </summary>
    /// <param name="layout">The layout.</param>
    private void SyncTags(LibraryLayout<VmItemViewModel> layout)
    {
        _scratch.Clear();
        var liveTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string tag, IReadOnlyList<VmItemViewModel> vms) in layout.Tags)
        {
            if (!_tagNodes.TryGetValue(tag, out TagNodeViewModel? node))
            {
                node = new TagNodeViewModel(this, tag);
                _tagNodes[tag] = node;
            }

            node.SetTag(tag);
            if (CollectionSync.Apply(node.Children, vms.Cast<object>().ToList()))
            {
                node.RefreshText();
            }

            _scratch.Add(node);
            liveTags.Add(tag);
        }

        // During a search, keep the nodes of hidden tags, so that they keep their expanded state.
        foreach (string gone in _tagNodes.Keys.Where(t => _query.IsEmpty && !liveTags.Contains(t)).ToList())
        {
            _tagNodes.Remove(gone);
        }

        CollectionSync.Apply(TagGroup.Children, _scratch);
        bool wanted = TagGroup.Children.Count > 0;
        if (wanted && !Roots.Contains(TagGroup))
        {
            Roots.Add(TagGroup);
        }
        else if (!wanted)
        {
            Roots.Remove(TagGroup);
        }
    }

    /// <summary>
    /// Keeps the expanded state of the nodes when a search starts, and puts it back when the search stops.
    /// The search expands all nodes with results, and the user must not lose the old state.
    /// </summary>
    /// <param name="searchStops">True when the search stops, false when it starts.</param>
    private void RememberOrRestoreExpansion(bool searchStops)
    {
        IEnumerable<LibraryNodeViewModel> nodes = _folderNodes.Values.Cast<LibraryNodeViewModel>().Append(HostNode);
        if (!searchStops)
        {
            _collapsedBeforeSearch = nodes.Where(n => !n.IsExpanded).ToHashSet();
            HostNode.IsExpanded = true;
            return;
        }

        if (_collapsedBeforeSearch is not null)
        {
            // A folder that was made during the search is not in the set, so it stays expanded.
            foreach (LibraryNodeViewModel node in nodes)
            {
                node.IsExpanded = !_collapsedBeforeSearch.Contains(node);
            }

            _collapsedBeforeSearch = null;
        }
    }

    /// <summary>
    /// Runs a library operation, and shows the error to the user when the operation fails.
    /// </summary>
    /// <param name="action">The operation.</param>
    private void Run(Action action) => Run<object?>(() =>
    {
        action();
        return null;
    });

    /// <summary>
    /// Runs a library operation that gives a value, and shows the error to the user when the operation fails.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="action">The operation.</param>
    /// <returns>The value, or the default value when the operation fails.</returns>
    private T? Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (LibraryException ex)
        {
            Dialogs?.ShowError(DialogTitle, ex.Message);
            return default;
        }
    }
}
