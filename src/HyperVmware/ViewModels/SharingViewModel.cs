using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using HyperVmware.Services;
using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.ViewModels;

/// <summary>
/// A request to copy dropped files into a virtual machine. The drop behavior of the views makes it.
/// </summary>
/// <param name="Target">The data context of the element that got the drop, normally a <see cref="VmItemViewModel"/>.</param>
/// <param name="Paths">The dropped files and folders.</param>
public sealed record FileDropRequest(object? Target, IReadOnlyList<string> Paths);

/// <summary>
/// The host-guest sharing commands: shared folders, drag and drop to the guest, Copy Files to Guest,
/// and the files that come from the guest agent. It is like the VMware Tools file features.
/// </summary>
public sealed class SharingViewModel : ObservableObject
{
    private const string Title = "Hyper-VMware";

    private readonly MainViewModel _main;
    private readonly ConnectionScoped<ISharedFoldersService> _sharedFolders;
    private readonly ConnectionScoped<IGuestFileCopyService> _fileCopy;
    private readonly GuestAgentBroker _broker;
    private readonly IUserPrompt _prompt;
    private readonly ISharingDialogs _dialogs;
    private readonly string? _listenerProblem;
    private string? _transferText;
    private bool _isBusy;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="main">The main view model. It gives the connection, the virtual machines and the consoles.</param>
    /// <param name="sharedFoldersFactory">Makes the shared folders service for a connection.</param>
    /// <param name="fileCopyFactory">Makes the guest file copy service for a connection.</param>
    /// <param name="broker">The guest agent broker.</param>
    /// <param name="listenerProblem">The reason why the guest agent listener does not run, or null.</param>
    /// <param name="prompt">Shows questions and results.</param>
    /// <param name="dialogs">Shows the sharing dialogs.</param>
    public SharingViewModel(
        MainViewModel main,
        Func<HostConnection, ISharedFoldersService> sharedFoldersFactory,
        Func<HostConnection, IGuestFileCopyService> fileCopyFactory,
        GuestAgentBroker broker,
        string? listenerProblem,
        IUserPrompt prompt,
        ISharingDialogs dialogs)
    {
        _main = main;
        _sharedFolders = new ConnectionScoped<ISharedFoldersService>(sharedFoldersFactory);
        _fileCopy = new ConnectionScoped<IGuestFileCopyService>(fileCopyFactory);
        _broker = broker;
        _listenerProblem = listenerProblem;
        _prompt = prompt;
        _dialogs = dialogs;

        SharedFoldersCommand = new RelayCommand(
            async p => await EditSharedFoldersAsync(_main.ResolveTarget(p)),
            p => !IsBusy && _main.Connection is not null && _main.ResolveTarget(p) is not null);
        CopyFilesToGuestCommand = new RelayCommand(
            async p => await PickAndCopyAsync(_main.ResolveTarget(p)),
            p => !IsBusy && _main.ResolveTarget(p) is { IsRunning: true });
        DropCommand = new RelayCommand(
            async p => await DropAsync(p as FileDropRequest),
            p => p is FileDropRequest);
        OpenReceivedFilesCommand = new RelayCommand(p => OpenReceivedFiles(_main.ResolveTarget(p)));

        _main.PropertyChanged += OnMainPropertyChanged;
        _main.VirtualMachines.CollectionChanged += OnVirtualMachinesChanged;
        _main.ConsoleFilesDropped += async (_, request) => await DropAsync(request);
        _broker.AgentChanged += (_, id) => UpdateAgentText(id);
        _broker.FileReceived += OnFileReceived;
    }

    /// <summary>Opens the shared folders settings of the virtual machine (VM > Shared Folders).</summary>
    public RelayCommand SharedFoldersCommand { get; }

    /// <summary>Asks for host files and copies them into the virtual machine (VM > Copy Files to Guest).</summary>
    public RelayCommand CopyFilesToGuestCommand { get; }

    /// <summary>Copies dropped files into the virtual machine. The parameter is a <see cref="FileDropRequest"/>.</summary>
    public RelayCommand DropCommand { get; }

    /// <summary>Opens the host folder with the files from the guest.</summary>
    public RelayCommand OpenReceivedFilesCommand { get; }

    /// <summary>The state of the last transfer, for the status bar. Null when there was none.</summary>
    public string? TransferText
    {
        get => _transferText;
        private set => SetProperty(ref _transferText, value);
    }

    /// <summary>True while a copy or a settings change runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>
    /// Shows the shared folders settings of a virtual machine and applies the changes.
    /// </summary>
    /// <param name="vm">The virtual machine. The method does nothing when it is null.</param>
    /// <returns>A task that completes when the dialog is closed and the changes are applied.</returns>
    public async Task EditSharedFoldersAsync(VmItemViewModel? vm)
    {
        HostConnection? connection = _main.ConnectionFor(vm);
        if (vm is null || connection is null || IsBusy)
        {
            return;
        }

        ISharedFoldersService service = _sharedFolders.Get(connection);
        Guid id = Guid.Parse(vm.Id);
        var model = new SharedFoldersDialogViewModel(vm.Name, service.GetSettings(id), BuildNote(service, id), _dialogs.PickFolder);
        if (!_dialogs.EditSharedFolders(model))
        {
            return;
        }

        IsBusy = true;
        TransferText = $"Applying the sharing settings of {vm.Name}...";
        try
        {
            await service.ApplyAsync(id, model.ToSettings());
            TransferText = $"Sharing settings of {vm.Name} saved.";
        }
        catch (HyperVServiceException ex)
        {
            TransferText = null;
            _prompt.ShowError("Shared Folders", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Copies files and folders into a running virtual machine, to the folder of the guest agent or a default folder.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="paths">The host files and folders.</param>
    /// <param name="fromDrop">True for a drag and drop. Then the drag and drop setting of the virtual machine must be on.</param>
    /// <returns>A task that completes when the copy is done.</returns>
    public async Task CopyToGuestAsync(VmItemViewModel vm, IReadOnlyList<string> paths, bool fromDrop)
    {
        HostConnection? connection = _main.ConnectionFor(vm);
        if (connection is null || paths.Count == 0)
        {
            return;
        }

        if (IsBusy)
        {
            _prompt.Inform(Title, "A copy is in progress. Wait until it completes, then try again.");
            return;
        }

        if (!vm.IsRunning)
        {
            _prompt.Inform(Title, $"Start \"{vm.Name}\" before you copy files into it.");
            return;
        }

        Guid id = Guid.Parse(vm.Id);
        if (fromDrop && !_sharedFolders.Get(connection).GetSettings(id).DragAndDropEnabled)
        {
            _prompt.Inform(Title, $"Drag and drop is off for \"{vm.Name}\". Turn it on in VM > Shared Folders and Drag and Drop.");
            return;
        }

        IGuestFileCopyService service = _fileCopy.Get(connection);
        IsBusy = true;
        try
        {
            GuestAgentInfo? agent = _broker.GetAgent(id);
            string? osName = agent is null ? await service.GetGuestOsNameAsync(vm.Id) : null;
            DropTarget target = DropTarget.Resolve(agent, osName);

            IReadOnlyList<FileCopyItem> items = await Task.Run(() => DropPlanner.Plan(paths, target.Folder, target.Style));
            if (items.Count == 0)
            {
                TransferText = "Nothing to copy: the dropped items have no files.";
                return;
            }

            var progress = new Progress<GuestCopyProgress>(p =>
                TransferText = $"Copying to {vm.Name}: file {p.Index + 1} of {p.Count} ({Percent(p.BytesDone, p.BytesTotal)}%)");
            GuestCopyResult result = await service.CopyToGuestAsync(vm.Id, items, progress);

            TransferText = $"Copied {result.Copied} of {items.Count} files to {target.Folder} in {vm.Name}.";
            if (result.Failures.Count > 0)
            {
                _prompt.ShowError(Title, BuildFailureText(result.Failures));
            }
        }
        catch (InvalidOperationException ex)
        {
            TransferText = null;
            _prompt.ShowError(Title, ex.Message);
        }
        catch (HyperVServiceException ex)
        {
            TransferText = null;
            _prompt.ShowError(Title, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Makes the note of the shared folders dialog: why sharing cannot work, or what the guest needs.
    /// </summary>
    /// <param name="service">The shared folders service.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The note, or null.</returns>
    private string? BuildNote(ISharedFoldersService service, Guid vmId)
    {
        if (service.UnsupportedReason is { } reason)
        {
            return reason;
        }

        if (_listenerProblem is not null)
        {
            return _listenerProblem;
        }

        return _broker.GetAgent(vmId) is null
            ? "The guest mounts the shared folders with the Hyper-VMware agent. Install the Guest Additions (VM > Install Guest Additions) in the guest."
            : null;
    }

    /// <summary>Copies dropped files, when the drop target is a virtual machine.</summary>
    /// <param name="request">The drop.</param>
    /// <returns>A task that completes when the copy is done.</returns>
    private Task DropAsync(FileDropRequest? request) =>
        request?.Target is VmItemViewModel vm ? CopyToGuestAsync(vm, request.Paths, fromDrop: true) : Task.CompletedTask;

    /// <summary>Asks for host files, then copies them.</summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>A task that completes when the copy is done.</returns>
    private async Task PickAndCopyAsync(VmItemViewModel? vm)
    {
        if (vm is not null && _dialogs.PickFiles($"Copy Files to {vm.Name}") is { } files)
        {
            await CopyToGuestAsync(vm, files, fromDrop: false);
        }
    }

    /// <summary>Opens the received files folder of a virtual machine, or the root folder.</summary>
    /// <param name="vm">The virtual machine, or null.</param>
    private void OpenReceivedFiles(VmItemViewModel? vm) =>
        _dialogs.OpenFolder(vm is not null ? _broker.GetReceiveFolder(Guid.Parse(vm.Id)) : GuestAgentBroker.ReceiveRoot);

    /// <summary>Shows a file from a guest in the status bar.</summary>
    /// <param name="sender">The broker.</param>
    /// <param name="e">The file data.</param>
    private void OnFileReceived(object? sender, ReceivedFileEventArgs e)
    {
        string vmName = _broker.GetVmName(e.VmId) ?? e.VmId.ToString();
        TransferText = $"Received {Path.GetFileName(e.HostPath)} from {vmName} ({e.Size:N0} bytes). VM > Open Files from Guest shows it.";
    }

    /// <summary>Gives the new connection to the broker when the host changes.</summary>
    /// <param name="sender">The main view model.</param>
    /// <param name="e">The changed property.</param>
    private void OnMainPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsConnected))
        {
            // The guest agents connect only to this computer, so the broker uses the local host when it is connected.
            HostConnection? connection = _main.Hosts.FirstOrDefault(h => h.IsLocal && h.IsConnected)?.Connection;
            _broker.SetSharedFolders(connection is { IsLocal: true } ? _sharedFolders.Get(connection) : null);
        }
    }

    /// <summary>Gives the broker the current virtual machine list, and shows the agent state on new items.</summary>
    /// <param name="sender">The list.</param>
    /// <param name="e">The change.</param>
    private void OnVirtualMachinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var known = new List<(Guid, string)>(_main.VirtualMachines.Count);
        foreach (VmItemViewModel vm in _main.VirtualMachines)
        {
            if (Guid.TryParse(vm.Id, out Guid id))
            {
                known.Add((id, vm.Name));
            }
        }

        _broker.SetVirtualMachines(known);
        if (e.NewItems is not null)
        {
            foreach (VmItemViewModel vm in e.NewItems.OfType<VmItemViewModel>())
            {
                UpdateAgentText(Guid.Parse(vm.Id));
            }
        }
    }

    /// <summary>Updates the agent text of a virtual machine.</summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    private void UpdateAgentText(Guid vmId)
    {
        VmItemViewModel? vm = _main.VirtualMachines.FirstOrDefault(v => Guid.TryParse(v.Id, out Guid id) && id == vmId);
        if (vm is not null && _broker.GetAgent(vmId) is { } agent)
        {
            vm.GuestAgentText = $"Connected ({agent.OsName ?? agent.Os}, agent {agent.AgentVersion ?? "?"})";
        }
    }

    /// <summary>Gives a percentage for the progress text.</summary>
    /// <param name="done">The bytes done.</param>
    /// <param name="total">The bytes in total.</param>
    /// <returns>A number from 0 to 100.</returns>
    private static int Percent(long done, long total) => total == 0 ? 100 : (int)(done * 100 / total);

    /// <summary>Makes the error text for failed files. It shows 10 failures or fewer.</summary>
    /// <param name="failures">The failures.</param>
    /// <returns>The text.</returns>
    private static string BuildFailureText(IReadOnlyList<string> failures)
    {
        const int Shown = 10;
        string text = $"{failures.Count} files were not copied:\n\n" + string.Join("\n", failures.Take(Shown));
        return failures.Count > Shown ? text + $"\n... and {failures.Count - Shown} more." : text;
    }
}
