using HyperVmware.Models.Settings;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// The base class of the drive pages that have no media file: the physical disk page and the key storage drive page.
/// These pages do not show a "Browse..." button.
/// </summary>
public abstract class FilelessDrivePageViewModel : DrivePageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The controller of the drive.</param>
    /// <param name="freeNodes">Gives the free locations that this drive can move to.</param>
    protected FilelessDrivePageViewModel(
        VmHardwareSettings original, DriveSettings drive, StorageControllerSettings controller, Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> freeNodes)
        : base(original, drive, controller, freeNodes)
    {
    }

    /// <inheritdoc />
    public override string BrowseFilter => string.Empty;

    /// <inheritdoc />
    protected override bool LockedWhileRunning => !IsNew && Node.Controller.Kind == ControllerKind.Ide;

    /// <inheritdoc />
    protected override bool HotRemovable => Node.Controller.Kind == ControllerKind.Scsi;
}

/// <summary>
/// The page of a physical (pass-through) disk. The virtual machine uses an offline disk of the host directly, without a
/// virtual disk file. Hyper-V cannot make checkpoints of a virtual machine with a physical disk, and cannot move or replicate it.
/// </summary>
public sealed class PhysicalDiskPageViewModel : FilelessDrivePageViewModel
{
    private readonly Func<PhysicalDiskPageViewModel, IReadOnlyList<HostPhysicalDisk>> _freeDisks;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The drive. Its media path is the WMI path of the host disk.</param>
    /// <param name="controller">The controller of the drive.</param>
    /// <param name="freeNodes">Gives the free locations that this drive can move to.</param>
    /// <param name="freeDisks">Gives the host disks that no other physical disk page uses.</param>
    public PhysicalDiskPageViewModel(
        VmHardwareSettings original,
        DriveSettings drive,
        StorageControllerSettings controller,
        Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> freeNodes,
        Func<PhysicalDiskPageViewModel, IReadOnlyList<HostPhysicalDisk>> freeDisks)
        : base(original, drive, controller, freeNodes)
    {
        _freeDisks = freeDisks;
    }

    /// <inheritdoc />
    protected override string KindName => "Physical Disk";

    /// <inheritdoc />
    public override string Glyph => "\uEDA2";

    /// <inheritdoc />
    public override int SortRank => 21;

    /// <inheritdoc />
    public override string Summary => SelectedDisk?.DisplayName ?? "No disk";

    /// <summary>The host disks that the user can select: the disk of this page and the free disks.</summary>
    public IReadOnlyList<HostPhysicalDisk> DiskChoices
    {
        get
        {
            IReadOnlyList<HostPhysicalDisk> free = _freeDisks(this);
            if (MediaPath.Length == 0 || free.Any(d => SamePath(d.Path, MediaPath)))
            {
                return free;
            }

            // The disk of this page is not in the host list, for example because it is online on the host now.
            return new[] { new HostPhysicalDisk(MediaPath, -1, "The disk that the virtual machine uses now") }.Concat(free).ToList();
        }
    }

    /// <summary>The selected host disk. Null when the page has no disk.</summary>
    public HostPhysicalDisk? SelectedDisk
    {
        get => DiskChoices.FirstOrDefault(d => SamePath(d.Path, MediaPath));
        set
        {
            if (value is not null && !SamePath(value.Path, MediaPath))
            {
                MediaPath = value.Path;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>
    /// Sends a change event for <see cref="DiskChoices"/>. The editor calls this when other pages select or release a disk.
    /// </summary>
    public void RefreshChoices()
    {
        OnPropertyChanged(nameof(DiskChoices));
        OnPropertyChanged(nameof(SelectedDisk));
    }

    /// <inheritdoc />
    protected override string? Validate() => MediaPath.Trim().Length == 0
        ? "Select a physical disk of the host. Take the disk offline on the host first, so that Hyper-V can use it."
        : null;

    /// <summary>
    /// Compares two WMI paths. The letter case can be different.
    /// </summary>
    /// <param name="a">The first path.</param>
    /// <param name="b">The second path.</param>
    /// <returns>True when the paths are the same.</returns>
    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The page of the key storage drive of a generation 1 virtual machine. A generation 1 virtual machine has no virtual TPM,
/// so the guest keeps its BitLocker keys on this small drive. The drive must be on an IDE controller and has no settings.
/// </summary>
public sealed class KeyStorageDrivePageViewModel : FilelessDrivePageViewModel
{
    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The IDE controller of the drive.</param>
    /// <param name="freeNodes">Gives the free locations that this drive can move to.</param>
    public KeyStorageDrivePageViewModel(
        VmHardwareSettings original, DriveSettings drive, StorageControllerSettings controller, Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> freeNodes)
        : base(original, drive, controller, freeNodes)
    {
    }

    /// <inheritdoc />
    protected override string KindName => "Key Storage Drive";

    /// <inheritdoc />
    public override string Glyph => "\uE72E";

    /// <inheritdoc />
    public override int SortRank => 22;

    /// <inheritdoc />
    public override string Summary => "BitLocker keys";

    /// <inheritdoc />
    protected override bool LockedWhileRunning => true;

    /// <inheritdoc />
    protected override bool HotRemovable => false;

    /// <inheritdoc />
    protected override DriveSettings Build() => base.Build() with { MediaPath = string.Empty };

    /// <inheritdoc />
    protected override string? Validate() => null;
}
