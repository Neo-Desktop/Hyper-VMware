namespace HyperVmware.Models;

/// <summary>
/// A power operation on a virtual machine, with the names of VMware Workstation.
/// </summary>
public enum VmPowerAction
{
    /// <summary>Starts the virtual machine. From the suspended or paused state, it resumes the virtual machine.</summary>
    PowerOn,

    /// <summary>Asks the guest operating system to shut down. The guest must have the shutdown integration service.</summary>
    ShutDown,

    /// <summary>Saves the state of the virtual machine to disk and stops it (Hyper-V: Save).</summary>
    Suspend,

    /// <summary>Stops the virtual machine immediately, as when you pull the power cord (Hyper-V: Turn Off).</summary>
    PowerOff,

    /// <summary>Restarts the virtual machine immediately, as when you push the reset button (Hyper-V: Reset).</summary>
    Reset,

    /// <summary>
    /// Stops the processors of the virtual machine and keeps its memory in the host (Hyper-V: Pause).
    /// Power On resumes the virtual machine.
    /// </summary>
    Pause,
}

/// <summary>
/// The rules that tell which power operations a virtual machine can do in each state, and the texts for the operations.
/// </summary>
public static class VmPowerRules
{
    /// <summary>
    /// Gives true when the host accepts the operation in the state.
    /// During a state change (for example Starting or Saving), no operation is accepted.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="action">The operation.</param>
    /// <returns>True when the operation is accepted.</returns>
    public static bool IsAllowed(VmState state, VmPowerAction action) => action switch
    {
        VmPowerAction.PowerOn => state is VmState.Off or VmState.Saved or VmState.Paused,
        VmPowerAction.ShutDown => state is VmState.Running,
        VmPowerAction.Suspend => state is VmState.Running or VmState.Paused,
        VmPowerAction.PowerOff => state is VmState.Running or VmState.Paused,
        VmPowerAction.Reset => state is VmState.Running,
        VmPowerAction.Pause => state is VmState.Running,
        _ => false,
    };

    /// <summary>
    /// Gives true when the virtual machine is on: running, paused, or in a change from or to one of these states.
    /// The thumbnail bar shows the virtual machines in these states, as VMware Workstation shows its powered-on virtual machines.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <returns>True when the virtual machine is on.</returns>
    public static bool IsPoweredOn(VmState state) => state is VmState.Running or VmState.Paused or VmState.Starting
        or VmState.Resuming or VmState.Pausing or VmState.Saving or VmState.ShuttingDown or VmState.Stopping;

    /// <summary>
    /// Gives the main operation for the state, as in VMware Workstation: shut down when the virtual machine runs,
    /// and power on (or resume) in all other states.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <returns>The main operation.</returns>
    public static VmPowerAction PrimaryAction(VmState state) =>
        state == VmState.Running ? VmPowerAction.ShutDown : VmPowerAction.PowerOn;

    /// <summary>
    /// Gives true when the operation can lose data in the guest, so that the user must confirm it.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>True for Power Off and Reset.</returns>
    public static bool NeedsConfirmation(VmPowerAction action) =>
        action is VmPowerAction.PowerOff or VmPowerAction.Reset;

    /// <summary>
    /// Gives the verb of the operation for messages, for example "power on".
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The verb in lower case.</returns>
    public static string Verb(VmPowerAction action) => action switch
    {
        VmPowerAction.PowerOn => "power on",
        VmPowerAction.ShutDown => "shut down",
        VmPowerAction.Suspend => "suspend",
        VmPowerAction.PowerOff => "power off",
        VmPowerAction.Reset => "reset",
        VmPowerAction.Pause => "pause",
        _ => "change the power state of",
    };

    /// <summary>
    /// Gives the state that the virtual machine has after the operation is complete.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The final state.</returns>
    public static VmState ResultState(VmPowerAction action) => action switch
    {
        VmPowerAction.PowerOn or VmPowerAction.Reset => VmState.Running,
        VmPowerAction.Suspend => VmState.Saved,
        VmPowerAction.Pause => VmState.Paused,
        _ => VmState.Off,
    };
}
