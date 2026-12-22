using HyperVmware.Conversion.Floppy;
using HyperVmware.Models.Settings;
using HyperVmware.Networking;
using HyperVmware.SettingsRules;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// A location for a drive: a controller and a position on it. VMware calls this the "virtual device node".
/// </summary>
/// <param name="Controller">The controller.</param>
/// <param name="Location">The position on the controller, from zero.</param>
public sealed record DeviceNode(StorageControllerSettings Controller, int Location)
{
    /// <summary>The text to show, for example "SCSI 0:1".</summary>
    public string Text => $"{Controller.DisplayName}:{Location}";

    /// <summary>
    /// Gives <see cref="Text"/>, so that a control without a template shows it.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => Text;
}

/// <summary>
/// A page with a media file path and a "Browse..." button. The settings dialog uses this interface to open the
/// correct file dialog for the hard disk, DVD drive and floppy drive pages.
/// </summary>
public interface IMediaFilePage
{
    /// <summary>The filter text for the file dialog.</summary>
    string BrowseFilter { get; }

    /// <summary>True when the host is this computer and the page can change. Then the dialog can show a file dialog.</summary>
    bool CanBrowse { get; }

    /// <summary>True when the user selects a name for a new file. Then the dialog shows a save dialog, not an open dialog.</summary>
    bool BrowsesForNewFile { get; }

    /// <summary>The extension that the save dialog adds to a new file name, for example ".vhdx".</summary>
    string DefaultExtension { get; }
}

/// <summary>
/// The rules that the pages of a drive with an image file or no media share: the DVD drive (.iso) and the floppy drive (.vfd).
/// </summary>
public static class ImageMediaRules
{
    /// <summary>The summary text of an empty drive.</summary>
    public const string EmptyText = "Empty";

    /// <summary>
    /// Gives the file name of a host path. The host is Windows, so the method accepts "\" and "/" as separators on all platforms.
    /// </summary>
    /// <param name="path">The path on the host.</param>
    /// <returns>The file name, or an empty text.</returns>
    public static string FileName(string path) => Services.HostPaths.FileName(path);

    /// <summary>
    /// Gives the summary text of the drive, for example "Using file setup.iso" or "Empty".
    /// </summary>
    /// <param name="hasMedia">True when the drive uses a file.</param>
    /// <param name="path">The path of the file on the host.</param>
    /// <param name="createNew">True when the dialog makes a new file.</param>
    /// <returns>The text.</returns>
    public static string Summary(bool hasMedia, string path, bool createNew = false)
    {
        string name = FileName(path.Trim());
        if (!hasMedia || name.Length == 0)
        {
            return EmptyText;
        }

        return createNew ? $"New file {name}" : $"Using file {name}";
    }

    /// <summary>
    /// Checks the file of a drive that can be empty.
    /// </summary>
    /// <param name="hasMedia">True when the drive uses a file.</param>
    /// <param name="path">The path of the file on the host.</param>
    /// <param name="extension">The necessary extension, for example ".iso".</param>
    /// <param name="fileKind">The name of the file type with its article, for example "an ISO image file".</param>
    /// <returns>The error, or null when the values are correct.</returns>
    public static string? Validate(bool hasMedia, string path, string extension, string fileKind) =>
        Validate(hasMedia, path, fileKind, new[] { extension });

    /// <summary>
    /// Checks the file of a drive that can be empty and that accepts more than one file type.
    /// </summary>
    /// <param name="hasMedia">True when the drive uses a file.</param>
    /// <param name="path">The path of the file on the host.</param>
    /// <param name="fileKind">The name of the file type with its article, for example "a floppy disk image".</param>
    /// <param name="extensions">The accepted extensions, for example ".img" and ".vfd".</param>
    /// <returns>The error, or null when the values are correct.</returns>
    public static string? Validate(bool hasMedia, string path, string fileKind, IReadOnlyList<string> extensions)
    {
        if (!hasMedia)
        {
            return null;
        }

        string trimmed = path.Trim();
        if (trimmed.Length == 0)
        {
            return $"Select {fileKind}, or select \"{EmptyText}\".";
        }

        foreach (string extension in extensions)
        {
            if (trimmed.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return extensions.Count == 1
            ? $"The file must have the extension {extensions[0]}."
            : $"The file must have one of these extensions: {string.Join(", ", extensions)}.";
    }
}

/// <summary>
/// The page of a SCSI controller.
/// </summary>
public sealed class ScsiControllerPageViewModel : DevicePageViewModel
{
    private readonly Func<StorageControllerSettings, int> _driveCount;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="controller">The controller.</param>
    /// <param name="driveCount">Gives the number of drives on a controller now.</param>
    public ScsiControllerPageViewModel(VmHardwareSettings original, StorageControllerSettings controller, Func<StorageControllerSettings, int> driveCount)
        : base(original, controller.Id)
    {
        Controller = controller;
        _driveCount = driveCount;
    }

    /// <summary>The controller.</summary>
    public StorageControllerSettings Controller { get; }

    /// <inheritdoc />
    public override string Title => $"SCSI Controller {Controller.Number}";

    /// <inheritdoc />
    public override string Glyph => "\uE8CE";

    /// <inheritdoc />
    public override string Summary
    {
        get
        {
            int count = _driveCount(Controller);
            return count == 1 ? "1 drive" : $"{count} drives";
        }
    }

    /// <inheritdoc />
    public override int SortRank => 50 + Controller.Number;

    /// <summary>True when the controller has no drives and the virtual machine is off. Hyper-V does not remove a controller with drives.</summary>
    public override bool CanRemove => base.CanRemove && _driveCount(Controller) == 0;

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.Controllers.Add(Controller);
}

/// <summary>
/// The base class of the hard disk and DVD drive pages. It holds the location and the media file.
/// </summary>
public abstract class DrivePageViewModel : DevicePageViewModel, IMediaFilePage
{
    private readonly Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> _freeNodes;
    private DeviceNode _node;
    private string _mediaPath;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The controller of the drive.</param>
    /// <param name="freeNodes">Gives the free locations that this drive can move to.</param>
    protected DrivePageViewModel(
        VmHardwareSettings original, DriveSettings drive, StorageControllerSettings controller, Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> freeNodes)
        : base(original, drive.Id)
    {
        Drive = drive;
        _node = new DeviceNode(controller, drive.Location);
        _mediaPath = drive.MediaPath;
        _freeNodes = freeNodes;
    }

    /// <summary>The drive as the page got it.</summary>
    protected DriveSettings Drive { get; }

    /// <summary>The drive type.</summary>
    public DriveKind Kind => Drive.Kind;

    /// <summary>The location of the drive.</summary>
    public DeviceNode Node
    {
        get => _node;
        set
        {
            if (value is not null && Edit(ref _node, value))
            {
                OnPropertyChanged(nameof(NodeChoices));
                OnPropertyChanged(nameof(NodeNote));
                OnNodeChanged();
            }
        }
    }

    /// <summary>
    /// Runs after the user moves the drive to another location. Pages override it to send change events for values that depend on the controller.
    /// </summary>
    protected virtual void OnNodeChanged()
    {
    }

    /// <summary>The locations that the user can select: the current location and the free locations.</summary>
    public IReadOnlyList<DeviceNode> NodeChoices => new[] { Node }.Concat(_freeNodes(this)).ToList();

    /// <summary>
    /// True when the user can change the location. A drive that exists can move only while the virtual machine is off,
    /// because the host detaches it and attaches it again. A disk with snapshots does not move, so that its snapshot files stay safe.
    /// </summary>
    public bool CanEditNode => IsNew || (!IsRunning && IsEditable && !VirtualDiskRules.IsCheckpointDisk(Drive.MediaPath));

    /// <summary>The text next to the location: why the drive cannot move, or what a move does.</summary>
    public string NodeNote
    {
        get
        {
            if (Original.IsSnapshot)
            {
                return string.Empty;
            }

            if (!CanEditNode)
            {
                return IsRunning ? "Power off the virtual machine to move the drive." : "Delete the snapshots before you move this disk.";
            }

            return Original.Generation == 1 && Kind == DriveKind.HardDisk && Node.Controller.Kind == ControllerKind.Scsi
                ? "A generation 1 virtual machine cannot start from a SCSI disk."
                : "To move the drive, select a free location.";
        }
    }

    /// <summary>The path of the media file (VHD, VHDX or ISO) on the host. Empty when there is no media.</summary>
    public string MediaPath
    {
        get => _mediaPath;
        set => Edit(ref _mediaPath, value ?? string.Empty);
    }

    /// <summary>The file name of the media, or an empty text.</summary>
    protected string MediaName => ImageMediaRules.FileName(MediaPath);

    /// <inheritdoc />
    public bool CanBrowse => Original.HostIsLocal && IsEditable;

    /// <inheritdoc />
    public abstract string BrowseFilter { get; }

    /// <inheritdoc />
    public virtual bool BrowsesForNewFile => false;

    /// <inheritdoc />
    public virtual string DefaultExtension => string.Empty;

    /// <summary>The name of the drive type, for example "Hard Disk".</summary>
    protected abstract string KindName { get; }

    /// <inheritdoc />
    public override string Title => $"{KindName} ({Node.Text})";

    /// <inheritdoc />
    public override int SortRank => 20 + (int)Drive.Kind * 10;

    /// <summary>
    /// Sends a change event for <see cref="NodeChoices"/>. The editor calls this when other drives move.
    /// </summary>
    public void RefreshNodes() => OnPropertyChanged(nameof(NodeChoices));

    /// <summary>
    /// Makes the drive record with the values of the page.
    /// </summary>
    /// <returns>The drive record.</returns>
    protected virtual DriveSettings Build() => Drive with
    {
        ControllerId = Node.Controller.Id,
        Location = Node.Location,
        MediaPath = MediaPath.Trim(),
    };

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.Drives.Add(Build());
}

/// <summary>
/// The page of a hard disk. For a new disk, the user can make a new virtual disk file or use a file that exists.
/// For a disk that exists, the user can change the file or expand the disk.
/// </summary>
public sealed class HardDiskPageViewModel : DrivePageViewModel
{
    /// <summary>The largest size of a VHDX file in gigabytes (64 TB).</summary>
    public const double MaximumVhdxGB = VirtualDiskRules.MaximumVhdxGB;

    /// <summary>The largest size of a VHD file in gigabytes.</summary>
    public const double MaximumVhdGB = VirtualDiskRules.MaximumVhdGB;

    private const double BytesPerGB = 1024.0 * 1024 * 1024;

    private bool _createNew;
    private double _newSizeGB;
    private bool _newDynamic;
    private double _expandToGB;
    private bool _qosEnabled;
    private long _minimumIops;
    private long _maximumIops;
    private bool _sharedDisk;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The controller of the drive.</param>
    /// <param name="freeNodes">Gives the free locations that this drive can move to.</param>
    /// <param name="createNew">True to make a new virtual disk file. Only for a new drive.</param>
    public HardDiskPageViewModel(
        VmHardwareSettings original,
        DriveSettings drive,
        StorageControllerSettings controller,
        Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> freeNodes,
        bool createNew = false)
        : base(original, drive, controller, freeNodes)
    {
        _createNew = createNew && IsNew;
        _newSizeGB = drive.NewDiskBytes > 0 ? drive.NewDiskBytes / BytesPerGB : 127;
        _newDynamic = drive.NewDiskDynamic;
        _qosEnabled = drive.MinimumIops > 0 || drive.MaximumIops > 0;
        _minimumIops = drive.MinimumIops;
        _maximumIops = drive.MaximumIops;
        _sharedDisk = drive.SharedDisk;
        Refresh();
    }

    /// <inheritdoc />
    protected override string KindName => "Hard Disk";

    /// <inheritdoc />
    public override string Glyph => "\uEDA2";

    /// <inheritdoc />
    public override string Summary => CreateNew
        ? $"New, {NewSizeGB:0.##} GB"
        : Drive.CapacityBytes > 0 ? SizeText.FromBytes(Drive.CapacityBytes) : (MediaName.Length > 0 ? MediaName : "No disk");

    /// <inheritdoc />
    public override string BrowseFilter => VirtualDiskRules.BrowseFilter;

    /// <inheritdoc />
    public override bool BrowsesForNewFile => CreateNew;

    /// <inheritdoc />
    public override string DefaultExtension => ".vhdx";

    /// <inheritdoc />
    protected override bool LockedWhileRunning => !IsNew && Node.Controller.Kind == ControllerKind.Ide;

    /// <inheritdoc />
    protected override bool HotRemovable => Node.Controller.Kind == ControllerKind.Scsi;

    /// <summary>True for a new drive. Then the user selects to make a new file or to use a file that exists.</summary>
    public bool CanChooseSource => IsNew;

    /// <summary>True to make a new virtual disk file.</summary>
    public bool CreateNew
    {
        get => _createNew;
        set
        {
            if (Edit(ref _createNew, value && IsNew))
            {
                OnPropertyChanged(nameof(UseExisting));
            }
        }
    }

    /// <summary>True to use a virtual disk file that exists.</summary>
    public bool UseExisting
    {
        get => !CreateNew;
        set => CreateNew = !value;
    }

    /// <summary>The size of the new disk in gigabytes.</summary>
    public double NewSizeGB
    {
        get => _newSizeGB;
        set => Edit(ref _newSizeGB, value);
    }

    /// <summary>True to make a file that grows as necessary. False to allocate all the space now.</summary>
    public bool NewDynamic
    {
        get => _newDynamic;
        set => Edit(ref _newDynamic, value);
    }

    /// <summary>The virtual size of the disk as text, for example "127 GB". A dash when not known.</summary>
    public string CapacityText => Drive.CapacityBytes > 0 ? SizeText.FromBytes(Drive.CapacityBytes) : "-";

    /// <summary>True when the page shows the capacity: for a disk that exists. A new drive has no capacity yet.</summary>
    public bool ShowsCapacity => !IsNew;

    /// <summary>True when the disk can expand: a disk that exists and has a file.</summary>
    public bool CanExpand => !IsNew && Drive.MediaPath.Length > 0 && Drive.CapacityBytes > 0;

    /// <summary>The new size in gigabytes to expand the disk to. Zero means no change.</summary>
    public double ExpandToGB
    {
        get => _expandToGB;
        set => Edit(ref _expandToGB, value);
    }

    /// <summary>True when Storage QoS is on: the disk has a minimum or a maximum IOPS value.</summary>
    public bool QosEnabled
    {
        get => _qosEnabled;
        set => Edit(ref _qosEnabled, value);
    }

    /// <summary>The minimum (reserved) IOPS, in normalized 8 KB operations. Zero means no reservation.</summary>
    public long MinimumIops
    {
        get => _minimumIops;
        set => Edit(ref _minimumIops, value);
    }

    /// <summary>The maximum IOPS, in normalized 8 KB operations. Zero means no limit.</summary>
    public long MaximumIops
    {
        get => _maximumIops;
        set => Edit(ref _maximumIops, value);
    }

    /// <summary>
    /// True when the disk is shared with other virtual machines (SCSI persistent reservations), for a guest cluster.
    /// </summary>
    public bool SharedDisk
    {
        get => _sharedDisk;
        set => Edit(ref _sharedDisk, value);
    }

    /// <summary>True when the drive is on a SCSI controller. Only a disk on a SCSI controller can be shared.</summary>
    public bool IsOnScsi => Node.Controller.Kind == ControllerKind.Scsi;

    /// <inheritdoc />
    protected override void OnNodeChanged() => OnPropertyChanged(nameof(IsOnScsi));

    /// <summary>True when the user can change <see cref="SharedDisk"/>: the virtual machine is off, or the drive is new.</summary>
    public bool CanEditSharing => IsEditable && (IsNew || !IsRunning);

    /// <inheritdoc />
    protected override DriveSettings Build() => base.Build() with
    {
        SharedDisk = SharedDisk,
        NewDiskBytes = CreateNew ? (long)Math.Round(NewSizeGB * BytesPerGB) : 0,
        NewDiskDynamic = NewDynamic,
        ExpandToBytes = CanExpand && ExpandToGB > 0 ? (long)Math.Round(ExpandToGB * BytesPerGB) : 0,
        MinimumIops = QosEnabled ? MinimumIops : 0,
        MaximumIops = QosEnabled ? MaximumIops : 0,
    };

    /// <inheritdoc />
    protected override string? Validate()
    {
        string path = MediaPath.Trim();
        double maximumGB = VirtualDiskRules.MaximumGB(VirtualDiskRules.FormatOf(path));
        if (IsNew && path.Length == 0)
        {
            return CreateNew ? "Type the path of the new virtual disk file." : "Select a virtual disk file.";
        }

        if (CreateNew && VirtualDiskRules.IsCheckpointDisk(path))
        {
            return "A new virtual disk file must have the extension .vhdx, .vhd or .vhds. The .avhdx and .avhd extensions are for checkpoint disks.";
        }

        if (VirtualDiskRules.ValidateDisk(path, SharedDisk, IsOnScsi, IsNew ? null : Drive.MediaPath) is { } disk)
        {
            return disk;
        }

        if (QosEnabled && SettingsFieldRules.ValidateIops(MinimumIops, MaximumIops) is { } qos)
        {
            return qos;
        }

        if (CreateNew)
        {
            return Range(NewSizeGB, 1, maximumGB, "The disk size (GB)");
        }

        if (ExpandToGB > 0 && CanExpand)
        {
            double current = Drive.CapacityBytes / BytesPerGB;
            return ExpandToGB <= current
                ? $"The new size must be more than the current size ({current:0.##} GB)."
                : Range(ExpandToGB, 1, maximumGB, "The new size (GB)");
        }

        return null;
    }
}

/// <summary>
/// The page of a DVD drive. The drive can use an ISO file or be empty.
/// </summary>
public sealed class DvdDrivePageViewModel : DrivePageViewModel
{
    private bool _hasMedia;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The controller of the drive.</param>
    /// <param name="freeNodes">Gives the free locations that this drive can move to.</param>
    public DvdDrivePageViewModel(
        VmHardwareSettings original, DriveSettings drive, StorageControllerSettings controller, Func<DrivePageViewModel, IReadOnlyList<DeviceNode>> freeNodes)
        : base(original, drive, controller, freeNodes)
    {
        _hasMedia = drive.MediaPath.Length > 0;
    }

    /// <inheritdoc />
    protected override string KindName => "CD/DVD";

    /// <inheritdoc />
    public override string Glyph => "\uE958";

    /// <inheritdoc />
    public override string Summary => ImageMediaRules.Summary(HasMedia, MediaPath);

    /// <inheritdoc />
    public override string BrowseFilter => "Disc images (*.iso)|*.iso|All files (*.*)|*.*";

    /// <summary>True when the drive uses an ISO file. False when the drive is empty.</summary>
    public bool HasMedia
    {
        get => _hasMedia;
        set
        {
            if (Edit(ref _hasMedia, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    /// <summary>True when the drive is empty.</summary>
    public bool IsEmpty
    {
        get => !HasMedia;
        set => HasMedia = !value;
    }

    /// <inheritdoc />
    protected override DriveSettings Build() => HasMedia ? base.Build() : base.Build() with { MediaPath = string.Empty };

    /// <inheritdoc />
    protected override string? Validate() => ImageMediaRules.Validate(HasMedia, MediaPath, ".iso", "an ISO image file");
}

/// <summary>
/// The page of the floppy drive of a generation 1 virtual machine. The drive can use a floppy disk image or be empty.
/// Hyper-V uses only .vfd files: the settings service converts an image of another format (see <see cref="FloppyImageFormat"/>)
/// to a .vfd file next to the image. The page can also make a new blank floppy disk file. The media can change while the virtual machine runs.
/// Hyper-V gives each generation 1 virtual machine one floppy drive, so the user cannot add or remove it.
/// </summary>
public sealed class FloppyDrivePageViewModel : SettingsPageViewModel, IMediaFilePage
{
    private readonly FloppyDriveSettings _drive;
    private bool _hasMedia;
    private string _mediaPath;
    private bool _createNew;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="drive">The floppy drive.</param>
    public FloppyDrivePageViewModel(VmHardwareSettings original, FloppyDriveSettings drive)
        : base(original)
    {
        _drive = drive;
        _hasMedia = drive.MediaPath.Length > 0;
        _mediaPath = drive.MediaPath;
    }

    /// <summary>The device identifier: the WMI path of the drive.</summary>
    public string Id => _drive.Id;

    /// <inheritdoc />
    public override string Title => "Floppy";

    /// <inheritdoc />
    public override string Glyph => "\uE74E";

    /// <inheritdoc />
    public override string Summary => ImageMediaRules.Summary(HasMedia, MediaPath, CreateNew);

    /// <inheritdoc />
    public override int SortRank => 35;

    /// <inheritdoc />
    public string BrowseFilter => CreateNew ? FloppyDriveSettings.NewDiskFilter : FloppyImageFormat.DialogFilter;

    /// <inheritdoc />
    public bool CanBrowse => Original.HostIsLocal;

    /// <inheritdoc />
    public bool BrowsesForNewFile => CreateNew;

    /// <inheritdoc />
    public string DefaultExtension => FloppyDriveSettings.Extension;

    /// <summary>True when the drive uses a floppy disk file. False when the drive is empty.</summary>
    public bool HasMedia
    {
        get => _hasMedia;
        set
        {
            if (Edit(ref _hasMedia, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    /// <summary>True when the drive is empty.</summary>
    public bool IsEmpty
    {
        get => !HasMedia;
        set => HasMedia = !value;
    }

    /// <summary>The path of the floppy disk image on the host.</summary>
    public string MediaPath
    {
        get => _mediaPath;
        set => Edit(ref _mediaPath, value ?? string.Empty);
    }

    /// <summary>True to make a new blank 1.44 MB floppy disk file at <see cref="MediaPath"/>. The guest must format the disk.</summary>
    public bool CreateNew
    {
        get => _createNew;
        set => Edit(ref _createNew, value);
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.Floppy = HasMedia
        ? _drive with { MediaPath = MediaPath.Trim(), CreateNew = CreateNew }
        : _drive with { MediaPath = string.Empty, CreateNew = false };

    /// <inheritdoc />
    protected override string? Validate()
    {
        // A new blank disk must be a .vfd file, because Hyper-V makes it. An existing image can have each floppy image format.
        string? error = CreateNew
            ? ImageMediaRules.Validate(HasMedia, MediaPath, FloppyDriveSettings.Extension, "a virtual floppy disk file")
            : ImageMediaRules.Validate(HasMedia, MediaPath, "a floppy disk image", FloppyImageFormat.AllExtensions);
        if (error is not null || !HasMedia || !CreateNew)
        {
            return error;
        }

        // Hyper-V does not overwrite a file. The file in the drive now exists, so a new file must have a different path.
        return string.Equals(MediaPath.Trim(), _drive.MediaPath, StringComparison.OrdinalIgnoreCase)
            ? "The drive uses this file now. Type a different path for the new floppy disk."
            : null;
    }
}

/// <summary>
/// The page of a network adapter: switch connection, MAC address, VLAN, bandwidth and the advanced port features.
/// </summary>
public sealed class NetworkAdapterPageViewModel : DevicePageViewModel
{
    /// <summary>The text in the switch list for an adapter without a connection.</summary>
    public const string NotConnected = "Not connected";

    private readonly NetworkAdapterSettings _adapter;
    private string _name;
    private string _switchName;
    private bool _staticMac;
    private string _macAddress;
    private bool _vlanEnabled;
    private int _vlanId;
    private VlanMode _vlanMode;
    private int _nativeVlanId;
    private string _trunkVlanIds;
    private PrivateVlanMode _privateVlanMode;
    private int _primaryVlanId;
    private int _secondaryVlanId;
    private string _secondaryVlanIds;
    private int _bandwidthWeight;
    private bool _deviceNaming;
    private bool _protectedNetwork;
    private long _minimumMbps;
    private long _maximumMbps;
    private bool _macSpoofing;
    private bool _dhcpGuard;
    private bool _routerGuard;
    private bool _allowTeaming;
    private PortMirroringMode _mirroring;
    private bool _vmq;
    private bool _sriov;

    /// <summary>
    /// Makes the page.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="adapter">The adapter.</param>
    public NetworkAdapterPageViewModel(VmHardwareSettings original, NetworkAdapterSettings adapter)
        : base(original, adapter.Id)
    {
        _adapter = adapter;
        _name = adapter.Name;
        _switchName = adapter.SwitchName.Length == 0 ? NotConnected : adapter.SwitchName;
        _staticMac = adapter.StaticMac;
        _macAddress = MacAddress.Format(adapter.MacAddress);
        _vlanEnabled = adapter.HasVlan;
        _vlanMode = adapter.VlanMode;
        _vlanId = adapter.VlanId > 0 ? adapter.VlanId : 1;
        _nativeVlanId = adapter.NativeVlanId > 0 ? adapter.NativeVlanId : 1;
        _trunkVlanIds = adapter.TrunkVlanIds;
        _privateVlanMode = adapter.PrivateVlanMode;
        _primaryVlanId = adapter.PrimaryVlanId > 0 ? adapter.PrimaryVlanId : 1;
        _secondaryVlanId = adapter.SecondaryVlanId > 0 ? adapter.SecondaryVlanId : 1;
        _secondaryVlanIds = adapter.SecondaryVlanIds;
        _bandwidthWeight = adapter.BandwidthWeight;
        _deviceNaming = adapter.DeviceNaming;
        _protectedNetwork = adapter.ProtectedNetwork;
        _minimumMbps = adapter.MinimumBandwidthMbps;
        _maximumMbps = adapter.MaximumBandwidthMbps;
        _macSpoofing = adapter.MacSpoofing;
        _dhcpGuard = adapter.DhcpGuard;
        _routerGuard = adapter.RouterGuard;
        _allowTeaming = adapter.AllowTeaming;
        _mirroring = adapter.Mirroring;
        _vmq = adapter.VmqEnabled;
        _sriov = adapter.SriovEnabled;

        var switches = new List<string> { NotConnected };
        switches.AddRange(original.AvailableSwitches);
        if (adapter.SwitchName.Length > 0 && !switches.Contains(adapter.SwitchName))
        {
            switches.Add(adapter.SwitchName);
        }

        SwitchChoices = switches;
    }

    /// <summary>The choices for the VLAN mode.</summary>
    public static IReadOnlyList<Choice<VlanMode>> VlanModeChoices { get; } = new[]
    {
        new Choice<VlanMode>(VlanMode.Access, "Access (one VLAN)"),
        new Choice<VlanMode>(VlanMode.Trunk, "Trunk (a list of VLANs)"),
        new Choice<VlanMode>(VlanMode.Private, "Private VLAN"),
    };

    /// <summary>The choices for the private VLAN mode.</summary>
    public static IReadOnlyList<Choice<PrivateVlanMode>> PrivateVlanModeChoices { get; } = new[]
    {
        new Choice<PrivateVlanMode>(PrivateVlanMode.Isolated, "Isolated"),
        new Choice<PrivateVlanMode>(PrivateVlanMode.Community, "Community"),
        new Choice<PrivateVlanMode>(PrivateVlanMode.Promiscuous, "Promiscuous"),
    };

    /// <summary>The choices for port mirroring.</summary>
    public static IReadOnlyList<Choice<PortMirroringMode>> MirroringChoices { get; } = new[]
    {
        new Choice<PortMirroringMode>(PortMirroringMode.None, "None"),
        new Choice<PortMirroringMode>(PortMirroringMode.Destination, "Destination"),
        new Choice<PortMirroringMode>(PortMirroringMode.Source, "Source"),
    };

    /// <inheritdoc />
    public override string Title => _adapter.Legacy && !Name.Contains("legacy", StringComparison.OrdinalIgnoreCase) ? $"{Name} (legacy)" : Name;

    /// <inheritdoc />
    public override string Glyph => "\uE839";

    /// <inheritdoc />
    public override string Summary => IsConnected ? SwitchName : NotConnected;

    /// <inheritdoc />
    public override int SortRank => 40;

    /// <inheritdoc />
    protected override bool HotRemovable => !_adapter.Legacy && Original.Generation == 2;

    /// <summary>The virtual switches, with "Not connected" first.</summary>
    public IReadOnlyList<string> SwitchChoices { get; }

    /// <summary>True for a legacy (emulated) adapter.</summary>
    public bool IsLegacy => _adapter.Legacy;

    /// <summary>The adapter name.</summary>
    public string Name
    {
        get => _name;
        set => Edit(ref _name, value);
    }

    /// <summary>The selected switch, or <see cref="NotConnected"/>.</summary>
    public string SwitchName
    {
        get => _switchName;
        set
        {
            if (Edit(ref _switchName, value ?? NotConnected))
            {
                OnPropertyChanged(nameof(IsConnected));
            }
        }
    }

    /// <summary>True when the adapter connects to a switch.</summary>
    public bool IsConnected => SwitchName != NotConnected;

    /// <summary>True when the MAC address is static.</summary>
    public bool StaticMac
    {
        get => _staticMac;
        set
        {
            if (Edit(ref _staticMac, value))
            {
                OnPropertyChanged(nameof(DynamicMac));
            }
        }
    }

    /// <summary>True when Hyper-V gives the MAC address.</summary>
    public bool DynamicMac
    {
        get => !StaticMac;
        set => StaticMac = !value;
    }

    /// <summary>The MAC address, for example 00-15-5D-01-02-03.</summary>
    public string MacAddressText
    {
        get => _macAddress;
        set => Edit(ref _macAddress, value);
    }

    /// <summary>True when the MAC address can change. Hyper-V needs the virtual machine to be off.</summary>
    public bool CanEditMac => !IsRunning;

    /// <summary>True when VLAN tagging is on.</summary>
    public bool VlanEnabled
    {
        get => _vlanEnabled;
        set => Edit(ref _vlanEnabled, value);
    }

    /// <summary>The access VLAN identifier.</summary>
    public int VlanId
    {
        get => _vlanId;
        set => Edit(ref _vlanId, value);
    }

    /// <summary>The VLAN mode: access, trunk or private.</summary>
    public VlanMode VlanMode
    {
        get => _vlanMode;
        set
        {
            if (Edit(ref _vlanMode, value))
            {
                OnPropertyChanged(nameof(IsAccessMode));
                OnPropertyChanged(nameof(IsTrunkMode));
                OnPropertyChanged(nameof(IsPrivateMode));
            }
        }
    }

    /// <summary>True when the VLAN mode is access.</summary>
    public bool IsAccessMode => VlanMode == VlanMode.Access;

    /// <summary>True when the VLAN mode is trunk.</summary>
    public bool IsTrunkMode => VlanMode == VlanMode.Trunk;

    /// <summary>True when the VLAN mode is private.</summary>
    public bool IsPrivateMode => VlanMode == VlanMode.Private;

    /// <summary>The native VLAN identifier of a trunk port.</summary>
    public int NativeVlanId
    {
        get => _nativeVlanId;
        set => Edit(ref _nativeVlanId, value);
    }

    /// <summary>The allowed VLANs of a trunk port, for example "10,20,30-40".</summary>
    public string TrunkVlanIds
    {
        get => _trunkVlanIds;
        set => Edit(ref _trunkVlanIds, value ?? string.Empty);
    }

    /// <summary>The mode of a port in a private VLAN.</summary>
    public PrivateVlanMode PrivateVlanMode
    {
        get => _privateVlanMode;
        set
        {
            if (Edit(ref _privateVlanMode, value))
            {
                OnPropertyChanged(nameof(IsPromiscuous));
                OnPropertyChanged(nameof(IsNotPromiscuous));
            }
        }
    }

    /// <summary>True when the private VLAN port is promiscuous. Then it has a list of secondary VLANs.</summary>
    public bool IsPromiscuous => PrivateVlanMode == PrivateVlanMode.Promiscuous;

    /// <summary>True when the private VLAN port is isolated or community. Then it has one secondary VLAN.</summary>
    public bool IsNotPromiscuous => !IsPromiscuous;

    /// <summary>The primary VLAN identifier of a private VLAN port.</summary>
    public int PrimaryVlanId
    {
        get => _primaryVlanId;
        set => Edit(ref _primaryVlanId, value);
    }

    /// <summary>The secondary VLAN identifier of an isolated or community port.</summary>
    public int SecondaryVlanId
    {
        get => _secondaryVlanId;
        set => Edit(ref _secondaryVlanId, value);
    }

    /// <summary>The secondary VLANs of a promiscuous port, for example "10,20,30-40".</summary>
    public string SecondaryVlanIds
    {
        get => _secondaryVlanIds;
        set => Edit(ref _secondaryVlanIds, value ?? string.Empty);
    }

    /// <summary>The relative bandwidth weight (0 to 100). Zero means the default flow of the switch.</summary>
    public int BandwidthWeight
    {
        get => _bandwidthWeight;
        set => Edit(ref _bandwidthWeight, value);
    }

    /// <summary>True when the guest sees the name of the adapter (device naming).</summary>
    public bool DeviceNaming
    {
        get => _deviceNaming;
        set => Edit(ref _deviceNaming, value);
    }

    /// <summary>True when a failover cluster moves the virtual machine if the network of this adapter fails.</summary>
    public bool ProtectedNetwork
    {
        get => _protectedNetwork;
        set => Edit(ref _protectedNetwork, value);
    }

    /// <summary>True when the adapter is synthetic. Device naming and the protected network are only for synthetic adapters.</summary>
    public bool IsSynthetic => !_adapter.Legacy;

    /// <summary>The minimum bandwidth in Mbit/s. Zero means no reservation.</summary>
    public long MinimumBandwidthMbps
    {
        get => _minimumMbps;
        set => Edit(ref _minimumMbps, value);
    }

    /// <summary>The maximum bandwidth in Mbit/s. Zero means no limit.</summary>
    public long MaximumBandwidthMbps
    {
        get => _maximumMbps;
        set => Edit(ref _maximumMbps, value);
    }

    /// <summary>True when the guest can change the source MAC address of its packets.</summary>
    public bool MacSpoofing
    {
        get => _macSpoofing;
        set => Edit(ref _macSpoofing, value);
    }

    /// <summary>True to drop DHCP server messages from the guest.</summary>
    public bool DhcpGuard
    {
        get => _dhcpGuard;
        set => Edit(ref _dhcpGuard, value);
    }

    /// <summary>True to drop router advertisements from the guest.</summary>
    public bool RouterGuard
    {
        get => _routerGuard;
        set => Edit(ref _routerGuard, value);
    }

    /// <summary>True to let the guest team this adapter.</summary>
    public bool AllowTeaming
    {
        get => _allowTeaming;
        set => Edit(ref _allowTeaming, value);
    }

    /// <summary>The port mirroring mode.</summary>
    public PortMirroringMode Mirroring
    {
        get => _mirroring;
        set => Edit(ref _mirroring, value);
    }

    /// <summary>True when virtual machine queue (VMQ) is on.</summary>
    public bool VmqEnabled
    {
        get => _vmq;
        set => Edit(ref _vmq, value);
    }

    /// <summary>True when SR-IOV is on.</summary>
    public bool SriovEnabled
    {
        get => _sriov;
        set => Edit(ref _sriov, value);
    }

    /// <inheritdoc />
    public override void Contribute(VmSettingsBuilder builder) => builder.NetworkAdapters.Add(_adapter with
    {
        Name = Name.Trim(),
        SwitchName = IsConnected ? SwitchName : string.Empty,
        StaticMac = StaticMac,
        MacAddress = StaticMac ? MacAddress.Normalize(MacAddressText) : _adapter.MacAddress,
        VlanMode = VlanEnabled ? VlanMode : VlanMode.Access,
        VlanId = VlanEnabled && IsAccessMode ? VlanId : 0,
        NativeVlanId = VlanEnabled && IsTrunkMode ? NativeVlanId : 0,
        TrunkVlanIds = VlanEnabled && IsTrunkMode ? VlanIdList.Normalize(TrunkVlanIds) : string.Empty,
        PrivateVlanMode = VlanEnabled && IsPrivateMode ? PrivateVlanMode : PrivateVlanMode.Isolated,
        PrimaryVlanId = VlanEnabled && IsPrivateMode ? PrimaryVlanId : 0,
        SecondaryVlanId = VlanEnabled && IsPrivateMode && !IsPromiscuous ? SecondaryVlanId : 0,
        SecondaryVlanIds = VlanEnabled && IsPrivateMode && IsPromiscuous ? VlanIdList.Normalize(SecondaryVlanIds) : string.Empty,
        BandwidthWeight = BandwidthWeight,
        DeviceNaming = IsSynthetic && DeviceNaming,
        ProtectedNetwork = !IsSynthetic || ProtectedNetwork,
        MinimumBandwidthMbps = MinimumBandwidthMbps,
        MaximumBandwidthMbps = MaximumBandwidthMbps,
        MacSpoofing = MacSpoofing,
        DhcpGuard = DhcpGuard,
        RouterGuard = RouterGuard,
        AllowTeaming = AllowTeaming,
        Mirroring = Mirroring,
        VmqEnabled = VmqEnabled,
        SriovEnabled = SriovEnabled,
    });

    /// <inheritdoc />
    protected override string? Validate()
    {
        if (Name.Trim().Length == 0)
        {
            return "Type a name for the network adapter.";
        }

        if (StaticMac && !MacAddress.IsValid(MacAddressText))
        {
            return "Type a MAC address with 12 hexadecimal digits, for example 00-15-5D-01-02-03. It cannot be a multicast address.";
        }

        if (VlanEnabled && ValidateVlan() is { } vlan)
        {
            return vlan;
        }

        if (SettingsFieldRules.ValidateBandwidthWeight(BandwidthWeight) is { } weight)
        {
            return weight;
        }

        if (MinimumBandwidthMbps < 0 || MaximumBandwidthMbps < 0)
        {
            return "The bandwidth cannot be less than zero.";
        }

        return MaximumBandwidthMbps > 0 && MinimumBandwidthMbps > MaximumBandwidthMbps
            ? "The minimum bandwidth cannot be more than the maximum bandwidth."
            : null;
    }

    /// <summary>
    /// Checks the VLAN values of the selected mode. A legacy adapter supports only access mode.
    /// </summary>
    /// <returns>The first error, or null when the values are correct.</returns>
    private string? ValidateVlan()
    {
        if (IsLegacy && !IsAccessMode)
        {
            return "A legacy network adapter supports only access mode.";
        }

        return VlanMode switch
        {
            VlanMode.Trunk => SettingsFieldRules.ValidateVlanId(NativeVlanId, "The native VLAN identifier")
                ?? VlanIdList.TryParse(TrunkVlanIds, out _),
            VlanMode.Private => SettingsFieldRules.ValidateVlanId(PrimaryVlanId, "The primary VLAN identifier")
                ?? (IsPromiscuous
                    ? VlanIdList.TryParse(SecondaryVlanIds, out ushort[] ids) ?? (ids.Length == 0 ? "Type one or more secondary VLAN identifiers." : null)
                    : SettingsFieldRules.ValidateVlanId(SecondaryVlanId, "The secondary VLAN identifier")),
            _ => SettingsFieldRules.ValidateVlanId(VlanId, "The VLAN identifier"),
        };
    }
}
