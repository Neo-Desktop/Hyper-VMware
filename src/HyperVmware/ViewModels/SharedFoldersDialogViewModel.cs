using System.Collections.ObjectModel;
using HyperVmware.Sharing;

namespace HyperVmware.ViewModels;

/// <summary>
/// One row of the shared folders list. The user can change each value in the list.
/// </summary>
public sealed class SharedFolderRowViewModel : ObservableObject
{
    private string _name;
    private bool _readOnly;
    private bool _enabled;

    /// <summary>
    /// Makes a row from a shared folder.
    /// </summary>
    /// <param name="folder">The shared folder.</param>
    public SharedFolderRowViewModel(SharedFolder folder)
    {
        _name = folder.Name;
        HostPath = folder.HostPath;
        _readOnly = folder.ReadOnly;
        _enabled = folder.Enabled;
    }

    /// <summary>The name that the guest shows.</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value.Trim());
    }

    /// <summary>The host folder.</summary>
    public string HostPath { get; }

    /// <summary>True when the guest cannot change the files.</summary>
    public bool ReadOnly
    {
        get => _readOnly;
        set => SetProperty(ref _readOnly, value);
    }

    /// <summary>False keeps the row, but the guest does not get the folder.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }

    /// <summary>Gives the shared folder of the row.</summary>
    /// <returns>The shared folder.</returns>
    public SharedFolder ToModel() => new(Name, HostPath, ReadOnly, Enabled);
}

/// <summary>
/// The view model of the shared folders dialog. It is like the "Options > Shared Folders" and
/// "Options > Guest Isolation" pages of the VMware virtual machine settings.
/// </summary>
public sealed class SharedFoldersDialogViewModel : ObservableObject
{
    private readonly Func<string, string?> _pickFolder;
    private bool _sharedFoldersEnabled;
    private bool _dragAndDropEnabled;
    private bool _guestToHostCopyEnabled;
    private SharedFolderRowViewModel? _selectedFolder;
    private string? _errorText;

    /// <summary>
    /// Makes the dialog view model.
    /// </summary>
    /// <param name="vmName">The virtual machine name, for the title.</param>
    /// <param name="settings">The current settings.</param>
    /// <param name="note">A note for the user, for example about the guest agent, or null.</param>
    /// <param name="pickFolder">Asks the user for a host folder. The argument is the dialog title.</param>
    public SharedFoldersDialogViewModel(string vmName, VmSharingSettings settings, string? note, Func<string, string?> pickFolder)
    {
        _pickFolder = pickFolder;
        VmName = vmName;
        Note = note;
        _sharedFoldersEnabled = settings.SharedFoldersEnabled;
        _dragAndDropEnabled = settings.DragAndDropEnabled;
        _guestToHostCopyEnabled = settings.GuestToHostCopyEnabled;
        Folders = new ObservableCollection<SharedFolderRowViewModel>(settings.Folders.Select(f => new SharedFolderRowViewModel(f)));

        AddCommand = new RelayCommand(_ => AddFolder(), _ => Folders.Count < SharingRules.MaxFolders);
        RemoveCommand = new RelayCommand(_ => RemoveSelected(), _ => SelectedFolder is not null);
    }

    /// <summary>The window title.</summary>
    public string Title => $"Shared Folders and Drag and Drop - {VmName}";

    /// <summary>The virtual machine name.</summary>
    public string VmName { get; }

    /// <summary>A note for the user, or null.</summary>
    public string? Note { get; }

    /// <summary>True when the guest gets the shared folders.</summary>
    public bool SharedFoldersEnabled
    {
        get => _sharedFoldersEnabled;
        set
        {
            if (SetProperty(ref _sharedFoldersEnabled, value))
            {
                OnPropertyChanged(nameof(SharedFoldersDisabled));
            }
        }
    }

    /// <summary>The opposite of <see cref="SharedFoldersEnabled"/>, for the "Disabled" radio button.</summary>
    public bool SharedFoldersDisabled
    {
        get => !_sharedFoldersEnabled;
        set => SharedFoldersEnabled = !value;
    }

    /// <summary>True when files dropped on the console go to the guest.</summary>
    public bool DragAndDropEnabled
    {
        get => _dragAndDropEnabled;
        set => SetProperty(ref _dragAndDropEnabled, value);
    }

    /// <summary>True when the guest agent can send files to the host.</summary>
    public bool GuestToHostCopyEnabled
    {
        get => _guestToHostCopyEnabled;
        set => SetProperty(ref _guestToHostCopyEnabled, value);
    }

    /// <summary>The shared folders.</summary>
    public ObservableCollection<SharedFolderRowViewModel> Folders { get; }

    /// <summary>The selected row.</summary>
    public SharedFolderRowViewModel? SelectedFolder
    {
        get => _selectedFolder;
        set => SetProperty(ref _selectedFolder, value);
    }

    /// <summary>The validation errors, or null when the settings are correct.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>Asks for a host folder and adds it with a suggested name.</summary>
    public RelayCommand AddCommand { get; }

    /// <summary>Removes the selected row.</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>
    /// Gives the settings of the dialog.
    /// </summary>
    /// <returns>The settings.</returns>
    public VmSharingSettings ToSettings() => new()
    {
        SharedFoldersEnabled = SharedFoldersEnabled,
        DragAndDropEnabled = DragAndDropEnabled,
        GuestToHostCopyEnabled = GuestToHostCopyEnabled,
        Folders = Folders.Select(f => f.ToModel()).ToList(),
    };

    /// <summary>
    /// Checks the settings and shows the problems in <see cref="ErrorText"/>.
    /// </summary>
    /// <returns>True when the settings are correct.</returns>
    public bool Validate()
    {
        IReadOnlyList<string> problems = SharingRules.Validate(ToSettings().Folders);
        ErrorText = problems.Count == 0 ? null : string.Join(Environment.NewLine, problems);
        return problems.Count == 0;
    }

    /// <summary>
    /// Asks for a folder and adds a row. When the folder is already in the list, the method selects that row.
    /// Adding a folder turns shared folders on, as in VMware.
    /// </summary>
    private void AddFolder()
    {
        string? path = _pickFolder("Select a host folder to share");
        if (path is null)
        {
            return;
        }

        SharedFolderRowViewModel? existing = Folders.FirstOrDefault(f => string.Equals(f.HostPath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            existing = new SharedFolderRowViewModel(new SharedFolder(SharingRules.SuggestName(path, Folders.Select(f => f.Name)), path));
            Folders.Add(existing);
        }

        SelectedFolder = existing;
        SharedFoldersEnabled = true;
    }

    /// <summary>Removes the selected row.</summary>
    private void RemoveSelected()
    {
        if (SelectedFolder is { } row)
        {
            Folders.Remove(row);
            SelectedFolder = null;
        }
    }
}
