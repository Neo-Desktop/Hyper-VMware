using HyperVmware.Models;

namespace HyperVmware.Cli.Core;

/// <summary>
/// The power state words that hvrun writes. Each word is one token without spaces, so that scripts can compare it.
/// The words follow the VMware names: "poweredOn", "poweredOff" and "suspended".
/// </summary>
public static class VmStateText
{
    /// <summary>
    /// Gives the word for a power state.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The word, for example "poweredOn".</returns>
    public static string Of(VmState state) => state switch
    {
        VmState.Running => "poweredOn",
        VmState.Off => "poweredOff",
        VmState.Saved => "suspended",
        VmState.Paused => "paused",
        VmState.Starting => "starting",
        VmState.ShuttingDown => "shuttingDown",
        VmState.Stopping => "stopping",
        VmState.Saving => "suspending",
        VmState.Pausing => "pausing",
        VmState.Resuming => "resuming",
        _ => "unknown",
    };

    /// <summary>
    /// Tells if vmrun counts a virtual machine as running: all states except off, suspended and unknown.
    /// A paused virtual machine and a virtual machine during a state change are running.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>True when the virtual machine is running.</returns>
    public static bool IsRunning(VmState state) =>
        state is not (VmState.Off or VmState.Saved or VmState.Unknown or VmState.Other);
}
