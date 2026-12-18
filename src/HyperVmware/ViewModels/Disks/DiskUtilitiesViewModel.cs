using System.Collections.ObjectModel;
using HyperVmware.Models;
using HyperVmware.Models.Disks;
using HyperVmware.Models.Settings;
using HyperVmware.Services;
using HyperVmware.Services.Disks;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.Disks;

/// <summary>
/// The view model of the "Virtual Disk Utilities" dialog, as the disk utilities of the VMware Workstation hard disk settings:
/// map (mount) a disk on the host, compact it, and convert it to a different format or type.
/// One operation runs at a time. The dialog shows its progress, and the user can stop a compact or convert operation.
/// </summary>
public sealed class DiskUtilitiesViewModel : ObservableObject
{
    private readonly IVirtualDiskService _disks;
    private readonly IVmSettingsService _settings;
    private readonly string _vmId;
    private readonly VmState _state;
    private readonly List<DelegateCommand> _commands = new();
    private CancellationTokenSource? _cancellation;
    private DiskItemViewModel? _selectedDisk;
    private bool _isBusy;
    private int _percent;
    private string _statusText = string.Empty;
    private string? _errorText;
    private bool _mountReadOnly = true;
    private bool _convertToVhdx = true;
    private bool _convertToFixed;
    private string _targetPath = string.Empty;
    private bool _useConvertedDisk;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="disks">The disk service of the host of the virtual machine.</param>
    /// <param name="settings">The settings service, to read the disks of the virtual machine and to replace a disk.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine name.</param>
    /// <param name="state">The power state of the virtual machine when the dialog opens.</param>
    public DiskUtilitiesViewModel(IVirtualDiskService disks, IVmSettingsService settings, string vmId, string vmName, VmState state)
    {
        _disks = disks;
        _settings = settings;
        _vmId = vmId;
        _state = state;
        VmName = vmName;

        CompactCommand = Command(async _ => await CompactAsync(), _ => CompactProblem is null);
        ConvertCommand = Command(async _ => await ConvertAsync(), _ => ConvertProblem is null);
        MountCommand = Command(async _ => await MountAsync(), _ => MountProblem is null);
        UnmountCommand = Command(async _ => await UnmountAsync(), _ => !IsBusy && SelectedDisk?.IsMounted == true);
        RefreshCommand = Command(async _ => await LoadAsync(), _ => !IsBusy);
        StopCommand = new DelegateCommand(_ => _cancellation?.Cancel());
    }

    /// <summary>The dialog title.</summary>
    public string Title => $"Virtual Disk Utilities - {VmName}";

    /// <summary>The virtual machine name.</summary>
    public string VmName { get; }

    /// <summary>The virtual hard disks of the virtual machine.</summary>
    public ObservableCollection<DiskItemViewModel> Disks { get; } = new();

    /// <summary>Compacts the selected disk.</summary>
    public DelegateCommand CompactCommand { get; }

    /// <summary>Converts the selected disk to a new file.</summary>
    public DelegateCommand ConvertCommand { get; }

    /// <summary>Mounts the selected disk on the host.</summary>
    public DelegateCommand MountCommand { get; }

    /// <summary>Removes the selected disk from the host.</summary>
    public DelegateCommand UnmountCommand { get; }

    /// <summary>Reads the disks again.</summary>
    public DelegateCommand RefreshCommand { get; }

    /// <summary>Stops the operation that runs.</summary>
    public DelegateCommand StopCommand { get; }

    /// <summary>The text that tells why the virtual machine state prevents the utilities. Null when the virtual machine is off.</summary>
    public string? StateProblem => VirtualDiskRules.StateProblem(_state);

    /// <summary>True when <see cref="StateProblem"/> has a value.</summary>
    public bool HasStateProblem => StateProblem is not null;

    /// <summary>The selected disk.</summary>
    public DiskItemViewModel? SelectedDisk
    {
        get => _selectedDisk;
        set
        {
            if (SetProperty(ref _selectedDisk, value))
            {
                if (value?.Info is { } info)
                {
                    (VirtualDiskFormat format, VirtualDiskType type) = VirtualDiskRules.DefaultConversion(info);
                    _convertToVhdx = format == VirtualDiskFormat.Vhdx;
                    _convertToFixed = type == VirtualDiskType.Fixed;
                    OnPropertyChanged(nameof(ConvertToVhdx));
                    OnPropertyChanged(nameof(ConvertToVhd));
                    OnPropertyChanged(nameof(ConvertToFixed));
                    OnPropertyChanged(nameof(ConvertToDynamic));
                }

                SuggestTarget();
                OnPropertyChanged(nameof(ReplaceProblem));
                OnPropertyChanged(nameof(CanUseConvertedDisk));
                Changed();
            }
        }
    }

    /// <summary>True while an operation runs.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                Changed();
            }
        }
    }

    /// <summary>The percent complete of the operation, from 0 to 100.</summary>
    public int Percent
    {
        get => _percent;
        private set => SetProperty(ref _percent, value);
    }

    /// <summary>The step that runs, or the result of the last operation.</summary>
    public string StepText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>The error of the last operation. Null when there is no error.</summary>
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

    /// <summary>True to mount the disk read-only (the default, as in VMware Workstation).</summary>
    public bool MountReadOnly
    {
        get => _mountReadOnly;
        set => SetProperty(ref _mountReadOnly, value);
    }

    /// <summary>True to convert to the VHDX format, false to convert to the VHD format.</summary>
    public bool ConvertToVhdx
    {
        get => _convertToVhdx;
        set
        {
            if (SetProperty(ref _convertToVhdx, value))
            {
                OnPropertyChanged(nameof(ConvertToVhd));
                SuggestTarget();
                Changed();
            }
        }
    }

    /// <summary>True to convert to the VHD format. The opposite of <see cref="ConvertToVhdx"/>, for the radio buttons.</summary>
    public bool ConvertToVhd
    {
        get => !_convertToVhdx;
        set => ConvertToVhdx = !value;
    }

    /// <summary>True to convert to a fixed size disk, false to convert to a dynamically expanding disk.</summary>
    public bool ConvertToFixed
    {
        get => _convertToFixed;
        set
        {
            if (SetProperty(ref _convertToFixed, value))
            {
                OnPropertyChanged(nameof(ConvertToDynamic));
                SuggestTarget();
                Changed();
            }
        }
    }

    /// <summary>True to convert to a dynamically expanding disk. The opposite of <see cref="ConvertToFixed"/>, for the radio buttons.</summary>
    public bool ConvertToDynamic
    {
        get => !_convertToFixed;
        set => ConvertToFixed = !value;
    }

    /// <summary>The path of the new file of a conversion, on the host.</summary>
    public string TargetPath
    {
        get => _targetPath;
        set
        {
            if (SetProperty(ref _targetPath, value ?? string.Empty))
            {
                Changed();
            }
        }
    }

    /// <summary>True to let the virtual machine use the converted disk in place of the selected disk. The old file stays.</summary>
    public bool UseConvertedDisk
    {
        get => _useConvertedDisk && CanUseConvertedDisk;
        set => SetProperty(ref _useConvertedDisk, value);
    }

    /// <summary>True when the virtual machine can use the converted disk. See <see cref="VirtualDiskRules.ReplaceProblem"/>.</summary>
    public bool CanUseConvertedDisk => SelectedDisk?.Info is { } info && VirtualDiskRules.ReplaceProblem(info) is null;

    /// <summary>The text that tells why the virtual machine cannot use the converted disk. Null when it can.</summary>
    public string? ReplaceProblem => SelectedDisk?.Info is { } info ? VirtualDiskRules.ReplaceProblem(info) : null;

    /// <summary>The conversion that the settings give.</summary>
    public VirtualDiskConversion? Conversion => SelectedDisk is { } disk
        ? new VirtualDiskConversion(
            disk.Path,
            TargetPath.Trim(),
            ConvertToVhdx ? VirtualDiskFormat.Vhdx : VirtualDiskFormat.Vhd,
            ConvertToFixed ? VirtualDiskType.Fixed : VirtualDiskType.Dynamic)
        : null;

    /// <summary>The text that tells why the selected disk cannot be compacted now. Null when it can.</summary>
    public string? CompactProblem => CommonProblem() ?? VirtualDiskRules.CompactProblem(SelectedDisk!.Info!);

    /// <summary>The text that tells why the selected disk cannot be converted with the settings now. Null when it can.</summary>
    public string? ConvertProblem => CommonProblem() ?? VirtualDiskRules.ConvertProblem(SelectedDisk!.Info!, Conversion!);

    /// <summary>The text that tells why the selected disk cannot be mounted now. Null when it can.</summary>
    public string? MountProblem => CommonProblem() ?? VirtualDiskRules.MountProblem(SelectedDisk!.Info!);

    /// <summary>
    /// Reads the virtual hard disks of the virtual machine and the data of each disk.
    /// A disk that the host cannot read stays in the list with its error.
    /// </summary>
    /// <returns>A task that completes when the list is complete.</returns>
    public Task LoadAsync() => RunAsync("Reading the disks", async (_, token) =>
    {
        string? selected = SelectedDisk?.DriveId;
        VmHardwareSettings settings = await _settings.GetSettingsAsync(_vmId, token);
        var controllers = settings.Controllers.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);

        Disks.Clear();
        foreach (DriveSettings drive in settings.Drives.Where(d => d.Kind == DriveKind.HardDisk && d.MediaPath.Length > 0))
        {
            string location = controllers.TryGetValue(drive.ControllerId, out StorageControllerSettings? c)
                ? $"{(c.Kind == ControllerKind.Scsi ? "SCSI" : "IDE")} {c.Number}:{drive.Location}"
                : $"Location {drive.Location}";
            var item = new DiskItemViewModel(drive.Id, location, drive.MediaPath);
            try
            {
                item.Info = await _disks.GetInfoAsync(drive.MediaPath, token);
            }
            catch (HyperVServiceException ex)
            {
                item.ErrorText = ex.Message;
            }

            Disks.Add(item);
        }

        SelectedDisk = Disks.FirstOrDefault(d => d.DriveId == selected) ?? Disks.FirstOrDefault();
        return Disks.Count == 0 ? "The virtual machine has no virtual hard disks." : string.Empty;
    });

    /// <summary>
    /// Compacts the selected disk.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task CompactAsync() => RunOnDiskAsync(CompactProblem, async (disk, progress, token) =>
    {
        long before = disk.Info!.FileSize;
        disk.Info = await _disks.CompactAsync(disk.Path, progress, token);
        long saved = Math.Max(0, before - disk.Info.FileSize);
        return $"Compacted {disk.Name}. The file is {SizeText.FromBytes(saved)} smaller.";
    });

    /// <summary>
    /// Converts the selected disk to a new file. When <see cref="UseConvertedDisk"/> is true, the virtual machine
    /// then uses the new file in place of the old file. The old file stays on the host.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task ConvertAsync() => RunOnDiskAsync(ConvertProblem, async (disk, progress, token) =>
    {
        bool replace = UseConvertedDisk;
        VirtualDiskInfo converted = await _disks.ConvertAsync(Conversion!, progress, token);
        if (!replace)
        {
            return $"Made {converted.Path}.";
        }

        string oldPath = disk.Path;
        VmHardwareSettings original = await _settings.GetSettingsAsync(_vmId, CancellationToken.None);
        VmHardwareSettings edited = original with
        {
            Drives = original.Drives.Select(d => d.Id == disk.DriveId ? d with { MediaPath = converted.Path } : d).ToList(),
        };
        await _settings.ApplyAsync(original, edited, CancellationToken.None);
        disk.Replace(converted);
        SuggestTarget();
        return $"Made {converted.Path}. The virtual machine now uses it. The old file {oldPath} was not deleted.";
    });

    /// <summary>
    /// Mounts the selected disk on the host.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task MountAsync() => RunOnDiskAsync(MountProblem, async (disk, _, token) =>
    {
        VirtualDiskMount mount = await _disks.MountAsync(disk.Path, MountReadOnly, token);
        disk.Info = disk.Info! with { IsMounted = true, DriveLetters = mount.DriveLetters };
        string mode = mount.ReadOnly ? "read-only" : "read/write";
        return mount.DriveLetters.Count > 0
            ? $"Mounted {disk.Name} ({mode}) as {string.Join(", ", mount.DriveLetters)}. Disconnect it before you power on the virtual machine."
            : $"Mounted {disk.Name} ({mode}). Disconnect it before you power on the virtual machine.";
    });

    /// <summary>
    /// Removes the selected disk from the host.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task UnmountAsync() => RunOnDiskAsync(SelectedDisk?.IsMounted == true ? null : "The disk is not mounted.", async (disk, _, token) =>
    {
        await _disks.UnmountAsync(disk.Path, token);
        disk.Info = disk.Info! with { IsMounted = false, DriveLetters = Array.Empty<string>() };
        return $"Disconnected {disk.Name} from the host.";
    });

    /// <summary>
    /// Gives the problem that all the operations share: an operation runs, the virtual machine is not off,
    /// no disk is selected, or the host could not read the disk.
    /// </summary>
    /// <returns>The problem text, or null.</returns>
    private string? CommonProblem() =>
        IsBusy ? "An operation runs."
        : StateProblem is { } state ? state
        : SelectedDisk is null ? "Select a disk."
        : SelectedDisk.Info is null ? SelectedDisk.ErrorText ?? "The disk data is not available."
        : null;

    /// <summary>
    /// Runs an operation on the selected disk when its check gives no problem.
    /// </summary>
    /// <param name="problem">The problem text of the check, or null.</param>
    /// <param name="operation">The operation. It gets the disk, the progress and the stop token, and gives the result text.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    private Task RunOnDiskAsync(string? problem, Func<DiskItemViewModel, IProgress<VmTransferProgress>, CancellationToken, Task<string>> operation)
    {
        if (problem is not null || SelectedDisk is not { } disk)
        {
            ErrorText = problem ?? "Select a disk.";
            return Task.CompletedTask;
        }

        return RunAsync(string.Empty, (progress, token) => operation(disk, progress, token));
    }

    /// <summary>
    /// Runs one operation: sets the busy state, shows the progress and shows the result, the error or "Stopped".
    /// </summary>
    /// <param name="step">The first progress text.</param>
    /// <param name="operation">The operation. It gets the progress and the stop token, and gives the result text.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    private async Task RunAsync(string step, Func<IProgress<VmTransferProgress>, CancellationToken, Task<string>> operation)
    {
        if (IsBusy)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        ErrorText = null;
        Percent = 0;
        StepText = step;
        IsBusy = true;
        // Without a WPF dispatcher, Progress sends the reports to the thread pool. A late report must not
        // replace the result text, so the lock stops the reports when the operation ends.
        var progressLock = new object();
        bool ended = false;
        var progress = new Progress<VmTransferProgress>(p =>
        {
            lock (progressLock)
            {
                if (!ended)
                {
                    Percent = p.Percent;
                    StepText = p.Step;
                }
            }
        });

        // Stops the progress reports. The caller sets the end text after this call.
        void End()
        {
            lock (progressLock)
            {
                ended = true;
            }
        }

        try
        {
            string result = await operation(progress, cancellation.Token);
            End();
            StepText = result;
            Percent = 0;
        }
        catch (OperationCanceledException)
        {
            End();
            StepText = "Stopped.";
            Percent = 0;
        }
        catch (HyperVServiceException ex)
        {
            End();
            ErrorText = ex.Message;
            StepText = string.Empty;
            Percent = 0;
        }
        finally
        {
            _cancellation = null;
            IsBusy = false;
        }
    }

    /// <summary>
    /// Puts a name for the converted file in <see cref="TargetPath"/>, from the selected disk and the format and type.
    /// </summary>
    private void SuggestTarget()
    {
        if (SelectedDisk is { } disk)
        {
            TargetPath = VirtualDiskRules.SuggestTargetPath(
                disk.Path,
                ConvertToVhdx ? VirtualDiskFormat.Vhdx : VirtualDiskFormat.Vhd,
                ConvertToFixed ? VirtualDiskType.Fixed : VirtualDiskType.Dynamic);
        }
    }

    /// <summary>
    /// Tells the view that the checks and the commands can have a different result.
    /// </summary>
    private void Changed()
    {
        OnPropertyChanged(nameof(CompactProblem));
        OnPropertyChanged(nameof(ConvertProblem));
        OnPropertyChanged(nameof(MountProblem));
        foreach (DelegateCommand command in _commands)
        {
            command.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Makes a command and keeps it, so that <see cref="Changed"/> can update it.
    /// </summary>
    /// <param name="execute">The action.</param>
    /// <param name="canExecute">The check.</param>
    /// <returns>The command.</returns>
    private DelegateCommand Command(Action<object?> execute, Func<object?, bool> canExecute)
    {
        var command = new DelegateCommand(execute, canExecute);
        _commands.Add(command);
        return command;
    }
}
