using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace HyperVmware.ViewModels.Library;

/// <summary>
/// The view model of the library pane. It shows the libraries of all the hosts in one tree
/// (each host node, then its "Tags" node), and gives one search box for all of them.
/// Each host keeps its own folders and tags in its own <see cref="LibraryViewModel"/>.
/// </summary>
public sealed class LibraryPaneViewModel : ObservableObject
{
    private readonly ObservableCollection<HostViewModel> _hosts;
    private readonly List<LibraryNodeViewModel> _scratch = new();
    private readonly HashSet<LibraryViewModel> _watched = new();
    private string _searchText = string.Empty;
    private string _searchStatus = string.Empty;
    private ILibraryDialogs? _dialogs;

    /// <summary>
    /// Makes the library pane.
    /// </summary>
    /// <param name="hosts">The hosts of the main window. The pane follows the changes of the list.</param>
    /// <param name="currentHost">Gives the host that the menu commands use when they have no node parameter.</param>
    public LibraryPaneViewModel(ObservableCollection<HostViewModel> hosts, Func<HostViewModel?> currentHost)
    {
        _hosts = hosts;
        _hosts.CollectionChanged += (_, _) => SyncHosts();

        NewFolderCommand = new RelayCommand(
            p =>
            {
                LibraryViewModel? library = LibraryOf(p, currentHost());
                library?.NewFolder(p as ContainerNodeViewModel ?? library.HostNode);
            },
            p => LibraryOf(p, currentHost()) is { IsLoaded: true });
        EditTagsCommand = new RelayCommand(p => For((VmItemViewModel)p!)?.EditTags((VmItemViewModel)p!), p => p is VmItemViewModel vm && For(vm) is not null);
        ClearSearchCommand = new RelayCommand(_ => SearchText = string.Empty, _ => _searchText.Length > 0);
    }

    /// <summary>The root nodes of the tree: for each host, its host node and then its "Tags" node when it has tags.</summary>
    public ObservableCollection<LibraryNodeViewModel> Roots { get; } = new();

    /// <summary>The dialogs for names, tags and errors. The pane gives them to the library of each host.</summary>
    public ILibraryDialogs? Dialogs
    {
        get => _dialogs;
        set
        {
            _dialogs = value;
            foreach (HostViewModel host in _hosts)
            {
                host.Library.Dialogs = value;
            }
        }
    }

    /// <summary>
    /// The text in the search box. A change updates the library of each host at once. See <see cref="HyperVmware.Library.LibraryQuery"/> for the syntax.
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

            foreach (HostViewModel host in _hosts)
            {
                host.Library.SearchText = _searchText;
            }

            OnPropertyChanged(nameof(IsSearching));
            UpdateSearchStatus();
        }
    }

    /// <summary>True when the search box has a query.</summary>
    public bool IsSearching => _hosts.Any(h => h.Library.IsSearching);

    /// <summary>The result of the search for all the hosts, for example "2 of 8 virtual machines found". An empty string when there is no search.</summary>
    public string SearchStatus
    {
        get => _searchStatus;
        private set => SetProperty(ref _searchStatus, value);
    }

    /// <summary>Makes a folder in the container node in the parameter, or else at the top level of the current host.</summary>
    public RelayCommand NewFolderCommand { get; }

    /// <summary>Asks for the tags of the virtual machine in the parameter.</summary>
    public RelayCommand EditTagsCommand { get; }

    /// <summary>Clears the search box.</summary>
    public RelayCommand ClearSearchCommand { get; }

    /// <summary>
    /// Gives the library of the host of a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The library, or null when the virtual machine has no host.</returns>
    public LibraryViewModel? For(VmItemViewModel vm) => vm.Host?.Library;

    /// <summary>
    /// Gives the library that owns a tree node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The library, or null when no host of the pane owns the node.</returns>
    public LibraryViewModel? For(LibraryNodeViewModel node)
        => _hosts.Select(h => h.Library).FirstOrDefault(l => l.Owns(node));

    /// <summary>
    /// Updates the search text of the pane from the libraries. Each host calls this after a sync.
    /// </summary>
    public void UpdateSearchStatus()
    {
        if (!IsSearching)
        {
            SearchStatus = string.Empty;
            return;
        }

        int found = _hosts.Sum(h => h.Library.MatchCount);
        int total = _hosts.Sum(h => h.Library.TotalCount);
        SearchStatus = found == 0 ? "No virtual machines found." : $"{found} of {total} virtual machines found.";
    }

    /// <summary>
    /// Gives the library for a command parameter: the library of a node or of a virtual machine, else the library of a host.
    /// </summary>
    /// <param name="parameter">The command parameter.</param>
    /// <param name="fallback">The host to use when the parameter does not give a library.</param>
    /// <returns>The library, or null.</returns>
    private LibraryViewModel? LibraryOf(object? parameter, HostViewModel? fallback) => parameter switch
    {
        LibraryNodeViewModel node => For(node),
        VmItemViewModel vm => For(vm),
        HostViewModel host => host.Library,
        _ => fallback?.Library,
    };

    /// <summary>
    /// Follows the libraries of new hosts, gives them the search and the dialogs, and updates the tree.
    /// </summary>
    private void SyncHosts()
    {
        bool many = _hosts.Count > 1;
        foreach (HostViewModel host in _hosts)
        {
            LibraryViewModel library = host.Library;
            if (_watched.Add(library))
            {
                library.Roots.CollectionChanged += OnRootsChanged;
                library.Dialogs = _dialogs;
                library.SearchText = _searchText;
            }

            library.ShowHostInTagGroup = many;
        }

        foreach (LibraryViewModel gone in _watched.Where(l => _hosts.All(h => h.Library != l)).ToList())
        {
            gone.Roots.CollectionChanged -= OnRootsChanged;
            _watched.Remove(gone);
        }

        SyncRoots();
        OnPropertyChanged(nameof(IsSearching));
        UpdateSearchStatus();
    }

    /// <summary>
    /// Updates the tree when the root nodes of a library change, for example when its "Tags" node comes or goes.
    /// </summary>
    /// <param name="sender">The root list of a library.</param>
    /// <param name="e">Not used.</param>
    private void OnRootsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncRoots();

    /// <summary>
    /// Makes <see cref="Roots"/> the root nodes of all the hosts, in host order.
    /// </summary>
    private void SyncRoots()
    {
        _scratch.Clear();
        foreach (HostViewModel host in _hosts)
        {
            _scratch.AddRange(host.Library.Roots);
        }

        CollectionMerger.MergeByReference(Roots, _scratch);
    }
}
