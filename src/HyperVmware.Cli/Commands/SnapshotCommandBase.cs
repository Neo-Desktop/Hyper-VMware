using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The base class of the commands that work on one checkpoint (snapshot) of a virtual machine.
/// The parameters are the virtual machine, then the name, path or GUID of the checkpoint.
/// The base class finds the checkpoint.
/// </summary>
public abstract class SnapshotCommandBase : VmCommandBase
{
    /// <inheritdoc />
    protected override int MinParameters => 2;

    /// <inheritdoc />
    protected sealed override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        VmSnapshotList list = await context.Services.Snapshots.GetSnapshotsAsync(vm.Id, context.CancellationToken);
        SnapshotTreeNode node = SnapshotResolver.Find(SnapshotTree.Build(list), parameters[0]);
        await ExecuteOnSnapshotAsync(context, vm, node.Snapshot!, parameters.Skip(1).ToArray());
    }

    /// <summary>
    /// Does the work of the command on the checkpoint.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="snapshot">The checkpoint.</param>
    /// <param name="parameters">The parameters that follow the checkpoint.</param>
    /// <returns>A task that completes when the command is done.</returns>
    protected abstract Task ExecuteOnSnapshotAsync(CliContext context, VirtualMachine vm, VmSnapshot snapshot, IReadOnlyList<string> parameters);
}
