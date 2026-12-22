using System.Collections.ObjectModel;
using HyperVmware.Manage;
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
/// map (mount) a disk on the host, compact it, and convert it to a different format or type. It also has the operations of the
/// Edit Virtual Hard Disk and Inspect Disk wizards of Hyper-V Manager: open any disk, make a disk, resize, merge and connect a parent.
/// One operation runs at a time. The dialog shows its progress, and the user can stop a compact or convert operation.
/// </summary>
public sealed class DiskUtilitiesViewModel : HostOperationsViewModelBase
{
    private readonly IVirtualDiskService _disks;
    private readonly IUserPrompt _prompt;
    private readonly DiskOwner? _owner;
    private readonly string _ownerName;
    private DiskItemViewModel? _selectedDisk;
    private bool _mountReadOnly = true;
    private bool _convertToVhdx = true;
    private bool _convertToFixed;
    private string _targetPath = string.Empty;
    private bool _useConvertedDisk;
    private string _openPath = string.Empty;
    private string _newSizeText = string.Empty;
    private string _newParentPath = string.Empty;
    private bool _ignoreMismatch;

    /// <summary>
    /// Makes the view model for the disks of a virtual machine.
    /// </summary>
    /// <param name="disks">The disk service of the host.</param>
    /// <param name="prompt">Asks the user before an operation that can damage a disk.</param>
    /// <param name="owner">The virtual machine.</param>
    public DiskUtilitiesViewModel(IVirtualDiskService disks, IUserPrompt prompt, DiskOwner owner)
        : this(disks, prompt, owner.Name)
    {
        _owner = owner;
    }

    /// <summary>
    /// Makes the view model for the disks of a host. The list is empty until the user opens or makes a disk.
    /// </summary>
    /// <param name="disks">The disk service of the host.</param>
    /// <param name="prompt">Asks the user before an operation that can damage a disk.</param>
    /// <param name="ownerName">The name of the host.</param>
    public DiskUtilitiesViewModel(IVirtualDiskService disks, IUserPrompt prompt, string ownerName)
    {
        _disks = disks;
        _prompt = prompt;
        _ownerName = ownerName;

        CompactCommand = Command(async _ => await CompactAsync(), _ => CompactProblem is null);
        ConvertCommand = Command(async _ => await ConvertAsync(), _ => ConvertProblem is null);
        MountCommand = Command(async _ => await MountAsync(), _ => MountProblem is null);
        UnmountCommand = Command(async _ => await UnmountAsync(), _ => !IsBusy && SelectedDisk?.IsMounted == true);
        RefreshCommand = Command(async _ => await LoadAsync(), _ => !IsBusy);
        OpenCommand = Command(async _ => await OpenAsync(OpenPath), _ => !IsBusy && OpenPath.Trim().Length > 0);
        OpenParentCommand = Command(async _ => await OpenAsync(SelectedDisk?.Info?.ParentPath), _ => !IsBusy && SelectedDisk?.HasParent == true);
        ResizeCommand = Command(async _ => await ResizeAsync(), _ => ResizeProblem is null);
        MergeCommand = Command(async _ => await MergeAsync(), _ => MergeProblem is null);
        ReconnectCommand = Command(async _ => await ReconnectAsync(), _ => ReconnectProblem is null);
    }

    /// <summary>The dialog title.</summary>
    public string Title => $"Virtual Disk Utilities - {_ownerName}";

    /// <summary>True when the dialog shows the disks of a virtual machine, false for the disks of a host.</summary>
    public bool HasVirtualMachine => _owner is not null;

    /// <summary>True when the Browse buttons can open the local file dialogs. The paths are on the host, so the host must be this computer.</summary>
    public bool CanBrowse { get; init; }

    /// <summary>The virtual hard disks of the virtual machine, and then the disks that the user opened.</summary>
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

    /// <summary>Opens the disk of <see cref="OpenPath"/>.</summary>
    public DelegateCommand OpenCommand { get; }

    /// <summary>Opens the parent of the selected disk.</summary>
    public DelegateCommand OpenParentCommand { get; }

    /// <summary>Changes the virtual size of the selected disk.</summary>
    public DelegateCommand ResizeCommand { get; }

    /// <summary>Merges the selected disk into its parent.</summary>
    public DelegateCommand MergeCommand { get; }

    /// <summary>Connects the selected disk to the parent of <see cref="NewParentPath"/>.</summary>
    public DelegateCommand ReconnectCommand { get; }

    /// <summary>The text that tells why the virtual machine state prevents the utilities. Null when the virtual machine is off, or when there is none.</summary>
    public string? StateProblem => _owner is null ? null : VirtualDiskRules.StateProblem(_owner.State);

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
                NewSizeText = value?.Info is { } data ? $"{data.MaxInternalSize / (double)(1L << 30):0.##}" : string.Empty;
                NewParentPath = value?.Info?.ParentPath ?? string.Empty;
                IgnoreMismatch = false;
                OnPropertyChanged(nameof(ReplaceProblem));
                OnPropertyChanged(nameof(CanUseConvertedDisk));
                Changed();
            }
        }
    }

    /// <summary>True to mount the disk read-only (the default, as in VMware Workstation).</summary>
    public bool MountReadOnly
    {
        get => _mountReadOnly;
        set => SetInput(ref _mountReadOnly, value);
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
    public bool CanUseConvertedDisk => SelectedDisk is { IsAttached: true, Info: { } info } && VirtualDiskRules.ReplaceProblem(info) is null;

    /// <summary>The text that tells why the virtual machine cannot use the converted disk. Null when it can.</summary>
    public string? ReplaceProblem => SelectedDisk is { IsAttached: true, Info: { } info } ? VirtualDiskRules.ReplaceProblem(info) : null;

    /// <summary>The path of the disk to open, on the host.</summary>
    public string OpenPath
    {
        get => _openPath;
        set => SetInput(ref _openPath, value ?? string.Empty);
    }

    /// <summary>The new virtual size of the selected disk in GB, as the user types it.</summary>
    public string NewSizeText
    {
        get => _newSizeText;
        set => SetInput(ref _newSizeText, value ?? string.Empty);
    }

    /// <summary>The path of the parent to connect, on the host.</summary>
    public string NewParentPath
    {
        get => _newParentPath;
        set => SetInput(ref _newParentPath, value ?? string.Empty);
    }

    /// <summary>True to accept a parent with a different identifier.</summary>
    public bool IgnoreMismatch
    {
        get => _ignoreMismatch;
        set => SetInput(ref _ignoreMismatch, value);
    }

    /// <summary>The text that tells why the size of the selected disk cannot change now. Null when it can.</summary>
    public string? ResizeProblem =>
        CommonProblem()
        ?? VirtualDiskRules.ResizeProblem(SelectedDisk!.Info!, NewDiskViewModel.ParseGigabytes(NewSizeText))
        ?? VirtualDiskRules.ParentUseProblem(SelectedUse);

    /// <summary>The text that tells why the selected disk cannot be merged now. Null when it can.</summary>
    public string? MergeProblem =>
        CommonProblem()
        ?? VirtualDiskRules.MergeProblem(SelectedDisk!.Info!)
        ?? VirtualDiskRules.MergeUseProblem(SelectedUse, VirtualDiskUse.None);

    /// <summary>
    /// The text that tells why the parent of the selected disk cannot be connected now. Null when it can.
    /// The disk data can be missing, because the host can fail to read a disk without its parent.
    /// </summary>
    public string? ReconnectProblem =>
        AccessProblem()
        ?? (SelectedDisk!.Info is { } info && info.Type != VirtualDiskType.Differencing ? "Only a differencing disk has a parent." : null)
        ?? VirtualDiskRules.ParentPathProblem(SelectedDisk.Path, NewParentPath);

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
    public string? MountProblem =>
        CommonProblem()
        ?? VirtualDiskRules.MountProblem(SelectedDisk!.Info!)
        ?? (MountReadOnly ? null : VirtualDiskRules.ParentUseProblem(SelectedUse));

    /// <summary>
    /// Reads the virtual hard disks of the virtual machine and the data of each disk. The disks that the user opened stay in the list.
    /// A disk that the host cannot read stays in the list with its error.
    /// </summary>
    /// <returns>A task that completes when the list is complete.</returns>
    public Task LoadAsync() => RunAsync("Reading the disks", async (_, token) =>
    {
        string? selected = SelectedDisk?.Path;
        List<string> opened = Disks.Where(d => !d.IsAttached).Select(d => d.Path).ToList();
        List<DiskItemViewModel> items = await ReadAttachedAsync(token);
        foreach (string path in opened)
        {
            items.Add(await ReadAsync(new DiskItemViewModel(path), token));
        }

        Disks.Clear();
        items.ForEach(Disks.Add);
        SelectedDisk = FindDisk(selected) ?? Disks.FirstOrDefault();
        return Disks.Count > 0 ? string.Empty
            : HasVirtualMachine ? "The virtual machine has no virtual hard disks."
            : "Open a disk file, or make a new disk.";
    });

    /// <summary>
    /// Opens a disk that is on the host. A disk that is in the list already is selected.
    /// </summary>
    /// <param name="path">The disk file path.</param>
    /// <returns>A task that completes when the disk is in the list.</returns>
    public Task OpenAsync(string? path) => RunAsync("Reading the disk", async (_, token) =>
    {
        string disk = path?.Trim() ?? string.Empty;
        if (FindDisk(disk) is { } known)
        {
            SelectedDisk = known;
            return string.Empty;
        }

        // A file that is not a disk does not go into the list. A disk that the host cannot read does, so that the user can connect its parent.
        if (VirtualDiskRules.FormatOf(disk) == VirtualDiskFormat.Unknown)
        {
            throw new HyperVServiceException("Select a virtual hard disk file (.vhd, .vhdx, .avhd, .avhdx or .vhds).");
        }

        DiskItemViewModel item = await ReadAsync(new DiskItemViewModel(disk), token);
        Disks.Add(item);
        SelectedDisk = item;
        OpenPath = string.Empty;
        return string.Empty;
    });

    /// <summary>
    /// Makes the view model of the New Virtual Disk dialog. The selected disk is the first proposal for the parent.
    /// </summary>
    /// <returns>The view model.</returns>
    public NewDiskViewModel NewDisk() => new(_disks, SelectedDisk?.Path ?? string.Empty) { CanBrowse = CanBrowse };

    /// <summary>
    /// Reads the virtual hard disks of the virtual machine.
    /// </summary>
    /// <param name="token">Token to stop the operation.</param>
    /// <returns>The items. Empty without a virtual machine.</returns>
    private async Task<List<DiskItemViewModel>> ReadAttachedAsync(CancellationToken token)
    {
        var items = new List<DiskItemViewModel>();
        if (_owner is null)
        {
            return items;
        }

        VmHardwareSettings settings = await _owner.Settings.GetSettingsAsync(_owner.Id, token);
        var controllers = settings.Controllers.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        foreach (DriveSettings drive in settings.Drives.Where(d => d.Kind == DriveKind.HardDisk && d.MediaPath.Length > 0))
        {
            string location = controllers.TryGetValue(drive.ControllerId, out StorageControllerSettings? c)
                ? $"{(c.Kind == ControllerKind.Scsi ? "SCSI" : "IDE")} {c.Number}:{drive.Location}"
                : $"Location {drive.Location}";
            items.Add(await ReadAsync(new DiskItemViewModel(drive.Id, location, drive.MediaPath), token));
        }

        return items;
    }

    /// <summary>
    /// Reads the data of a disk into its item. For a disk that the user opened, the method also finds the virtual machines that use it.
    /// </summary>
    /// <param name="item">The item. It gets the error text when the host cannot read the disk.</param>
    /// <param name="token">Token to stop the operation.</param>
    /// <returns>The same item.</returns>
    private async Task<DiskItemViewModel> ReadAsync(DiskItemViewModel item, CancellationToken token)
    {
        try
        {
            item.Info = await _disks.GetInfoAsync(item.Path, token);
            item.ErrorText = item.Info.ReadProblem;
        }
        catch (HyperVServiceException ex)
        {
            item.ErrorText = ex.Message;
        }

        if (!item.IsAttached)
        {
            item.Use = await _disks.GetUseAsync(item.Path, token);
        }

        return item;
    }

    /// <summary>
    /// Finds a disk in the list.
    /// </summary>
    /// <param name="path">The disk file path. Can be null.</param>
    /// <returns>The item, or null.</returns>
    private DiskItemViewModel? FindDisk(string? path) =>
        Disks.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Changes the virtual size of the selected disk.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task ResizeAsync() => RunOnDiskAsync(ResizeProblem, async (disk, progress, token) =>
    {
        long before = disk.Info!.MaxInternalSize;
        disk.Info = await _disks.ResizeAsync(disk.Path, NewDiskViewModel.ParseGigabytes(NewSizeText), progress, token);
        return disk.Info.MaxInternalSize > before
            ? $"The size of {disk.Name} is now {disk.CapacityText}. Expand the partition in the guest to use the new space."
            : $"The size of {disk.Name} is now {disk.CapacityText}.";
    });

    /// <summary>
    /// Merges the selected disk into its parent, after the user agrees. The parent takes the place of the disk in the list.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task MergeAsync()
    {
        if (MergeProblem is null && !_prompt.Confirm(
            "Merge Virtual Disk",
            $"Write the changes of {SelectedDisk!.Path} into {SelectedDisk.Info!.ParentPath}?\n\n"
                + "You cannot undo this. The other disks that have the same parent will not work. After the merge, the file of this disk is not a valid disk."))
        {
            return Task.CompletedTask;
        }

        return RunOnDiskAsync(MergeProblem, async (disk, progress, token) =>
        {
            VirtualDiskInfo parent = await _disks.MergeAsync(disk.Path, progress, token);

            // The merge is complete, so do not stop here.
            DiskItemViewModel? item = FindDisk(parent.Path);
            if (item is null)
            {
                item = await ReadAsync(new DiskItemViewModel(parent.Path), CancellationToken.None);
                Disks.Add(item);
            }

            item.Info = parent;
            Disks.Remove(disk);
            SelectedDisk = item;
            return $"Merged {disk.Name} into {parent.Path}. You can delete {disk.Path}.";
        });
    }

    /// <summary>
    /// Connects the selected disk to its parent at a new path. The user must agree before a mismatch is ignored.
    /// </summary>
    /// <returns>A task that completes when the operation ends.</returns>
    public Task ReconnectAsync()
    {
        if (ReconnectProblem is null && IgnoreMismatch && !_prompt.Confirm(
            "Connect Parent Disk",
            "Connect the parent disk although its identifier can be different?\n\n"
                + "If the content of the parent is not the same as before, the data of this disk is damaged. Make a copy of the two files first."))
        {
            return Task.CompletedTask;
        }

        return RunOnDiskAsync(ReconnectProblem, async (disk, _, token) =>
        {
            disk.Info = await _disks.ReconnectAsync(disk.Path, NewParentPath, IgnoreMismatch, token);
            disk.ErrorText = disk.Info.ReadProblem;
            IgnoreMismatch = false;
            return $"Connected {disk.Name} to {disk.Info.ParentPath}.";
        });
    }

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
        IVmSettingsService settings = _owner!.Settings;
        VmHardwareSettings original = await settings.GetSettingsAsync(_owner.Id, CancellationToken.None);
        VmHardwareSettings edited = original with
        {
            Drives = original.Drives.Select(d => d.Id == disk.DriveId ? d with { MediaPath = converted.Path } : d).ToList(),
        };
        await settings.ApplyAsync(original, edited, CancellationToken.None);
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
            ? $"Mounted {disk.Name} ({mode}) as {string.Join(", ", mount.DriveLetters)}. Disconnect it before a virtual machine uses it."
            : $"Mounted {disk.Name} ({mode}). Disconnect it before a virtual machine uses it.";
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
    /// Gives the problem that almost all the operations share: no access (see <see cref="AccessProblem"/>), or the host could not read the disk.
    /// </summary>
    /// <returns>The problem text, or null.</returns>
    private string? CommonProblem() =>
        AccessProblem()
        ?? (SelectedDisk!.Info is null ? SelectedDisk.ErrorText ?? "The disk data is not available." : SelectedDisk.Info.ReadProblem);

    /// <summary>
    /// Gives the problem that prevents a change to the selected disk: an operation runs, no disk is selected,
    /// the virtual machine is not off, or a different virtual machine uses the disk.
    /// </summary>
    /// <returns>The problem text, or null.</returns>
    private string? AccessProblem()
    {
        if (IsBusy)
        {
            return "An operation runs.";
        }

        if (SelectedDisk is not { } disk)
        {
            return "Select a disk.";
        }

        if (disk.IsAttached)
        {
            return StateProblem;
        }

        if (disk.Use is not { } use)
        {
            return "The dialog does not know which virtual machines use the disk. Click Refresh.";
        }

        // The state is known only for the virtual machine of the dialog.
        List<DiskUser> others = use.Direct.Where(u => !u.Id.Equals(_owner?.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        return others.Count > 0
            ? $"{VirtualDiskUse.Names(others)} uses this disk. Power it off, select it, and click VM > Manage > Virtual Disk Utilities."
            : use.Direct.Count > 0 || use.AsParent.Any(u => u.Id.Equals(_owner?.Id, StringComparison.OrdinalIgnoreCase)) ? StateProblem
            : null;
    }

    /// <summary>
    /// The known virtual machines that use the selected disk. For an attached disk this is only the virtual machine of the dialog.
    /// The service reads all of them again before a change that can damage a child disk.
    /// </summary>
    private VirtualDiskUse SelectedUse =>
        SelectedDisk is { IsAttached: true } && _owner is not null
            ? VirtualDiskUse.None with { Direct = new[] { new DiskUser(_owner.Id, _owner.Name) } }
            : SelectedDisk?.Use ?? VirtualDiskUse.None;

    /// <summary>
    /// Sets an input value and does the checks again.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="name">The property name.</param>
    private void SetInput<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetProperty(ref field, value, name))
        {
            Changed();
        }
    }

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

    /// <inheritdoc />
    protected override void OnChanged()
    {
        OnPropertyChanged(nameof(CompactProblem));
        OnPropertyChanged(nameof(ConvertProblem));
        OnPropertyChanged(nameof(MountProblem));
        OnPropertyChanged(nameof(ResizeProblem));
        OnPropertyChanged(nameof(MergeProblem));
        OnPropertyChanged(nameof(ReconnectProblem));
    }
}
