using System.IO;
using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// The view model of the Export dialog. It exports one virtual machine to a folder on the host.
/// </summary>
public sealed class ExportDialogViewModel : TransferDialogViewModelBase
{
    private static string _lastFolder = @"C:\Hyper-V\Exports";

    private readonly VmItemViewModel _vm;
    private string _destinationFolder = _lastFolder;
    private bool _includeSnapshots = true;
    private bool _createSubfolder = true;
    private LiveStateCapture _liveState = LiveStateCapture.SavedState;

    /// <summary>
    /// Makes the view model for one virtual machine.
    /// </summary>
    /// <param name="service">The transfer service of the connected host.</param>
    /// <param name="vm">The virtual machine to export.</param>
    public ExportDialogViewModel(IVmTransferService service, VmItemViewModel vm)
        : base(service)
    {
        _vm = vm;
    }

    /// <inheritdoc />
    public override string Title => $"Export {_vm.Name}";

    /// <inheritdoc />
    public override string StartText => "_Export";

    /// <summary>The name of the virtual machine.</summary>
    public string VmName => _vm.Name;

    /// <summary>True when the virtual machine runs. Then the dialog shows the live state choices.</summary>
    public bool IsRunning => _vm.State is not VmState.Off and not VmState.Saved;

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
    public VmExportOptions Options => new(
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
        return $"Exported \"{_vm.Name}\" to {resultFolder}.";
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
