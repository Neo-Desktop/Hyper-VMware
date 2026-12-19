namespace HyperVmware.Models.Settings;

/// <summary>
/// The action that Hyper-V does for a virtual machine when the host starts.
/// The values are the same as Msvm_VirtualSystemSettingData.AutomaticStartupAction.
/// </summary>
public enum StartupAction : ushort
{
    /// <summary>Do nothing.</summary>
    None = 2,

    /// <summary>Start the virtual machine if it was on when the host stopped.</summary>
    RestartIfPreviouslyRunning = 3,

    /// <summary>Always start the virtual machine.</summary>
    AlwaysStart = 4,
}

/// <summary>
/// The action that Hyper-V does for a virtual machine when the host shuts down.
/// The values are the same as Msvm_VirtualSystemSettingData.AutomaticShutdownAction.
/// </summary>
public enum StopAction : ushort
{
    /// <summary>Turn off the virtual machine.</summary>
    TurnOff = 2,

    /// <summary>Save the state of the virtual machine.</summary>
    Save = 3,

    /// <summary>Shut down the guest operating system.</summary>
    ShutDown = 4,
}

/// <summary>
/// The type of checkpoint (snapshot) that Hyper-V makes.
/// The values are the same as Msvm_VirtualSystemSettingData.UserSnapshotType.
/// </summary>
public enum CheckpointType : ushort
{
    /// <summary>Checkpoints are disabled.</summary>
    Disabled = 2,

    /// <summary>Production checkpoints. If not possible, standard checkpoints.</summary>
    Production = 3,

    /// <summary>Production checkpoints only.</summary>
    ProductionOnly = 4,

    /// <summary>Standard checkpoints (with memory state).</summary>
    Standard = 5,
}

/// <summary>
/// A guest service that Hyper-V supplies. These are the Hyper-V integration services.
/// </summary>
public enum IntegrationServiceKind
{
    /// <summary>Operating system shutdown.</summary>
    Shutdown,

    /// <summary>Time synchronization.</summary>
    TimeSync,

    /// <summary>Data exchange (key-value pairs).</summary>
    DataExchange,

    /// <summary>Heartbeat.</summary>
    Heartbeat,

    /// <summary>Backup (volume shadow copy).</summary>
    Backup,

    /// <summary>Guest services (file copy).</summary>
    GuestServices,
}

/// <summary>
/// The type of a storage controller.
/// </summary>
public enum ControllerKind
{
    /// <summary>An IDE controller. Only generation 1 virtual machines have IDE controllers.</summary>
    Ide,

    /// <summary>A synthetic SCSI controller.</summary>
    Scsi,
}

/// <summary>
/// The type of a drive on a storage controller.
/// </summary>
public enum DriveKind
{
    /// <summary>A hard disk drive with a VHD or VHDX file.</summary>
    HardDisk,

    /// <summary>A DVD drive with an optional ISO file.</summary>
    Dvd,

    /// <summary>A physical disk of the host (a pass-through disk). The disk must be offline on the host.</summary>
    PhysicalDisk,

    /// <summary>
    /// The key storage drive of a generation 1 virtual machine. The guest keeps the BitLocker keys on this drive,
    /// because a generation 1 virtual machine has no virtual TPM.
    /// </summary>
    KeyStorage,
}

/// <summary>
/// The port mirroring mode of a network adapter.
/// The values are the same as Msvm_EthernetSwitchPortSecuritySettingData.MonitorMode.
/// </summary>
public enum PortMirroringMode : byte
{
    /// <summary>No mirroring.</summary>
    None = 0,

    /// <summary>The adapter receives the mirrored traffic.</summary>
    Destination = 1,

    /// <summary>The traffic of the adapter is mirrored.</summary>
    Source = 2,
}

/// <summary>
/// The kind of a device that the user can add to a virtual machine.
/// </summary>
public enum AddableDevice
{
    /// <summary>A hard disk with a new virtual disk file.</summary>
    NewHardDisk,

    /// <summary>A hard disk with a virtual disk file that exists.</summary>
    ExistingHardDisk,

    /// <summary>A DVD drive.</summary>
    DvdDrive,

    /// <summary>A network adapter.</summary>
    NetworkAdapter,

    /// <summary>A legacy (emulated) network adapter. Only generation 1 virtual machines have it. It can start the guest from the network (PXE).</summary>
    LegacyNetworkAdapter,

    /// <summary>A physical disk of the host (a pass-through disk).</summary>
    PhysicalDisk,

    /// <summary>The key storage drive of a generation 1 virtual machine.</summary>
    KeyStorageDrive,

    /// <summary>A SCSI controller.</summary>
    ScsiController,

    /// <summary>A GPU partition adapter (GPU-P): a part of a host GPU.</summary>
    GpuPartition,

    /// <summary>A host PCI Express device, with Discrete Device Assignment (DDA).</summary>
    PciDevice,

    /// <summary>A virtual Fibre Channel adapter that connects to a virtual SAN.</summary>
    FibreChannelAdapter,
}

/// <summary>
/// The VLAN mode of a network adapter port.
/// The values are the same as Msvm_EthernetSwitchPortVlanSettingData.OperationMode.
/// </summary>
public enum VlanMode : uint
{
    /// <summary>The port sends and gets the frames of one VLAN (the access VLAN). An access VLAN of zero means no tagging.</summary>
    Access = 1,

    /// <summary>The port sends and gets the frames of a list of VLANs, and untagged frames go to the native VLAN.</summary>
    Trunk = 2,

    /// <summary>The port is in a private VLAN: a primary VLAN with secondary VLANs.</summary>
    Private = 3,
}

/// <summary>
/// The mode of a port in a private VLAN.
/// The values are the same as Msvm_EthernetSwitchPortVlanSettingData.PvlanMode.
/// </summary>
public enum PrivateVlanMode : uint
{
    /// <summary>The port can communicate only with promiscuous ports.</summary>
    Isolated = 1,

    /// <summary>The port can communicate with ports in the same community and with promiscuous ports.</summary>
    Community = 2,

    /// <summary>The port can communicate with all the ports of the primary VLAN.</summary>
    Promiscuous = 3,
}

/// <summary>
/// How Hyper-V selects the screen resolutions that the guest can use.
/// The values are the same as Msvm_SyntheticDisplayControllerSettingData.ResolutionType.
/// </summary>
public enum VideoResolutionMode : byte
{
    /// <summary>The guest can use all resolutions up to the maximum resolution.</summary>
    Maximum = 2,

    /// <summary>The guest can use only the one resolution.</summary>
    Single = 3,

    /// <summary>The guest uses the default resolution of Hyper-V.</summary>
    Default = 4,
}
