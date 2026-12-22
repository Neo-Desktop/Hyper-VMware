using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// All hvrun commands, by name. The names and the keywords are the same as in vmrun.
/// The look-up ignores case.
/// </summary>
public static class CommandCatalog
{
    private static readonly CliCommand[] Ordered =
    [
        new PowerCommand(
            "start",
            "Starts a virtual machine, or resumes it when it is suspended or paused. gui and nogui are accepted for vmrun scripts and do the same.",
            [new PowerMode("gui", VmPowerAction.PowerOn), new PowerMode("nogui", VmPowerAction.PowerOn)]),
        new PowerCommand(
            "stop",
            "Stops a virtual machine. soft (the default) shuts down the guest. hard turns the virtual machine off immediately.",
            [new PowerMode("soft", VmPowerAction.ShutDown), new PowerMode("hard", VmPowerAction.PowerOff)]),
        new PowerCommand(
            "reset",
            "Restarts a virtual machine. soft (the default) shuts down the guest, then starts it. hard resets it immediately.",
            [new PowerMode("soft", VmPowerAction.ShutDown, VmPowerAction.PowerOn), new PowerMode("hard", VmPowerAction.Reset)]),
        new PowerCommand(
            "suspend",
            "Saves the state of a virtual machine to disk and stops it. soft and hard are accepted for vmrun scripts and do the same.",
            [new PowerMode("soft", VmPowerAction.Suspend), new PowerMode("hard", VmPowerAction.Suspend)]),
        new PowerCommand(
            "pause",
            "Pauses a running virtual machine.",
            [new PowerMode("pause", VmPowerAction.Pause)]),
        new PowerCommand(
            "unpause",
            "Resumes a paused virtual machine.",
            [new PowerMode("unpause", VmPowerAction.PowerOn)],
            VmState.Paused),
        new GetStateCommand(),
        new ListCommand(all: false),
        new ListCommand(all: true),
        new ListSnapshotsCommand(),
        new TakeSnapshotCommand(),
        new DeleteSnapshotCommand(),
        new RevertToSnapshotCommand(),
        new CloneCommand(),
        new DeleteVmCommand(),
        new CaptureScreenCommand(),
        new GetGuestIpAddressCommand(),
        new RunProgramInGuestCommand(),
        new CopyFileFromHostToGuestCommand(),
        new CopyFileFromGuestToHostCommand(),
    ];

    private static readonly Dictionary<string, CliCommand> ByName =
        Ordered.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>All commands, in the order of the help text.</summary>
    public static IReadOnlyList<CliCommand> All => Ordered;

    /// <summary>
    /// Finds a command by name.
    /// </summary>
    /// <param name="name">The command name. The look-up ignores case.</param>
    /// <returns>The command, or null when no command has the name.</returns>
    public static CliCommand? Find(string name) => ByName.GetValueOrDefault(name);
}
