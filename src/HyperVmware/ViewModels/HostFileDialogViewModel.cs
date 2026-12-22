using HyperVmware.Services;
using HyperVmware.Services.HostFiles;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels;

/// <summary>The type of path that a file dialog gives.</summary>
public enum HostFileMode
{
    /// <summary>A file that exists.</summary>
    OpenFile,

    /// <summary>The path of a new file.</summary>
    SaveFile,

    /// <summary>A folder that exists.</summary>
    Folder,
}

/// <summary>
/// The values that a file dialog needs. The Windows dialogs and the dialog for a remote host use the same values.
/// </summary>
/// <param name="Mode">The type of path to select.</param>
/// <param name="Title">The dialog title.</param>
public sealed record HostFileRequest(HostFileMode Mode, string Title)
{
    /// <summary>The file types, in the form of the Windows file dialogs.</summary>
    public string Filter { get; init; } = string.Empty;

    /// <summary>The path to show first. Can be empty.</summary>
    public string InitialPath { get; init; } = string.Empty;

    /// <summary>The extension that a new file gets when the user does not type one, for example ".vhdx".</summary>
    public string DefaultExtension { get; init; } = string.Empty;

    /// <summary>True when the Windows save dialog asks before it gives the path of a file that exists.</summary>
    public bool OverwritePrompt { get; init; } = true;
}

/// <summary>
/// The view model of the file dialog for a remote host. It shows one folder at a time and checks the selected path on the host.
/// The class does not use WPF, so that the unit tests can run on each operating system.
/// </summary>
public sealed class HostFileDialogViewModel : ObservableObject
{
    private readonly IHostFileBrowser _browser;
    private readonly HostFileRequest _request;
    private IReadOnlyList<HostFileItem> _all = Array.Empty<HostFileItem>();
    private CancellationTokenSource? _loading;
    private string _currentFolder = string.Empty;
    private string _folderText = string.Empty;
    private string _fileName = string.Empty;
    private string? _errorText;
    private bool _isBusy;
    private HostFileItem? _selectedItem;
    private HostFileFilter _selectedFilter;

    /// <summary>
    /// Makes the view model. Call <see cref="LoadAsync"/> to show the first folder.
    /// </summary>
    /// <param name="browser">Lists the files of the host.</param>
    /// <param name="request">The type of path, the title and the file types.</param>
    /// <param name="hostName">The host name to show.</param>
    public HostFileDialogViewModel(IHostFileBrowser browser, HostFileRequest request, string hostName)
    {
        _browser = browser;
        _request = request;
        Title = $"{request.Title} - {hostName}";
        Filters = HostFileFilter.Parse(request.Filter);
        _selectedFilter = Filters[0];
        UpCommand = new DelegateCommand(async _ => await OpenFolderAsync(HostPaths.Parent(CurrentFolder)), _ => CurrentFolder.Length > 0);
        GoCommand = new DelegateCommand(async _ => await OpenFolderAsync(FolderText.Trim()));
    }

    /// <summary>The window title, with the name of the host.</summary>
    public string Title { get; }

    /// <summary>The file types.</summary>
    public IReadOnlyList<HostFileFilter> Filters { get; }

    /// <summary>True when the dialog selects a file, so that the file types show.</summary>
    public bool ShowsFiles => _request.Mode != HostFileMode.Folder;

    /// <summary>The label of the name box.</summary>
    public string NameLabel => ShowsFiles ? "File _name:" : "_Folder:";

    /// <summary>Shows the parent folder, or the drives.</summary>
    public DelegateCommand UpCommand { get; }

    /// <summary>Shows the folder that the user typed in the address box.</summary>
    public DelegateCommand GoCommand { get; }

    /// <summary>The path that the user selected. Null until <see cref="AcceptAsync"/> gives true.</summary>
    public string? Result { get; private set; }

    /// <summary>The folder that the list shows. Empty for the drives.</summary>
    public string CurrentFolder
    {
        get => _currentFolder;
        private set
        {
            SetProperty(ref _currentFolder, value);
            FolderText = value;
            UpCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>The text of the address box.</summary>
    public string FolderText
    {
        get => _folderText;
        set => SetProperty(ref _folderText, value ?? string.Empty);
    }

    /// <summary>The items to show: all the folders, and the files of the selected type.</summary>
    public IReadOnlyList<HostFileItem> Items =>
        _all.Where(i => i.IsFolder || (ShowsFiles && SelectedFilter.Matches(i.Name))).ToList();

    /// <summary>The selected item. A selected file, or a selected folder in folder mode, puts its name into <see cref="FileName"/>.</summary>
    public HostFileItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (SetProperty(ref _selectedItem, value) && value is not null && value.IsFolder != ShowsFiles)
            {
                FileName = value.Name;
            }
        }
    }

    /// <summary>The name or the full path that the user selected or typed.</summary>
    public string FileName
    {
        get => _fileName;
        set => SetProperty(ref _fileName, value ?? string.Empty);
    }

    /// <summary>The selected file type.</summary>
    public HostFileFilter SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (value is not null && SetProperty(ref _selectedFilter, value))
            {
                OnPropertyChanged(nameof(Items));
            }
        }
    }

    /// <summary>True while the host lists a folder.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>The error text, or null when there is no error.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True when there is an error to show.</summary>
    public bool HasError => ErrorText is not null;

    /// <summary>
    /// Shows the first folder: the folder of the initial path, or the drives when that folder is not on the host.
    /// </summary>
    /// <returns>A task that completes when the list shows.</returns>
    public async Task LoadAsync()
    {
        string path = _request.InitialPath.Trim();
        if (HostPaths.IsFull(path))
        {
            string folder = ShowsFiles ? HostPaths.Parent(path) : path;
            if (folder.Length > 0 && await OpenFolderAsync(folder))
            {
                FileName = ShowsFiles ? HostPaths.FileName(path) : string.Empty;
                return;
            }
        }

        // An initial folder that is not there is not an error of the user. An error of the drives list stays.
        await OpenFolderAsync(string.Empty);
    }

    /// <summary>
    /// Shows a folder. When the host cannot list it, the dialog stays in the current folder and shows the error.
    /// </summary>
    /// <param name="folder">The full folder path. Empty for the drives.</param>
    /// <returns>True when the folder shows.</returns>
    public async Task<bool> OpenFolderAsync(string folder)
    {
        if (await ListAsync(folder) is not { } items)
        {
            return false;
        }

        _all = items;
        CurrentFolder = folder.Length == 0 ? string.Empty : HostPaths.Trim(folder);
        SelectedItem = null;
        FileName = _request.Mode == HostFileMode.SaveFile ? FileName : string.Empty;
        OnPropertyChanged(nameof(Items));
        return true;
    }

    /// <summary>
    /// Runs the OK button: opens a selected folder, or checks the selected path on the host and keeps it in <see cref="Result"/>.
    /// </summary>
    /// <returns>True when <see cref="Result"/> has the path, so that the dialog can close.</returns>
    public async Task<bool> AcceptAsync()
    {
        string name = FileName.Trim();
        if (name.Length == 0)
        {
            return await AcceptWithoutNameAsync();
        }

        if (!HostPaths.IsFull(name) && CurrentFolder.Length == 0)
        {
            ErrorText = "Open a folder first, or type a full path.";
            return false;
        }

        string path = HostPaths.IsFull(name) ? HostPaths.Trim(name) : HostPaths.Combine(CurrentFolder, name);
        if (_request.Mode == HostFileMode.Folder)
        {
            return await ListAsync(path) is not null && Accept(path);
        }

        string parent = HostPaths.Parent(path);
        IReadOnlyList<HostFileItem>? siblings = parent.Equals(CurrentFolder, StringComparison.OrdinalIgnoreCase) ? _all : await ListAsync(parent);
        if (siblings is null)
        {
            return false;
        }

        if (Find(siblings, path) is { IsFolder: true })
        {
            FileName = string.Empty;
            await OpenFolderAsync(path);
            return false;
        }

        if (_request.Mode == HostFileMode.SaveFile)
        {
            path = HostPaths.FileName(path).Contains('.') ? path : path + _request.DefaultExtension;
            if (Find(siblings, path) is not null)
            {
                ErrorText = $"{path} is already on the host. Type a different name.";
                return false;
            }
        }
        else if (Find(siblings, path) is null)
        {
            ErrorText = $"{path} is not on the host.";
            return false;
        }

        return Accept(path);
    }

    /// <summary>
    /// Runs the OK button with an empty name box. In folder mode, the current folder is the result.
    /// In the file modes, a selected folder opens.
    /// </summary>
    /// <returns>True when <see cref="Result"/> has the path.</returns>
    private async Task<bool> AcceptWithoutNameAsync()
    {
        if (!ShowsFiles && CurrentFolder.Length > 0)
        {
            return Accept(CurrentFolder);
        }

        if (SelectedItem is { IsFolder: true } folder)
        {
            await OpenFolderAsync(folder.Path);
            return false;
        }

        ErrorText = ShowsFiles ? "Select a file." : "Select a folder.";
        return false;
    }

    /// <summary>
    /// Finds an item by its path.
    /// </summary>
    /// <param name="items">The items of a folder.</param>
    /// <param name="path">The full path.</param>
    /// <returns>The item, or null.</returns>
    private static HostFileItem? Find(IReadOnlyList<HostFileItem> items, string path) =>
        items.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Keeps the selected path.
    /// </summary>
    /// <param name="path">The full path on the host.</param>
    /// <returns>True.</returns>
    private bool Accept(string path)
    {
        Result = path;
        return true;
    }

    /// <summary>
    /// Asks the host for the items of a folder. A new request stops the request before it.
    /// </summary>
    /// <param name="folder">The full folder path. Empty for the drives.</param>
    /// <returns>The items, or null after an error or when a new request replaced this one.</returns>
    private async Task<IReadOnlyList<HostFileItem>?> ListAsync(string folder)
    {
        _loading?.Cancel();
        var loading = new CancellationTokenSource();
        _loading = loading;
        IsBusy = true;
        ErrorText = null;
        try
        {
            IReadOnlyList<HostFileItem> items = await _browser.ListAsync(folder, loading.Token);
            return loading == _loading ? items : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (HyperVServiceException ex)
        {
            if (loading == _loading)
            {
                ErrorText = ex.Message;
            }

            return null;
        }
        finally
        {
            if (loading == _loading)
            {
                IsBusy = false;
            }
        }
    }
}
