using System.IO;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the Export dialog. It exports one virtual machine to a folder on the host,
/// or one snapshot of it as a new virtual machine with no snapshots.
/// </summary>
public sealed class ExportDialogViewModel : TransferDialogViewModelBase
{
    private static string _lastFolder = @"C:\Hyper-V\Exports";

    private readonly VmItemViewModel _vm;
    private readonly VmSnapshotInfo? _snapshot;
    private string _destinationFolder = _lastFolder;
    private bool _includeSnapshots = true;
    private bool _createSubfolder = true;
    private LiveStateCapture _liveState = LiveStateCapture.SavedState;

    /// <summary>
    /// Makes the view model for one virtual machine.
    /// </summary>
    /// <param name="service">The transfer service of the connected host.</param>
    /// <param name="vm">The virtual machine to export.</param>
    /// <param name="snapshot">The snapshot to export as a new virtual machine, or null to export the virtual machine.</param>
    public ExportDialogViewModel(IVmTransferService service, VmItemViewModel vm, VmSnapshotInfo? snapshot = null)
        : base(service)
    {
        _vm = vm;
        _snapshot = snapshot;
    }

    /// <inheritdoc />
    public override string Title => _snapshot is { } s ? $"Export Snapshot \"{s.Name}\" of {_vm.Name}" : $"Export {_vm.Name}";

    /// <summary>True when the dialog exports the virtual machine. False when it exports one snapshot.</summary>
    public bool IsWholeVm => _snapshot is null;

    /// <summary>The text at the top of the dialog.</summary>
    public string Description => _snapshot is { } s
        ? $"Export copies the snapshot \"{s.Name}\" to a folder on the host, as a new virtual machine with no snapshots. "
            + "The export has the configuration and the disks of the snapshot. Import the export to make the new virtual machine."
        : "Export copies the configuration, the virtual hard disks and the snapshots to a folder on the host. "
            + "You can import the export on this host or on a different host.";

    /// <inheritdoc />
    public override string StartText => "_Export";

    /// <summary>The name of the virtual machine.</summary>
    public string VmName => _vm.Name;

    /// <summary>
    /// True when the virtual machine runs and the dialog exports the virtual machine. Then the dialog shows the live state choices.
    /// A snapshot does not change, so its export does not need them.
    /// </summary>
    public bool IsRunning => _snapshot is null && _vm.State is not VmState.Off and not VmState.Saved;

    /// <summary>The folder on the host that gets the export.</summary>
    public string DestinationFolder
    {
        get => _destinationFolder;
        set
        {
            if (SetProperty(ref _destinationFolder, value))
            {
                OnPropertyChanged(nameof(ResultFolder));
            }
        }
    }

    /// <summary>True to export all snapshots. False to export only the current state.</summary>
    public bool IncludeSnapshots
    {
        get => _includeSnapshots;
        set => SetProperty(ref _includeSnapshots, value);
    }

    /// <summary>True to put the export in a subfolder with the name of the virtual machine.</summary>
    public bool CreateSubfolder
    {
        get => _createSubfolder;
        set
        {
            if (SetProperty(ref _createSubfolder, value))
            {
                OnPropertyChanged(nameof(ResultFolder));
            }
        }
    }

    /// <summary>The folder that will have the export, for example "D:\Exports\Web01".</summary>
    public string ResultFolder
    {
        get
        {
            string folder = VmTransferServiceBase.TrimSeparators(DestinationFolder);
            return CreateSubfolder && folder.Length > 0 ? Path.Combine(folder, _vm.Name) : folder;
        }
    }

    /// <summary>True to capture the memory of a running virtual machine (saved state).</summary>
    public bool CaptureSavedState
    {
        get => _liveState == LiveStateCapture.SavedState;
        set => SetLiveState(value, LiveStateCapture.SavedState);
    }

    /// <summary>True to use the guest backup service (application consistent).</summary>
    public bool CaptureApplicationConsistent
    {
        get => _liveState == LiveStateCapture.ApplicationConsistent;
        set => SetLiveState(value, LiveStateCapture.ApplicationConsistent);
    }

    /// <summary>True to copy only the disks (crash consistent).</summary>
    public bool CaptureCrashConsistent
    {
        get => _liveState == LiveStateCapture.CrashConsistent;
        set => SetLiveState(value, LiveStateCapture.CrashConsistent);
    }

    /// <summary>The export settings from the current values.</summary>
    public VmExportOptions Options => _snapshot is { } s
        ? VmExportOptions.ForSnapshot(DestinationFolder.Trim(), s.Id, CreateSubfolder)
        : new(
            DestinationFolder.Trim(),
            IncludeSnapshots ? SnapshotExportMode.AllSnapshots : SnapshotExportMode.NoSnapshots,
            _liveState,
            CreateSubfolder);

    /// <inheritdoc />
    protected override bool CanStart => !string.IsNullOrWhiteSpace(DestinationFolder);

    /// <inheritdoc />
    protected override async Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
    {
        string resultFolder = ResultFolder;
        await Service.ExportAsync(_vm.Id, Options, progress, cancellationToken);
        _lastFolder = DestinationFolder.Trim();
        return _snapshot is { } s
            ? $"Exported the snapshot \"{s.Name}\" of \"{_vm.Name}\" to {resultFolder}. Use File > Import to make the new virtual machine."
            : $"Exported \"{_vm.Name}\" to {resultFolder}.";
    }

    /// <summary>
    /// Sets the live state choice from a radio button. A cleared radio button does not change the value.
    /// </summary>
    /// <param name="isChecked">The new radio button value.</param>
    /// <param name="value">The choice of the radio button.</param>
    private void SetLiveState(bool isChecked, LiveStateCapture value)
    {
        if (!isChecked || _liveState == value)
        {
            return;
        }

        _liveState = value;
        OnPropertyChanged(nameof(CaptureSavedState));
        OnPropertyChanged(nameof(CaptureApplicationConsistent));
        OnPropertyChanged(nameof(CaptureCrashConsistent));
    }
}
