using HyperVmware.Cli.Core;
using HyperVmware.Manage;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>deleteVM</c> command: removes a virtual machine and its snapshots, and deletes its virtual hard disks.
/// As in vmrun, there is no question before the operation. Disks that another virtual machine uses are kept.
/// </summary>
public sealed class DeleteVmCommand : VmCommandBase
{
    /// <inheritdoc />
    public override string Name => "deleteVM";

    /// <inheritdoc />
    public override string Syntax => "VM";

    /// <inheritdoc />
    public override string Summary => "Deletes a virtual machine, its snapshots and its virtual hard disks. You cannot undo this.";

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        RequireState(vm, Enum.GetValues<VmState>().Where(VmManageRules.CanDelete).ToArray());

        VmDeleteResult result = await context.Services.Management.DeleteAsync(vm.Id, context.CancellationToken);
        foreach (string disk in result.KeptFiles)
        {
            context.Error.WriteLine($"Warning: The disk {disk} was kept, because another virtual machine uses it.");
        }

        if (result.FailedFiles.Count > 0)
        {
            throw new CliException(
                $"\"{vm.Name}\" was deleted, but these disks could not be deleted. Delete them on the host: {string.Join(", ", result.FailedFiles)}");
        }
    }
}
