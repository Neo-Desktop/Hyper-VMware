using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>deleteSnapshot</c> command. Without <c>andDeleteChildren</c>, the host merges the checkpoint into its
/// children and the children stay. With it, the host also deletes all the checkpoints below it.
/// </summary>
public sealed class DeleteSnapshotCommand : SnapshotCommandBase
{
    /// <inheritdoc />
    public override string Name => "deleteSnapshot";

    /// <inheritdoc />
    public override string Syntax => "VM SNAPSHOT [andDeleteChildren]";

    /// <inheritdoc />
    public override string Summary => "Deletes a snapshot. With andDeleteChildren, also deletes the snapshots below it.";

    /// <inheritdoc />
    protected override int MaxParameters => 3;

    /// <inheritdoc />
    protected override Task ExecuteOnSnapshotAsync(CliContext context, VirtualMachine vm, VmSnapshot snapshot, IReadOnlyList<string> parameters)
    {
        bool children = parameters.Count > 0 && Keyword(parameters, 0, "andDeleteChildren") == "andDeleteChildren";
        return context.Services.Snapshots.DeleteAsync(vm.Id, snapshot.Id, children, context.CancellationToken);
    }
}
