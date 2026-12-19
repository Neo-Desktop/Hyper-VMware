using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>listSnapshots</c> command. As vmrun, it writes the line "Total snapshots: N", then one name on each line,
/// in tree order (a parent before its children, older siblings first). With <c>showTree</c>, each name has one tab
/// for each level below the first checkpoint. Recovery checkpoints of backup software are not shown.
/// </summary>
public sealed class ListSnapshotsCommand : VmCommandBase
{
    /// <inheritdoc />
    public override string Name => "listSnapshots";

    /// <inheritdoc />
    public override string Syntax => "VM [showTree]";

    /// <inheritdoc />
    public override string Summary => "Lists the snapshots (checkpoints) of a virtual machine.";

    /// <inheritdoc />
    protected override int MaxParameters => 2;

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        bool showTree = parameters.Count > 0 && Keyword(parameters, 0, "showTree") == "showTree";
        VmSnapshotList list = await context.Services.Snapshots.GetSnapshotsAsync(vm.Id, context.CancellationToken);
        SnapshotTree tree = SnapshotTree.Build(list);

        context.Out.WriteLine($"Total snapshots: {tree.SnapshotCount}");
        foreach (SnapshotTreeNode node in tree.Nodes)
        {
            if (node.Kind != SnapshotNodeKind.Snapshot)
            {
                continue;
            }

            context.Out.WriteLine(showTree ? new string('\t', node.Column - 1) + node.Snapshot!.Name : node.Snapshot!.Name);
        }
    }
}
