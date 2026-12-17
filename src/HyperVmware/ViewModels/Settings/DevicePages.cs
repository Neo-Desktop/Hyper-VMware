using HyperVmware.Models.Settings;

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
public abstract class DrivePageViewModel : DevicePageViewModel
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
    /// <param name="freeNodes">Gives the free locations that this drive can move to. Only new drives can move.</param>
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

    /// <summary>The location of the drive.</summary>
    public DeviceNode Node
    {
        get => _node;
        set
        {
            if (value is not null && Edit(ref _node, value))
            {
                OnPropertyChanged(nameof(NodeChoices));
            }
        }
    }

    /// <summary>The locations that the user can select: the current location and the free locations.</summary>
    public IReadOnlyList<DeviceNode> NodeChoices => new[] { Node }.Concat(_freeNodes(this)).ToList();

    /// <summary>True when the user can change the location. Only a new drive can move.</summary>
    public bool CanEditNode => IsNew;

    /// <summary>The path of the media file (VHD, VHDX or ISO) on the host. Empty when there is no media.</summary>
    public string MediaPath
    {
        get => _mediaPath;
        set => Edit(ref _mediaPath, value ?? string.Empty);
    }

    /// <summary>The file name of the media, or an empty text.</summary>
    protected string MediaName => MediaPath.Length == 0 ? string.Empty : MediaPath[(MediaPath.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];

    /// <summary>True when the host is this computer. Then the dialog can show a file dialog.</summary>
    public bool CanBrowse => Original.HostIsLocal && IsEditable;

    /// <summary>The filter text for the file dialog.</summary>
    public abstract string BrowseFilter { get; }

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
    public const double MaximumVhdxGB = 64 * 1024;

    /// <summary>The largest size of a VHD file in gigabytes.</summary>
    public const double MaximumVhdGB = 2040;

    private const double BytesPerGB = 1024.0 * 1024 * 1024;

    private bool _createNew;
    private double _newSizeGB;
    private bool _newDynamic;
    private double _expandToGB;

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
    public override string BrowseFilter => "Virtual hard disks (*.vhdx;*.vhd)|*.vhdx;*.vhd|All files (*.*)|*.*";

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

    /// <inheritdoc />
    protected override DriveSettings Build() => base.Build() with
    {
        NewDiskBytes = CreateNew ? (long)Math.Round(NewSizeGB * BytesPerGB) : 0,
        NewDiskDynamic = NewDynamic,
        ExpandToBytes = CanExpand && ExpandToGB > 0 ? (long)Math.Round(ExpandToGB * BytesPerGB) : 0,
    };

    /// <inheritdoc />
    protected override string? Validate()
    {
        string path = MediaPath.Trim();
        bool vhd = path.EndsWith(".vhd", StringComparison.OrdinalIgnoreCase);
        if (IsNew && path.Length == 0)
        {
            return CreateNew ? "Type the path of the new virtual disk file." : "Select a virtual disk file.";
        }

        if (path.Length > 0 && !vhd && !path.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase))
        {
            return "The virtual disk file must have the extension .vhdx or .vhd.";
        }

        if (CreateNew)
        {
            return Range(NewSizeGB, 1, vhd ? MaximumVhdGB : MaximumVhdxGB, "The disk size (GB)");
        }

        if (ExpandToGB > 0 && CanExpand)
        {
            double current = Drive.CapacityBytes / BytesPerGB;
            return ExpandToGB <= current
                ? $"The new size must be more than the current size ({current:0.##} GB)."
                : Range(ExpandToGB, 1, vhd ? MaximumVhdGB : MaximumVhdxGB, "The new size (GB)");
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
    public override string Summary => HasMedia && MediaName.Length > 0 ? $"Using file {MediaName}" : "Empty";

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
    protected override string? Validate()
    {
        if (!HasMedia)
        {
            return null;
        }

        string path = MediaPath.Trim();
        if (path.Length == 0)
        {
            return "Select an ISO image file, or select \"Empty\".";
        }

        return path.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ? null : "The disc image must have the extension .iso.";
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
        _vlanEnabled = adapter.VlanId > 0;
        _vlanId = adapter.VlanId > 0 ? adapter.VlanId : 1;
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

    /// <summary>The choices for port mirroring.</summary>
    public static IReadOnlyList<Choice<PortMirroringMode>> MirroringChoices { get; } = new[]
    {
        new Choice<PortMirroringMode>(PortMirroringMode.None, "None"),
        new Choice<PortMirroringMode>(PortMirroringMode.Destination, "Destination"),
        new Choice<PortMirroringMode>(PortMirroringMode.Source, "Source"),
    };

    /// <inheritdoc />
    public override string Title => _adapter.Legacy ? $"{Name} (legacy)" : Name;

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
        VlanId = VlanEnabled ? VlanId : 0,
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

        if (VlanEnabled && Range(VlanId, 1, 4094, "The VLAN identifier") is { } vlan)
        {
            return vlan;
        }

        if (MinimumBandwidthMbps < 0 || MaximumBandwidthMbps < 0)
        {
            return "The bandwidth cannot be less than zero.";
        }

        return MaximumBandwidthMbps > 0 && MinimumBandwidthMbps > MaximumBandwidthMbps
            ? "The minimum bandwidth cannot be more than the maximum bandwidth."
            : null;
    }
}
