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

    /// <summary>A SCSI controller.</summary>
    ScsiController,

    /// <summary>A GPU partition adapter (GPU-P): a part of a host GPU.</summary>
    GpuPartition,

    /// <summary>A host PCI Express device, with Discrete Device Assignment (DDA).</summary>
    PciDevice,
}
