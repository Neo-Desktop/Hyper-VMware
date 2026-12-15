namespace HyperVmware.Models;

/// <summary>
/// Power state of a virtual machine. The values are the same as the
/// EnabledState values of the Hyper-V WMI class Msvm_ComputerSystem.
/// </summary>
public enum VmState : ushort
{
    /// <summary>The state is not known.</summary>
    Unknown = 0,

    /// <summary>The state is not one of the known values.</summary>
    Other = 1,

    /// <summary>The virtual machine is on.</summary>
    Running = 2,

    /// <summary>The virtual machine is off.</summary>
    Off = 3,

    /// <summary>The virtual machine is shutting down.</summary>
    ShuttingDown = 4,

    /// <summary>The virtual machine is in a saved state.</summary>
    Saved = 6,

    /// <summary>The virtual machine is paused.</summary>
    Paused = 9,

    /// <summary>The virtual machine is starting.</summary>
    Starting = 10,

    /// <summary>The virtual machine is saving its state.</summary>
    Saving = 32773,

    /// <summary>The virtual machine is stopping.</summary>
    Stopping = 32774,

    /// <summary>The virtual machine is pausing.</summary>
    Pausing = 32776,

    /// <summary>The virtual machine is resuming.</summary>
    Resuming = 32777,
}
