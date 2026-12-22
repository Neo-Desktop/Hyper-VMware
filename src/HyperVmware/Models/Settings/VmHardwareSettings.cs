using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Models.Settings;

/// <summary>
/// All the settings of one virtual machine that the settings dialog can show and change.
/// The settings services make this record. The dialog makes a changed copy and gives both copies back to the service.
/// </summary>
public sealed record VmHardwareSettings
{
    /// <summary>The Hyper-V identifier of the virtual machine (a GUID).</summary>
    public required string VmId { get; init; }

    /// <summary>The power state when the settings were read.</summary>
    public VmState State { get; init; }

    /// <summary>The generation (1 or 2).</summary>
    public int Generation { get; init; }

    /// <summary>The Windows version and the processors of the host.</summary>
    public HostPlatform Platform { get; init; } = HostPlatform.Unknown;

    /// <summary>The largest processor count and memory for the generation on the host.</summary>
    public VmLimits Limits => VmLimits.For(Generation, Platform.Build);

    /// <summary>
    /// The name of the snapshot that the settings are from. Null for the current settings of the virtual machine.
    /// The settings of a snapshot are read-only.
    /// </summary>
    public string? SnapshotName { get; init; }

    /// <summary>True when the settings are from a snapshot, so that they are read-only.</summary>
    public bool IsSnapshot => SnapshotName is not null;

    /// <summary>The configuration version, for example "11.0".</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>The folder that holds the configuration files.</summary>
    public string ConfigurationPath { get; init; } = string.Empty;

    /// <summary>The default folder for new virtual hard disks on the host.</summary>
    public string DefaultDiskFolder { get; init; } = string.Empty;

    /// <summary>The names of the virtual switches on the host.</summary>
    public IReadOnlyList<string> AvailableSwitches { get; init; } = Array.Empty<string>();

    /// <summary>The name, notes and file locations.</summary>
    public required GeneralSettings General { get; init; }

    /// <summary>The automatic start and stop actions.</summary>
    public required AutomaticActionSettings AutomaticActions { get; init; }

    /// <summary>The checkpoint settings.</summary>
    public required CheckpointSettings Checkpoints { get; init; }

    /// <summary>The firmware settings: boot order and secure boot.</summary>
    public required FirmwareSettings Firmware { get; init; }

    /// <summary>The security settings: key protector, TPM, encryption and shielding. See SecuritySettings.cs.</summary>
    public required SecuritySettings Security { get; init; }

    /// <summary>The virtual processor settings.</summary>
    public required ProcessorSettings Processor { get; init; }

    /// <summary>The memory settings.</summary>
    public required MemorySettings Memory { get; init; }

    /// <summary>The integration services, in a fixed order.</summary>
    public IReadOnlyList<IntegrationServiceSetting> IntegrationServices { get; init; } = Array.Empty<IntegrationServiceSetting>();

    /// <summary>The IDE and SCSI controllers.</summary>
    public IReadOnlyList<StorageControllerSettings> Controllers { get; init; } = Array.Empty<StorageControllerSettings>();

    /// <summary>The hard disk drives and DVD drives on all controllers.</summary>
    public IReadOnlyList<DriveSettings> Drives { get; init; } = Array.Empty<DriveSettings>();

    /// <summary>The floppy drive. Only a generation 1 virtual machine has one. Null for generation 2.</summary>
    public FloppyDriveSettings? Floppy { get; init; }

    /// <summary>The network adapters.</summary>
    public IReadOnlyList<NetworkAdapterSettings> NetworkAdapters { get; init; } = Array.Empty<NetworkAdapterSettings>();

    /// <summary>The serial (COM) ports.</summary>
    public IReadOnlyList<ComPortSettings> ComPorts { get; init; } = Array.Empty<ComPortSettings>();

    /// <summary>The memory-mapped I/O settings. GPU partitions and assigned devices need more MMIO space. See PassthroughSettings.cs.</summary>
    public MmioSettings Mmio { get; init; } = MmioSettings.Default;

    /// <summary>The GPU partition adapters (GPU-P).</summary>
    public IReadOnlyList<GpuPartitionSettings> GpuPartitions { get; init; } = Array.Empty<GpuPartitionSettings>();

    /// <summary>The host PCI Express devices that are assigned to the virtual machine (Discrete Device Assignment).</summary>
    public IReadOnlyList<AssignedDeviceSettings> AssignedDevices { get; init; } = Array.Empty<AssignedDeviceSettings>();

    /// <summary>The virtual Fibre Channel adapters.</summary>
    public IReadOnlyList<FibreChannelAdapterSettings> FibreChannelAdapters { get; init; } = Array.Empty<FibreChannelAdapterSettings>();

    /// <summary>The virtual SANs and the world wide name range of the host.</summary>
    public HostFibreChannel HostFibreChannel { get; init; } = HostFibreChannel.None;

    /// <summary>The GPUs of the host that Hyper-V can partition. Empty when the host has none or does not support GPU-P.</summary>
    public IReadOnlyList<HostGpu> AvailableGpus { get; init; } = Array.Empty<HostGpu>();

    /// <summary>The PCI Express devices that are dismounted from the host, so that they can be assigned. Empty when there are none.</summary>
    public IReadOnlyList<HostPciDevice> AvailablePciDevices { get; init; } = Array.Empty<HostPciDevice>();

    /// <summary>The virtual NUMA topology that matches the hardware of the host. Null when the host does not give it.</summary>
    public NumaTopology? HostNuma { get; init; }

    /// <summary>The offline physical disks of the host that the virtual machine can use as pass-through disks.</summary>
    public IReadOnlyList<HostPhysicalDisk> AvailablePhysicalDisks { get; init; } = Array.Empty<HostPhysicalDisk>();

    /// <summary>True when the host can add a key storage drive to a generation 1 virtual machine.</summary>
    public bool KeyStorageSupported { get; init; }

    /// <summary>The synthetic display (video resolution). Null when the virtual machine has no synthetic display controller.</summary>
    public VideoSettings? Video { get; init; }

    /// <summary>The battery pass-through. Null when the host does not support a virtual battery.</summary>
    public BatterySettings? Battery { get; init; }

    /// <summary>
    /// The AutoProtect settings. Hyper-V does not keep them: <c>AutoProtectSettingsService</c> reads and writes them
    /// on this computer, and the host settings services ignore them.
    /// </summary>
    public AutoProtectSettings AutoProtect { get; init; } = AutoProtectSettings.Off;

    /// <summary>
    /// The snapshot action at power off. Hyper-V does not keep it: <c>PowerOffSettingsService</c> reads and writes it
    /// on this computer, and the host settings services ignore it.
    /// </summary>
    public PowerOffSettings PowerOff { get; init; } = PowerOffSettings.Default;
}

/// <summary>
/// The limits of the virtual NUMA topology of a virtual machine.
/// </summary>
/// <param name="ProcessorsPerNode">The most virtual processors in one virtual NUMA node.</param>
/// <param name="NodesPerSocket">The most virtual NUMA nodes in one virtual socket.</param>
/// <param name="MemoryPerNodeMB">The most memory in one virtual NUMA node, in megabytes.</param>
public sealed record NumaTopology(int ProcessorsPerNode, int NodesPerSocket, long MemoryPerNodeMB);

/// <summary>
/// The screen resolution of the synthetic display controller. Hyper-V accepts a change only while the virtual machine is off.
/// </summary>
/// <param name="Id">The WMI path of the display controller settings.</param>
/// <param name="Mode">How Hyper-V selects the resolutions.</param>
/// <param name="Width">The horizontal resolution in pixels.</param>
/// <param name="Height">The vertical resolution in pixels.</param>
public sealed record VideoSettings(string Id, VideoResolutionMode Mode, int Width, int Height);

/// <summary>
/// The virtual battery. With it, the guest sees the battery of the host, for example on a laptop.
/// Hyper-V accepts a change only while the virtual machine is off.
/// </summary>
/// <param name="Id">The WMI path of the battery settings. Null when the virtual machine has no battery.</param>
/// <param name="Enabled">True when the virtual machine has a battery.</param>
public sealed record BatterySettings(string? Id, bool Enabled);

/// <summary>
/// Gives identifiers for devices. A device that exists has the WMI path of its settings as identifier.
/// A device that the user adds in the dialog has a temporary identifier that starts with "new:".
/// </summary>
public static class DeviceIds
{
    private const string NewPrefix = "new:";

    /// <summary>
    /// Makes a temporary identifier for a new device.
    /// </summary>
    /// <returns>A new identifier that starts with "new:".</returns>
    public static string NewId() => NewPrefix + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Tells if an identifier is a temporary identifier of a new device.
    /// </summary>
    /// <param name="id">The device identifier.</param>
    /// <returns>True when the device does not exist on the host yet.</returns>
    public static bool IsNew(string? id) => id is not null && id.StartsWith(NewPrefix, StringComparison.Ordinal);
}

/// <summary>
/// The name, the notes and the file locations of a virtual machine.
/// </summary>
/// <param name="Name">The display name.</param>
/// <param name="Notes">The notes text.</param>
/// <param name="SmartPagingPath">The folder for the smart paging file.</param>
public sealed record GeneralSettings(string Name, string Notes, string SmartPagingPath);

/// <summary>
/// The actions that Hyper-V does when the host starts or stops.
/// </summary>
/// <param name="StartAction">The action when the host starts.</param>
/// <param name="StartDelaySeconds">The delay before the automatic start, in seconds.</param>
/// <param name="StopAction">The action when the host stops.</param>
public sealed record AutomaticActionSettings(StartupAction StartAction, int StartDelaySeconds, StopAction StopAction);

/// <summary>
/// The checkpoint settings of a virtual machine.
/// </summary>
/// <param name="Type">The checkpoint type.</param>
/// <param name="AutomaticCheckpoints">True when Hyper-V makes a checkpoint each time the virtual machine starts. Null when the host does not support it.</param>
/// <param name="CheckpointPath">The folder for checkpoint files.</param>
public sealed record CheckpointSettings(CheckpointType Type, bool? AutomaticCheckpoints, string CheckpointPath);

/// <summary>
/// One entry in the boot order.
/// </summary>
/// <param name="Id">For generation 1, the BIOS device number. For generation 2, the WMI path of the boot source.</param>
/// <param name="Description">The text to show, for example "CD" or "EFI SCSI Device".</param>
public sealed record BootEntry(string Id, string Description);

/// <summary>
/// The firmware settings of a virtual machine.
/// </summary>
/// <param name="BootOrder">The boot devices, first device first.</param>
/// <param name="SecureBoot">True when secure boot is on. Generation 2 only.</param>
/// <param name="SecureBootTemplateId">The secure boot template GUID. Generation 2 only.</param>
/// <param name="NumLock">True when Num Lock is on at start. Generation 1 only.</param>
public sealed record FirmwareSettings(IReadOnlyList<BootEntry> BootOrder, bool SecureBoot, string SecureBootTemplateId, bool NumLock)
{
    /// <summary>
    /// Compares two firmware settings. The boot order is compared item by item.
    /// </summary>
    /// <param name="other">The other settings.</param>
    /// <returns>True when all the values are the same.</returns>
    public bool Equals(FirmwareSettings? other) =>
        other is not null
        && SecureBoot == other.SecureBoot
        && NumLock == other.NumLock
        && string.Equals(SecureBootTemplateId, other.SecureBootTemplateId, StringComparison.OrdinalIgnoreCase)
        && BootOrder.SequenceEqual(other.BootOrder);

    /// <summary>
    /// Gives a hash code that agrees with <see cref="Equals(FirmwareSettings?)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(SecureBoot, NumLock, BootOrder.Count);
}

/// <summary>
/// The virtual processor settings.
/// </summary>
/// <param name="Count">The number of virtual processors.</param>
/// <param name="ReservePercent">The percent of the host resources that is kept for the virtual machine (0 to 100).</param>
/// <param name="LimitPercent">The maximum percent of the host resources that the virtual machine can use (0 to 100).</param>
/// <param name="Weight">The relative weight (1 to 10000). The default is 100.</param>
/// <param name="CompatibilityForMigration">True to limit the processor features, so that live migration to a different processor is possible.</param>
/// <param name="NestedVirtualization">True to expose the virtualization extensions to the guest.</param>
/// <param name="ThreadsPerCore">The hardware threads per core. Zero means the host value.</param>
/// <param name="HostResourceProtection">True to turn on host resource protection.</param>
public sealed record ProcessorSettings(
    int Count,
    double ReservePercent,
    double LimitPercent,
    int Weight,
    bool CompatibilityForMigration,
    bool NestedVirtualization,
    int ThreadsPerCore,
    bool HostResourceProtection)
{
    /// <summary>
    /// True to limit the processor functions, so that an older operating system such as Windows NT 4.0 can run
    /// (Hyper-V LimitCPUID).
    /// </summary>
    public bool CompatibilityForOlderOperatingSystems { get; init; }

    /// <summary>The most virtual processors in one virtual NUMA node. Zero when the host does not give the value.</summary>
    public int NumaProcessorsPerNode { get; init; }

    /// <summary>The most virtual NUMA nodes in one virtual socket. Zero when the host does not give the value.</summary>
    public int NumaNodesPerSocket { get; init; }
}

/// <summary>
/// The memory settings. All sizes are in megabytes.
/// </summary>
/// <param name="StartupMB">The startup memory.</param>
/// <param name="DynamicMemory">True when dynamic memory is on.</param>
/// <param name="MinimumMB">The minimum memory for dynamic memory.</param>
/// <param name="MaximumMB">The maximum memory for dynamic memory.</param>
/// <param name="BufferPercent">The memory buffer for dynamic memory, in percent.</param>
/// <param name="Weight">The memory weight (0 to 10000). The default is 5000.</param>
public sealed record MemorySettings(long StartupMB, bool DynamicMemory, long MinimumMB, long MaximumMB, int BufferPercent, int Weight)
{
    /// <summary>The most memory in one virtual NUMA node, in megabytes. Zero when the host does not give the value.</summary>
    public long NumaMemoryPerNodeMB { get; init; }
}

/// <summary>
/// One integration service and its state.
/// </summary>
/// <param name="Id">The WMI path of the setting.</param>
/// <param name="Kind">The service.</param>
/// <param name="Enabled">True when the service is on.</param>
public sealed record IntegrationServiceSetting(string Id, IntegrationServiceKind Kind, bool Enabled);

/// <summary>
/// An IDE or SCSI controller.
/// </summary>
/// <param name="Id">The WMI path of the controller settings, or a temporary identifier for a new controller.</param>
/// <param name="Kind">The controller type.</param>
/// <param name="Number">The controller number for the type, from zero.</param>
public sealed record StorageControllerSettings(string Id, ControllerKind Kind, int Number)
{
    /// <summary>The number of drive locations on the controller.</summary>
    public int SlotCount => Kind == ControllerKind.Ide ? 2 : 64;

    /// <summary>The short name, for example "SCSI 0" or "IDE 1".</summary>
    public string DisplayName => $"{(Kind == ControllerKind.Ide ? "IDE" : "SCSI")} {Number}";
}

/// <summary>
/// A drive on a storage controller: a hard disk, a DVD drive, a physical (pass-through) disk or the key storage drive.
/// </summary>
/// <param name="Id">The WMI path of the drive settings, or a temporary identifier for a new drive.</param>
/// <param name="Kind">The drive type.</param>
/// <param name="ControllerId">The identifier of the controller of the drive.</param>
/// <param name="Location">The location on the controller, from zero.</param>
/// <param name="MediaId">The WMI path of the media settings (disk or ISO). Null when there is no media.</param>
/// <param name="MediaPath">
/// The path of the VHD, VHDX, VHD Set or ISO file on the host. Empty when there is no media.
/// For a physical disk, the WMI path of the host disk (Msvm_DiskDrive). Empty for the key storage drive.
/// </param>
public sealed record DriveSettings(string Id, DriveKind Kind, string ControllerId, int Location, string? MediaId, string MediaPath)
{
    /// <summary>The virtual size of the disk in bytes. Zero when not known or for a DVD drive.</summary>
    public long CapacityBytes { get; init; }

    /// <summary>The size in bytes for a new virtual disk file. Zero means: use the file in <see cref="MediaPath"/>.</summary>
    public long NewDiskBytes { get; init; }

    /// <summary>True to make a new disk file that grows as necessary. False to make a fixed-size file.</summary>
    public bool NewDiskDynamic { get; init; } = true;

    /// <summary>The new virtual size in bytes, to expand the disk. Zero means no change.</summary>
    public long ExpandToBytes { get; init; }

    /// <summary>The minimum (reserved) IOPS of Storage QoS, in normalized 8 KB operations. Zero means no reservation.</summary>
    public long MinimumIops { get; init; }

    /// <summary>The maximum IOPS of Storage QoS, in normalized 8 KB operations. Zero means no limit.</summary>
    public long MaximumIops { get; init; }

    /// <summary>
    /// True when the disk is shared with other virtual machines: Hyper-V gives the guest SCSI persistent reservations.
    /// Guest clusters use shared disks. Only a VHDX or VHD Set file on a SCSI controller can be shared.
    /// </summary>
    public bool SharedDisk { get; init; }
}

/// <summary>
/// A physical disk of the host that a virtual machine can use as a pass-through disk.
/// Hyper-V shows a host disk only when the disk is offline on the host.
/// </summary>
/// <param name="Path">The WMI path of the Msvm_DiskDrive object.</param>
/// <param name="Number">The disk number on the host, as Disk Management shows it.</param>
/// <param name="Name">The description of the disk that Hyper-V gives. Empty when not known.</param>
public sealed record HostPhysicalDisk(string Path, int Number, string Name)
{
    /// <summary>
    /// The text to show, for example "Disk 2 2.00 TB Bus 0 Lun 1 Target 0". The text starts with the disk number.
    /// A disk with a negative number is a disk that the host does not list now. Its text is the name only.
    /// </summary>
    public string DisplayName => Name.Length == 0
        ? $"Disk {Number}"
        : Number < 0 || Name.StartsWith($"Disk {Number}", StringComparison.OrdinalIgnoreCase) ? Name : $"Disk {Number}: {Name}";
}

/// <summary>
/// The floppy drive of a generation 1 virtual machine. Hyper-V gives each generation 1 virtual machine one floppy
/// drive. The drive cannot be added or removed, but its virtual floppy disk (.vfd file) can change while the virtual machine runs.
/// </summary>
/// <param name="Id">The WMI path of the drive settings.</param>
/// <param name="MediaId">The WMI path of the media settings. Null when the drive is empty.</param>
/// <param name="MediaPath">The path of the .vfd file on the host. Empty when the drive is empty.</param>
public sealed record FloppyDriveSettings(string Id, string? MediaId, string MediaPath)
{
    /// <summary>The file name extension of a virtual floppy disk.</summary>
    public const string Extension = ".vfd";

    /// <summary>The file dialog filter for a new blank virtual floppy disk.</summary>
    public const string NewDiskFilter = "Virtual floppy disks (*.vfd)|*.vfd|All files (*.*)|*.*";

    /// <summary>The size of a virtual floppy disk that Hyper-V makes: a 1.44 MB, 3.5 inch disk.</summary>
    public const long DiskBytes = 1_474_560;

    /// <summary>True to make a new blank virtual floppy disk file at <see cref="MediaPath"/> before Hyper-V inserts it.</summary>
    public bool CreateNew { get; init; }
}

/// <summary>
/// A network adapter and the settings of its switch port.
/// </summary>
/// <param name="Id">The WMI path of the adapter settings, or a temporary identifier for a new adapter.</param>
/// <param name="ConnectionId">The WMI path of the switch connection settings. Null when there is no connection object.</param>
/// <param name="Name">The adapter name.</param>
/// <param name="Legacy">True for a legacy (emulated) adapter.</param>
/// <param name="SwitchName">The name of the connected virtual switch. Empty when not connected.</param>
public sealed record NetworkAdapterSettings(string Id, string? ConnectionId, string Name, bool Legacy, string SwitchName)
{
    /// <summary>True when the MAC address is static.</summary>
    public bool StaticMac { get; init; }

    /// <summary>The MAC address as 12 hexadecimal digits. Empty when Hyper-V has not given one yet.</summary>
    public string MacAddress { get; init; } = string.Empty;

    /// <summary>The VLAN mode. In access mode, a <see cref="VlanId"/> of zero means that VLAN tagging is off.</summary>
    public VlanMode VlanMode { get; init; } = VlanMode.Access;

    /// <summary>The access VLAN identifier. Zero when VLAN tagging is off.</summary>
    public int VlanId { get; init; }

    /// <summary>The native VLAN identifier of a trunk port. Untagged frames go to this VLAN.</summary>
    public int NativeVlanId { get; init; }

    /// <summary>The allowed VLANs of a trunk port, in the normal text form of <see cref="SettingsRules.VlanIdList"/>, for example "10,20,30-40".</summary>
    public string TrunkVlanIds { get; init; } = string.Empty;

    /// <summary>The mode of a port in a private VLAN.</summary>
    public PrivateVlanMode PrivateVlanMode { get; init; } = PrivateVlanMode.Isolated;

    /// <summary>The primary VLAN identifier of a private VLAN port.</summary>
    public int PrimaryVlanId { get; init; }

    /// <summary>The secondary VLAN identifier of an isolated or community port.</summary>
    public int SecondaryVlanId { get; init; }

    /// <summary>The secondary VLANs of a promiscuous port, in the normal text form of <see cref="SettingsRules.VlanIdList"/>.</summary>
    public string SecondaryVlanIds { get; init; } = string.Empty;

    /// <summary>
    /// True when the switch port needs a VLAN feature object: access mode with a VLAN identifier, trunk mode or private mode.
    /// </summary>
    public bool HasVlan => VlanMode != VlanMode.Access || VlanId > 0;

    /// <summary>The minimum bandwidth in Mbit/s. Zero when there is no reservation.</summary>
    public long MinimumBandwidthMbps { get; init; }

    /// <summary>The maximum bandwidth in Mbit/s. Zero when there is no limit.</summary>
    public long MaximumBandwidthMbps { get; init; }

    /// <summary>The relative bandwidth weight (0 to 100). It applies only on a switch in weight mode. Zero means the default flow.</summary>
    public int BandwidthWeight { get; init; }

    /// <summary>True when the guest sees the adapter name (device naming). Synthetic adapters only.</summary>
    public bool DeviceNaming { get; init; }

    /// <summary>True when a failover cluster moves the virtual machine when the network of this adapter fails (protected network). Synthetic adapters only.</summary>
    public bool ProtectedNetwork { get; init; } = true;

    /// <summary>True when the guest can change the MAC address of its packets.</summary>
    public bool MacSpoofing { get; init; }

    /// <summary>True when DHCP messages from unauthorized DHCP servers in the guest are dropped.</summary>
    public bool DhcpGuard { get; init; }

    /// <summary>True when router advertisements from the guest are dropped.</summary>
    public bool RouterGuard { get; init; }

    /// <summary>True when the guest can team this adapter with other adapters.</summary>
    public bool AllowTeaming { get; init; }

    /// <summary>The port mirroring mode.</summary>
    public PortMirroringMode Mirroring { get; init; }

    /// <summary>True when virtual machine queue (VMQ) is on.</summary>
    public bool VmqEnabled { get; init; } = true;

    /// <summary>True when single-root I/O virtualization (SR-IOV) is on.</summary>
    public bool SriovEnabled { get; init; }
}

/// <summary>
/// A serial (COM) port.
/// </summary>
/// <param name="Id">The WMI path of the port settings.</param>
/// <param name="Number">The port number (1 or 2).</param>
/// <param name="PipePath">The named pipe path, for example \\.\pipe\com1. Empty when not connected.</param>
public sealed record ComPortSettings(string Id, int Number, string PipePath);
