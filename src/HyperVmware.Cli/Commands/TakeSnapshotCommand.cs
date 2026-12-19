using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>snapshot</c> command: makes a checkpoint of the current state with a name.
/// </summary>
public sealed class TakeSnapshotCommand : VmCommandBase
{
    /// <inheritdoc />
    public override string Name => "snapshot";

    /// <inheritdoc />
    public override string Syntax => "VM NAME";

    /// <inheritdoc />
    public override string Summary => "Takes a snapshot (checkpoint) of the current state with the name NAME.";

    /// <inheritdoc />
    protected override int MinParameters => 2;

    /// <inheritdoc />
    protected override Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters) =>
        context.Services.Snapshots.TakeAsync(vm.Id, parameters[0], string.Empty, context.CancellationToken);
}
