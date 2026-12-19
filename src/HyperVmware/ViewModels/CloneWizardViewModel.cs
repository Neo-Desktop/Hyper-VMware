using System.Collections.ObjectModel;
using System.IO;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// One snapshot in the clone source list. The name has an indent for its depth in the snapshot tree.
/// </summary>
/// <param name="Snapshot">The snapshot.</param>
/// <param name="Depth">The depth in the tree, 0 for a root.</param>
public sealed record SnapshotChoice(VmSnapshotInfo Snapshot, int Depth)
{
    /// <summary>The text in the list, for example "    Updates applied  (12/5/2026 10:30 AM)".</summary>
    public string DisplayText =>
        new string(' ', Depth * 4) + Snapshot.Name
        + (Snapshot.Created == DateTime.MinValue ? string.Empty : $"  ({Snapshot.Created:g})");
}

/// <summary>
/// The view model of the Clone Virtual Machine Wizard. The pages are the same as in VMware Workstation:
/// clone source, clone type, and the name and location of the new virtual machine.
/// </summary>
public sealed class CloneWizardViewModel : WizardViewModelBase
{
    /// <summary>The page numbers.</summary>
    public const int SourcePage = 0, TypePage = 1, NamePage = 2;

    private static readonly IReadOnlyList<WizardPage> WizardPages = new[]
    {
        new WizardPage("Clone Source", "From which state do you want to make a clone?"),
        new WizardPage("Clone Type", "How do you want to clone this virtual machine?"),
        new WizardPage("Name of the New Virtual Machine", "What name do you want to use for this virtual machine?"),
    };

    private const string BuiltInParentFolder = @"C:\Hyper-V\Virtual Machines";

    /// <summary>The parent folder of the last clone in this session, or null before the first clone.</summary>
    private static string? _lastParentFolder;

    private readonly string _defaultParentFolder;

    private readonly IVmCloneService _service;
    private readonly VmItemViewModel _vm;
    private bool _fromSnapshot;
    private SnapshotChoice? _selectedSnapshot;
    private bool _isLoadingSnapshots;
    private VmCloneType _type = VmCloneType.Linked;
    private string _name;
    private string _location;

    /// <summary>
    /// Makes the wizard for one virtual machine.
    /// </summary>
    /// <param name="service">The clone service of the connected host.</param>
    /// <param name="vm">The source virtual machine.</param>
    /// <param name="preferredParentFolder">
    /// The default folder for virtual machines from Edit > Preferences, or null. The parent folder of the last clone in this
    /// session comes first, then this folder, then <c>C:\Hyper-V\Virtual Machines</c>.
    /// </param>
    public CloneWizardViewModel(IVmCloneService service, VmItemViewModel vm, string? preferredParentFolder = null)
    {
        _service = service;
        _vm = vm;
        _name = $"Clone of {vm.Name}";
        _defaultParentFolder = _lastParentFolder
            ?? (string.IsNullOrWhiteSpace(preferredParentFolder) ? BuiltInParentFolder : preferredParentFolder.Trim());
        _location = Path.Combine(_defaultParentFolder, _name);
    }

    /// <inheritdoc />
    public override IReadOnlyList<WizardPage> Pages => WizardPages;

    /// <inheritdoc />
    public override string Title => "Clone Virtual Machine Wizard";

    /// <summary>
    /// The snapshot to select when the list is ready, for example the snapshot of the Clone command of the snapshot manager.
    /// Null selects the current state, as before.
    /// </summary>
    public VmSnapshotInfo? InitialSnapshot { get; init; }

    /// <summary>The name of the source virtual machine.</summary>
    public string SourceName => _vm.Name;

    /// <summary>True when the source virtual machine is off.</summary>
    public bool IsSourceOff => _vm.State == VmState.Off;

    /// <summary>The snapshots of the source in tree order.</summary>
    public ObservableCollection<SnapshotChoice> Snapshots { get; } = new();

    /// <summary>True when the source has one or more snapshots.</summary>
    public bool HasSnapshots => Snapshots.Count > 0;

    /// <summary>True while the wizard reads the snapshots.</summary>
    public bool IsLoadingSnapshots
    {
        get => _isLoadingSnapshots;
        private set
        {
            if (SetProperty(ref _isLoadingSnapshots, value))
            {
                OnPropertyChanged(nameof(SnapshotListText));
            }
        }
    }

    /// <summary>The text next to "An existing snapshot" when the list cannot be used.</summary>
    public string SnapshotListText => IsLoadingSnapshots ? "Reading the snapshots..." : HasSnapshots ? string.Empty : "This virtual machine has no snapshots.";

    /// <summary>True to clone the current state. False to clone <see cref="SelectedSnapshot"/>.</summary>
    public bool FromCurrentState
    {
        get => !_fromSnapshot;
        set => SetFromSnapshot(!value);
    }

    /// <summary>True to clone <see cref="SelectedSnapshot"/>.</summary>
    public bool FromSnapshot
    {
        get => _fromSnapshot;
        set => SetFromSnapshot(value);
    }

    /// <summary>The snapshot to clone. Selecting a snapshot also selects "An existing snapshot".</summary>
    public SnapshotChoice? SelectedSnapshot
    {
        get => _selectedSnapshot;
        set
        {
            if (SetProperty(ref _selectedSnapshot, value))
            {
                if (value is not null)
                {
                    SetFromSnapshot(true);
                }

                OnPropertyChanged(nameof(SummaryText));
            }
        }
    }

    /// <summary>True for a linked clone.</summary>
    public bool IsLinked
    {
        get => _type == VmCloneType.Linked;
        set => SetType(value ? VmCloneType.Linked : VmCloneType.Full);
    }

    /// <summary>True for a full clone.</summary>
    public bool IsFull
    {
        get => _type == VmCloneType.Full;
        set => SetType(value ? VmCloneType.Full : VmCloneType.Linked);
    }

    /// <summary>
    /// The name of the new virtual machine. When the user did not change the location, the location follows the name.
    /// </summary>
    public string Name
    {
        get => _name;
        set
        {
            string oldSuggestion = LocationSuggestion;
            if (SetProperty(ref _name, value))
            {
                if (string.Equals(Location, oldSuggestion, StringComparison.OrdinalIgnoreCase))
                {
                    Location = LocationSuggestion;
                }

                OnPropertyChanged(nameof(SummaryText));
            }
        }
    }

    /// <summary>The folder on the host for the new virtual machine.</summary>
    public string Location
    {
        get => _location;
        set => SetProperty(ref _location, value);
    }

    /// <summary>The location that the wizard gives for the current name: the last parent folder and the name.</summary>
    public string LocationSuggestion
    {
        get
        {
            string parent = Path.GetDirectoryName(VmCloneServiceBase.TrimSeparators(Location)) is { Length: > 0 } p ? p : _defaultParentFolder;
            return Path.Combine(parent, Name.Trim());
        }
    }

    /// <summary>The clone settings from the current values.</summary>
    public VmCloneOptions Options => new(
        Name.Trim(),
        Location.Trim(),
        _type,
        _fromSnapshot ? _selectedSnapshot?.Snapshot.Id : null);

    /// <summary>How the service will get a stable source for the disks.</summary>
    public CloneSourcePlan Plan => VmCloneServiceBase.PlanSource(Options, IsSourceOff);

    /// <summary>
    /// The text on the last page that tells the user what the clone will do with the source.
    /// </summary>
    public string SummaryText
    {
        get
        {
            string source = _fromSnapshot && _selectedSnapshot is { } s ? $"snapshot \"{s.Snapshot.Name}\"" : "the current state";
            string text = Plan switch
            {
                CloneSourcePlan.NewSnapshotKept =>
                    $"The wizard makes the snapshot \"{VmCloneServiceBase.SnapshotNameFor(Plan, Name)}\" of {SourceName}. "
                    + "The disks of the clone use the disks of this snapshot as parents.",
                CloneSourcePlan.ExistingSnapshot when IsLinked =>
                    $"The disks of the clone use the disks of {source} as parents.",
                CloneSourcePlan.TemporarySnapshot =>
                    $"{SourceName} is not off. The wizard makes a temporary snapshot, copies its disks, and then removes the snapshot.",
                CloneSourcePlan.ExistingSnapshot =>
                    $"The wizard copies the disks of {source}.",
                _ => $"The wizard copies all the disks of {SourceName}.",
            };

            text += IsLinked
                ? $" Do not delete this snapshot, and do not move or delete the disks of {SourceName}, while the clone exists."
                : $" The clone does not need {SourceName} after the copy.";

            return text + " The clone starts from off. Network adapters with a static MAC address get a new dynamic address.";
        }
    }

    /// <inheritdoc />
    protected override bool CanFinish => !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Location);

    /// <summary>
    /// Reads the snapshots of the source. The window calls this method when it opens.
    /// An error shows in the wizard, and the user can still clone the current state.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the list is ready.</returns>
    public async Task LoadSnapshotsAsync(CancellationToken cancellationToken = default)
    {
        IsLoadingSnapshots = true;
        try
        {
            IReadOnlyList<VmSnapshotInfo> snapshots = await _service.GetSnapshotsAsync(_vm.Id, cancellationToken);
            Snapshots.Clear();
            foreach ((VmSnapshotInfo snapshot, int depth) in VmCloneServiceBase.TreeOrder(snapshots))
            {
                Snapshots.Add(new SnapshotChoice(snapshot, depth));
            }

            if (FindChoice(InitialSnapshot) is { } initial)
            {
                SelectedSnapshot = initial;
            }
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsLoadingSnapshots = false;
            OnPropertyChanged(nameof(HasSnapshots));
            OnPropertyChanged(nameof(SnapshotListText));
        }
    }

    /// <inheritdoc />
    protected override bool CanLeavePage(int pageIndex) =>
        pageIndex != SourcePage || !_fromSnapshot || _selectedSnapshot is not null;

    /// <inheritdoc />
    protected override void OnPageEntered(int pageIndex) => OnPropertyChanged(nameof(SummaryText));

    /// <inheritdoc />
    protected override async Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
    {
        VmCloneOptions options = Options;
        VmCloneResult result = await _service.CloneAsync(_vm.Id, IsSourceOff, options, progress, cancellationToken);

        if (Path.GetDirectoryName(VmCloneServiceBase.TrimSeparators(options.DestinationFolder)) is { Length: > 0 } parent)
        {
            _lastParentFolder = parent;
        }

        string text = $"Made the {(options.Type == VmCloneType.Linked ? "linked" : "full")} clone \"{result.Name}\" in {options.DestinationFolder}.";
        if (result.SnapshotName is not null)
        {
            text += $" Keep the snapshot \"{result.SnapshotName}\" of {SourceName}.";
        }

        if (result.Warning is not null)
        {
            text += " " + result.Warning;
        }

        return text;
    }

    /// <summary>
    /// Finds a snapshot in the list. The ID must agree; when no ID agrees, the name must agree.
    /// The name is a fallback for the sample services of --demo, which use different IDs.
    /// </summary>
    /// <param name="snapshot">The snapshot to find, or null.</param>
    /// <returns>The list item, or null when the snapshot is not in the list.</returns>
    private SnapshotChoice? FindChoice(VmSnapshotInfo? snapshot) =>
        snapshot is null
            ? null
            : Snapshots.FirstOrDefault(c => string.Equals(c.Snapshot.Id, snapshot.Id, StringComparison.OrdinalIgnoreCase))
                ?? Snapshots.FirstOrDefault(c => string.Equals(c.Snapshot.Name, snapshot.Name, StringComparison.Ordinal));

    /// <summary>
    /// Selects the current state or a snapshot as the clone source.
    /// </summary>
    /// <param name="fromSnapshot">True for a snapshot.</param>
    private void SetFromSnapshot(bool fromSnapshot)
    {
        if (_fromSnapshot == fromSnapshot)
        {
            return;
        }

        _fromSnapshot = fromSnapshot;
        // Select the newest snapshot first, the same as VMware Workstation.
        if (fromSnapshot && _selectedSnapshot is null && Snapshots.Count > 0)
        {
            _selectedSnapshot = Snapshots.MaxBy(c => c.Snapshot.Created);
            OnPropertyChanged(nameof(SelectedSnapshot));
        }

        OnPropertyChanged(nameof(FromSnapshot));
        OnPropertyChanged(nameof(FromCurrentState));
        OnPropertyChanged(nameof(SummaryText));
    }

    /// <summary>
    /// Selects a linked clone or a full clone.
    /// </summary>
    /// <param name="type">The clone type.</param>
    private void SetType(VmCloneType type)
    {
        if (_type == type)
        {
            return;
        }

        _type = type;
        OnPropertyChanged(nameof(IsLinked));
        OnPropertyChanged(nameof(IsFull));
        OnPropertyChanged(nameof(SummaryText));
    }
}
