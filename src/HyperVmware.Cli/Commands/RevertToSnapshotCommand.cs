using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>revertToSnapshot</c> command: goes to a checkpoint. The current state is lost.
/// When the virtual machine is on, the host turns it off first.
/// </summary>
public sealed class RevertToSnapshotCommand : SnapshotCommandBase
{
    /// <inheritdoc />
    public override string Name => "revertToSnapshot";

    /// <inheritdoc />
    public override string Syntax => "VM SNAPSHOT";

    /// <inheritdoc />
    public override string Summary => "Goes to a snapshot. The current state is lost.";

    /// <inheritdoc />
    protected override Task ExecuteOnSnapshotAsync(CliContext context, VirtualMachine vm, VmSnapshot snapshot, IReadOnlyList<string> parameters) =>
        context.Services.Snapshots.ApplyAsync(vm.Id, snapshot.Id, context.CancellationToken);
}
