using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>clone</c> command: makes a full or a linked clone of the current state or of a snapshot.
/// vmrun gives the path of the new .vmx file. hvrun gives the folder of the new virtual machine on the host.
/// </summary>
public sealed class CloneCommand : VmCommandBase
{
    private const string SnapshotOption = "-snapshot=";
    private const string NameOption = "-cloneName=";

    /// <inheritdoc />
    public override string Name => "clone";

    /// <inheritdoc />
    public override string Syntax => "VM FOLDER full|linked [-snapshot=SNAPSHOT] [-cloneName=NAME]";

    /// <inheritdoc />
    public override string Summary => "Makes a clone in a folder on the host. Without -cloneName, the clone has the name of the folder.";

    /// <inheritdoc />
    protected override int MinParameters => 3;

    /// <inheritdoc />
    protected override int MaxParameters => 5;

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        string folder = parameters[0];
        VmCloneType type = Keyword(parameters, 1, "full", "linked") == "linked" ? VmCloneType.Linked : VmCloneType.Full;
        string name = HostPaths.FileName(HostPaths.Trim(folder));
        string? snapshot = null;
        foreach (string option in parameters.Skip(2))
        {
            if (option.StartsWith(SnapshotOption, StringComparison.OrdinalIgnoreCase))
            {
                snapshot = option[SnapshotOption.Length..];
            }
            else if (option.StartsWith(NameOption, StringComparison.OrdinalIgnoreCase))
            {
                name = option[NameOption.Length..];
            }
            else
            {
                throw CliException.Usage($"The command {Name} does not accept \"{option}\". Usage: {Usage}");
            }
        }

        string? snapshotId = snapshot is null ? null : await FindSnapshotAsync(context, vm, snapshot);
        VmCloneResult result = await context.Services.Clones.CloneAsync(
            vm.Id,
            vm.State == VmState.Off,
            new VmCloneOptions(name, folder, type, snapshotId),
            null,
            context.CancellationToken);
        if (result.Warning is not null)
        {
            context.Error.WriteLine($"Warning: {result.Warning}");
        }
    }

    /// <summary>
    /// Finds the snapshot to clone.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="vm">The source virtual machine.</param>
    /// <param name="snapshot">The name, path or GUID of the snapshot.</param>
    /// <returns>The snapshot ID in the form that the clone service uses.</returns>
    private static async Task<string> FindSnapshotAsync(CliContext context, VirtualMachine vm, string snapshot)
    {
        VmSnapshotList list = await context.Services.Snapshots.GetSnapshotsAsync(vm.Id, context.CancellationToken);
        return SnapshotWmiText.ToInstanceId(SnapshotResolver.Find(SnapshotTree.Build(list), snapshot).Snapshot!.Id);
    }
}
