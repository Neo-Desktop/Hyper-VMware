using System.Collections.ObjectModel;
using System.Windows.Input;
using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.ViewModels.Snapshots;

/// <summary>
/// The view model of the VMware-style Snapshot Manager of one virtual machine. It shows the checkpoint tree
/// and takes, applies (Go To, Revert), branches, deletes and renames checkpoints. It also starts a clone or an export
/// of one checkpoint. For a template, it does not delete checkpoints, because linked clones can use them.
/// The main window also uses it without a window, for the VM > Snapshot menu commands.
/// </summary>
public sealed class SnapshotManagerViewModel : ObservableObject
{
    /// <summary>The width of the checkpoint picture in pixels (4:3).</summary>
    public const int ThumbnailWidth = 240;

    /// <summary>The height of the checkpoint picture in pixels.</summary>
    public const int ThumbnailHeight = 180;

    private readonly ISnapshotService _service;
    private readonly ISnapshotPrompts _prompts;
    private readonly ISnapshotTransfers? _transfers;
    private readonly Dictionary<string, VmThumbnail?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private SnapshotTree? _tree;
    private SnapshotNodeViewModel? _selectedNode;
    private string _editName = string.Empty;
    private string _editNotes = string.Empty;
    private VmThumbnail? _thumbnail;
    private bool _isBusy;
    private string _statusText = string.Empty;
    private string? _errorText;
    private bool _isTemplate;

    /// <summary>
    /// Makes the snapshot manager of one virtual machine. Call <see cref="LoadAsync"/> to read the tree.
    /// </summary>
    /// <param name="service">The checkpoint service of the host.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="prompts">Shows the questions to the user.</param>
    /// <param name="transfers">Opens the Clone wizard and the Export dialog for a checkpoint. Null hides these operations.</param>
    public SnapshotManagerViewModel(ISnapshotService service, string vmId, string vmName, ISnapshotPrompts prompts, ISnapshotTransfers? transfers = null)
    {
        _service = service;
        _prompts = prompts;
        _transfers = transfers;
        VmId = vmId;
        VmName = vmName;

        TakeCommand = new RelayCommand(async _ => await TakeAsync(), _ => CanChange);
        GoToCommand = new RelayCommand(async _ => await GoToAsync(), _ => CanChange && SelectedSnapshot is not null);
        RevertCommand = new RelayCommand(async _ => await RevertAsync(), _ => CanChange && CurrentSnapshot is not null);
        BranchCommand = new RelayCommand(async _ => await BranchAsync(), _ => CanChange && SelectedSnapshot is not null);
        DeleteCommand = new RelayCommand(async _ => await DeleteAsync(false), _ => CanDelete);
        DeleteTreeCommand = new RelayCommand(async _ => await DeleteAsync(true), _ => CanDelete);
        SettingsCommand = new RelayCommand(_ => Transfer(t => t.ShowSettings), _ => CanTransfer);
        CloneCommand = new RelayCommand(_ => Transfer(t => t.Clone), _ => CanTransfer);
        ExportCommand = new RelayCommand(_ => Transfer(t => t.Export), _ => CanTransfer);
        SaveDetailsCommand = new RelayCommand(async _ => await SaveDetailsAsync(), _ => CanChange && IsDetailsChanged);
        RefreshCommand = new RelayCommand(async _ => await LoadAsync(), _ => !IsBusy);
    }

    /// <summary>Occurs after an operation changes the checkpoints or the state of the virtual machine.</summary>
    public event EventHandler? Changed;

    /// <summary>The virtual machine GUID.</summary>
    public string VmId { get; }

    /// <summary>The virtual machine name.</summary>
    public string VmName { get; }

    /// <summary>
    /// True when template mode is on for the virtual machine. Then the delete operations are not available.
    /// </summary>
    public bool IsTemplate
    {
        get => _isTemplate;
        set
        {
            if (SetProperty(ref _isTemplate, value))
            {
                OnPropertyChanged(nameof(TemplateNotice));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>The text that tells why snapshots cannot be deleted. Null when the virtual machine is not a template.</summary>
    public string? TemplateNotice => VmTemplateRules.BlockReason(_isTemplate, TemplateGuardedOperation.DeleteSnapshot, VmName);

    /// <summary>True when the window shows the Settings, Clone and Export operations.</summary>
    public bool CanTransferSnapshots => _transfers is not null;

    /// <summary>The window title.</summary>
    public string Title => $"{VmName} - Snapshot Manager";

    /// <summary>The nodes of the tree, in depth-first order.</summary>
    public ObservableCollection<SnapshotNodeViewModel> Nodes { get; } = new();

    /// <summary>The lines of the tree.</summary>
    public ObservableCollection<SnapshotEdgeViewModel> Edges { get; } = new();

    /// <summary>The width of the tree canvas.</summary>
    public double CanvasWidth => ((_tree?.ColumnCount ?? 1) * SnapshotNodeViewModel.CellWidth) + (2 * SnapshotNodeViewModel.Margin);

    /// <summary>The height of the tree canvas.</summary>
    public double CanvasHeight => ((_tree?.RowCount ?? 1) * SnapshotNodeViewModel.CellHeight) + (2 * SnapshotNodeViewModel.Margin);

    /// <summary>The number of checkpoints, as text.</summary>
    public string CountText => (_tree?.SnapshotCount ?? 0) switch
    {
        0 => "No snapshots",
        1 => "1 snapshot",
        int n => $"{n} snapshots",
    };

    /// <summary>The checkpoint node that the current state comes from. Null when there is none.</summary>
    public SnapshotNodeViewModel? CurrentSnapshot => Nodes.FirstOrDefault(n => n.IsCurrent);

    /// <summary>The selected node. Selecting a node shows its details and its picture.</summary>
    public SnapshotNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (!SetProperty(ref _selectedNode, value))
            {
                return;
            }

            _editName = value?.IsSnapshot == true ? value.Name : string.Empty;
            _editNotes = value?.IsSnapshot == true ? value.Notes : string.Empty;
            OnPropertyChanged(nameof(EditName));
            OnPropertyChanged(nameof(EditNotes));
            OnPropertyChanged(nameof(SelectedSnapshot));
            OnPropertyChanged(nameof(IsDetailsChanged));
            OnPropertyChanged(nameof(SelectedDescription));
            _ = LoadThumbnailAsync(value);
        }
    }

    /// <summary>The selected node when it is a checkpoint. Null in other cases.</summary>
    public SnapshotNodeViewModel? SelectedSnapshot => _selectedNode is { IsSnapshot: true } node ? node : null;

    /// <summary>A short text about the selected node, for the details area.</summary>
    public string SelectedDescription => _selectedNode switch
    {
        null => "Select a snapshot.",
        { Kind: SnapshotNodeKind.Root } => "The base of the tree. Select a snapshot to see its details.",
        { Kind: SnapshotNodeKind.CurrentState } => CurrentSnapshot is { } parent
            ? $"The current state of the virtual machine. It comes from \"{parent.Name}\"."
            : "The current state of the virtual machine. It does not come from a snapshot.",
        { } node => node.CreatedText.Length > 0 ? $"Taken {node.CreatedText}" : string.Empty,
    };

    /// <summary>The name in the details area. The user can change it and then save it.</summary>
    public string EditName
    {
        get => _editName;
        set
        {
            if (SetProperty(ref _editName, value))
            {
                OnPropertyChanged(nameof(IsDetailsChanged));
            }
        }
    }

    /// <summary>The description in the details area. The user can change it and then save it.</summary>
    public string EditNotes
    {
        get => _editNotes;
        set
        {
            if (SetProperty(ref _editNotes, value))
            {
                OnPropertyChanged(nameof(IsDetailsChanged));
            }
        }
    }

    /// <summary>True when the name or the description in the details area is different from the checkpoint.</summary>
    public bool IsDetailsChanged =>
        SelectedSnapshot is { } s && (!string.Equals(s.Name, _editName.Trim(), StringComparison.Ordinal) || !string.Equals(s.Notes, _editNotes, StringComparison.Ordinal));

    /// <summary>The picture of the selected checkpoint. Null when there is none.</summary>
    public VmThumbnail? Thumbnail
    {
        get => _thumbnail;
        private set => SetProperty(ref _thumbnail, value);
    }

    /// <summary>True while an operation runs.</summary>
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

    /// <summary>The text of the operation that runs, or of the last result.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>The last error text. Null when there is no error.</summary>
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

    /// <summary>True when <see cref="ErrorText"/> has a value.</summary>
    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>Takes a checkpoint of the current state.</summary>
    public RelayCommand TakeCommand { get; }

    /// <summary>Goes to the selected checkpoint.</summary>
    public RelayCommand GoToCommand { get; }

    /// <summary>Goes back to the checkpoint that the current state comes from (VMware: Revert to Snapshot).</summary>
    public RelayCommand RevertCommand { get; }

    /// <summary>Goes to the selected checkpoint and takes a new checkpoint there, to start a new branch.</summary>
    public RelayCommand BranchCommand { get; }

    /// <summary>Deletes the selected checkpoint. Its children stay.</summary>
    public RelayCommand DeleteCommand { get; }

    /// <summary>Deletes the selected checkpoint and all the checkpoints below it.</summary>
    public RelayCommand DeleteTreeCommand { get; }

    /// <summary>Shows the virtual machine settings that the selected checkpoint keeps.</summary>
    public RelayCommand SettingsCommand { get; }

    /// <summary>Opens the Clone wizard with the selected checkpoint as the source.</summary>
    public RelayCommand CloneCommand { get; }

    /// <summary>Opens the Export dialog to export the selected checkpoint as a new virtual machine.</summary>
    public RelayCommand ExportCommand { get; }

    /// <summary>Saves the name and the description of the selected checkpoint.</summary>
    public RelayCommand SaveDetailsCommand { get; }

    /// <summary>Reads the tree again.</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>True when an operation can start.</summary>
    private bool CanChange => !IsBusy && _tree is not null;

    /// <summary>True when the selected checkpoint can be deleted: an operation can start and template mode is off.</summary>
    private bool CanDelete => CanChange && SelectedSnapshot is not null && !_isTemplate;

    /// <summary>True when the selected checkpoint can be cloned or exported.</summary>
    private bool CanTransfer => _transfers is not null && !IsBusy && SelectedSnapshot is not null;

    /// <summary>
    /// Reads the tree from the host and shows it. The selection stays on the same checkpoint when it still exists.
    /// Otherwise "You Are Here" is selected.
    /// </summary>
    /// <returns>A task that completes when the tree is shown.</returns>
    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorText = null;
        try
        {
            await ReloadAsync(SelectedNode?.Id);
            StatusText = string.Empty;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Asks for a name and a description, then takes a checkpoint of the current state.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public async Task TakeAsync()
    {
        if (!CanChange)
        {
            return;
        }

        SnapshotDetails? details = _prompts.AskNewSnapshot(
            "Take Snapshot",
            $"Taking a snapshot lets you preserve the state of \"{VmName}\" so that you can return to the same state later.",
            NextDefaultName());
        if (details is null)
        {
            return;
        }

        await RunAsync(
            $"Taking snapshot \"{details.Name.Trim()}\"...",
            async () => (string?)await _service.TakeAsync(VmId, details.Name, details.Notes),
            _ => $"Took snapshot \"{details.Name.Trim()}\".");
    }

    /// <summary>
    /// Goes to the selected checkpoint after the user confirms.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task GoToAsync() => SelectedSnapshot is { } target ? ApplyAsync(target, "Go to Snapshot") : Task.CompletedTask;

    /// <summary>
    /// Goes back to the checkpoint that the current state comes from, after the user confirms.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task RevertAsync() => CurrentSnapshot is { } target ? ApplyAsync(target, "Revert to Snapshot") : Task.CompletedTask;

    /// <summary>
    /// Asks for a name, then goes to the selected checkpoint and takes a new checkpoint there.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public async Task BranchAsync()
    {
        if (!CanChange || SelectedSnapshot is not { } from)
        {
            return;
        }

        SnapshotDetails? details = _prompts.AskNewSnapshot(
            "Branch from Snapshot",
            $"The virtual machine goes to \"{from.Name}\" and a new snapshot is taken there. "
            + "The new snapshot starts a new branch. All changes since the last snapshot are lost.",
            NextDefaultName());
        if (details is null)
        {
            return;
        }

        await RunAsync(
            $"Branching from \"{from.Name}\"...",
            async () => (string?)await _service.BranchAsync(VmId, from.Id!, details.Name, details.Notes),
            _ => $"Took snapshot \"{details.Name.Trim()}\" on a new branch from \"{from.Name}\".");
    }

    /// <summary>
    /// Deletes the selected checkpoint after the user confirms.
    /// </summary>
    /// <param name="includeChildren">True to also delete all the checkpoints below it.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    public async Task DeleteAsync(bool includeChildren)
    {
        if (!CanChange || SelectedSnapshot is not { } target)
        {
            return;
        }

        if (TemplateNotice is { } notice)
        {
            ErrorText = notice;
            return;
        }

        int below = CountSnapshotsBelow(target.Node);
        string message = includeChildren && below > 0
            ? $"Delete \"{target.Name}\" and the {below} snapshot(s) below it? You cannot undo this operation."
            : $"Delete \"{target.Name}\"? Its disk changes merge into the next snapshot or the current state. You cannot undo this operation.";
        if (!_prompts.Confirm(includeChildren ? "Delete Snapshot and Children" : "Delete Snapshot", message))
        {
            return;
        }

        await RunAsync(
            $"Deleting \"{target.Name}\"...",
            async () => { await _service.DeleteAsync(VmId, target.Id!, includeChildren); return (string?)null; },
            _ => $"Deleted \"{target.Name}\".");
    }

    /// <summary>
    /// Saves the name and the description of the selected checkpoint.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public async Task SaveDetailsAsync()
    {
        if (!CanChange || SelectedSnapshot is not { } target || !IsDetailsChanged)
        {
            return;
        }

        string name = _editName;
        string notes = _editNotes;
        await RunAsync(
            "Saving the snapshot details...",
            async () => { await _service.UpdateAsync(VmId, target.Id!, name, notes); return target.Id; },
            _ => $"Saved \"{name.Trim()}\".");
    }

    /// <summary>
    /// Gives the selected checkpoint in the form that the clone and export services use.
    /// </summary>
    /// <returns>The checkpoint, or null when no checkpoint is selected.</returns>
    public VmSnapshotInfo? SelectedSnapshotInfo()
    {
        if (SelectedSnapshot?.Node.Snapshot is not { } snapshot)
        {
            return null;
        }

        string? parent = snapshot.ParentId is { } parentId ? SnapshotWmiText.ToInstanceId(parentId) : null;
        return new VmSnapshotInfo(SnapshotWmiText.ToInstanceId(snapshot.Id), snapshot.Name, snapshot.Created, parent);
    }

    /// <summary>
    /// Gives the first free name of the form "Snapshot N", as VMware does.
    /// </summary>
    /// <returns>The name.</returns>
    public string NextDefaultName()
    {
        var names = new HashSet<string>(
            Nodes.Where(n => n.IsSnapshot).Select(n => n.Name),
            StringComparer.CurrentCultureIgnoreCase);
        int number = names.Count + 1;
        while (names.Contains($"Snapshot {number}"))
        {
            number++;
        }

        return $"Snapshot {number}";
    }

    /// <summary>
    /// Shows the settings of the selected checkpoint, or starts a clone or an export of it.
    /// </summary>
    /// <param name="operation">Selects the operation of <see cref="ISnapshotTransfers"/>.</param>
    private void Transfer(Func<ISnapshotTransfers, Action<VmSnapshotInfo>> operation)
    {
        if (CanTransfer && SelectedSnapshotInfo() is { } snapshot)
        {
            ErrorText = null;
            operation(_transfers!)(snapshot);
        }
    }

    /// <summary>
    /// Goes to a checkpoint after the user confirms.
    /// </summary>
    /// <param name="target">The checkpoint node.</param>
    /// <param name="title">The confirm dialog title.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    private async Task ApplyAsync(SnapshotNodeViewModel target, string title)
    {
        if (!CanChange)
        {
            return;
        }

        string message = $"Go to the snapshot \"{target.Name}\"? The current state of the virtual machine is lost. "
            + "If the virtual machine is on, it is turned off first. Take a snapshot first to keep the current state.";
        if (!_prompts.Confirm(title, message))
        {
            return;
        }

        await RunAsync(
            $"Going to \"{target.Name}\"...",
            async () => { await _service.ApplyAsync(VmId, target.Id!); return target.Id; },
            _ => $"The virtual machine is now at \"{target.Name}\".");
    }

    /// <summary>
    /// Runs a change operation: shows the status, reads the tree again and tells the listeners.
    /// After an error, the tree is also read again, because the host possibly did part of the operation.
    /// </summary>
    /// <param name="busyText">The status text while the operation runs.</param>
    /// <param name="operation">The operation. It gives the checkpoint to select after it, or null.</param>
    /// <param name="doneText">Makes the status text after the operation from its result.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    private async Task RunAsync(string busyText, Func<Task<string?>> operation, Func<string?, string> doneText)
    {
        IsBusy = true;
        ErrorText = null;
        StatusText = busyText;
        string? select = SelectedNode?.Id;

        try
        {
            string? result = await operation();
            select = result ?? select;
            StatusText = doneText(result);
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            StatusText = string.Empty;
        }

        try
        {
            await ReloadAsync(select);
        }
        catch (HyperVServiceException ex)
        {
            ErrorText ??= ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Reads the tree and rebuilds the nodes and the lines.
    /// </summary>
    /// <param name="selectId">The checkpoint to select. When it does not exist, "You Are Here" is selected.</param>
    /// <returns>A task that completes when the tree is shown.</returns>
    private async Task ReloadAsync(string? selectId)
    {
        VmSnapshotList list = await _service.GetSnapshotsAsync(VmId);
        SnapshotTree tree = SnapshotTree.Build(list);
        string? currentId = tree.CurrentState.Parent?.Snapshot?.Id;

        var byNode = new Dictionary<SnapshotTreeNode, SnapshotNodeViewModel>(tree.Nodes.Count);
        Nodes.Clear();
        Edges.Clear();
        foreach (SnapshotTreeNode node in tree.Nodes)
        {
            var item = new SnapshotNodeViewModel(node, VmName, node.Snapshot is not null && node.Snapshot.Id == currentId);
            byNode[node] = item;
            Nodes.Add(item);
            if (node.Parent is { } parent)
            {
                Edges.Add(new SnapshotEdgeViewModel(byNode[parent], item));
            }
        }

        _tree = tree;
        OnPropertyChanged(nameof(CanvasWidth));
        OnPropertyChanged(nameof(CanvasHeight));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(CurrentSnapshot));

        // Pictures of deleted checkpoints are not necessary.
        foreach (string id in _thumbnails.Keys.Where(id => tree.Find(id) is null).ToList())
        {
            _thumbnails.Remove(id);
        }

        _selectedNode = null;
        SelectedNode = Nodes.FirstOrDefault(n => selectId is not null && string.Equals(n.Id, selectId, StringComparison.OrdinalIgnoreCase))
            ?? Nodes.First(n => n.IsCurrentState);
    }

    /// <summary>
    /// Shows the picture of a checkpoint. Gets it from the host the first time.
    /// A result for a node that is no longer selected is kept, but not shown.
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <returns>A task that completes when the picture is shown.</returns>
    private async Task LoadThumbnailAsync(SnapshotNodeViewModel? node)
    {
        if (node?.Id is not { } id)
        {
            Thumbnail = null;
            return;
        }

        if (!_thumbnails.TryGetValue(id, out VmThumbnail? picture))
        {
            Thumbnail = null;
            picture = await _service.GetThumbnailAsync(VmId, id, ThumbnailWidth, ThumbnailHeight);
            _thumbnails[id] = picture;
        }

        if (ReferenceEquals(SelectedNode, node))
        {
            Thumbnail = picture;
        }
    }

    /// <summary>
    /// Counts the checkpoints below a node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The number of checkpoints below it. "You Are Here" is not counted.</returns>
    private static int CountSnapshotsBelow(SnapshotTreeNode node)
    {
        int count = 0;
        var stack = new Stack<SnapshotTreeNode>(node.Children);
        while (stack.Count > 0)
        {
            SnapshotTreeNode next = stack.Pop();
            if (next.Kind == SnapshotNodeKind.Snapshot)
            {
                count++;
            }

            foreach (SnapshotTreeNode child in next.Children)
            {
                stack.Push(child);
            }
        }

        return count;
    }
}
