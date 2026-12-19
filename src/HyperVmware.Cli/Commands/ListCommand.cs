using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The list commands. <c>list</c> writes the running virtual machines, as vmrun does:
/// the line "Total running VMs: N", then one name on each line.
/// <c>listAll</c> writes all the virtual machines: the line "Total VMs: N", then one line for each
/// virtual machine with the GUID, the state and the name, with a tab between them.
/// </summary>
public sealed class ListCommand : CliCommand
{
    private readonly bool _all;

    /// <summary>
    /// Makes a list command.
    /// </summary>
    /// <param name="all">False for <c>list</c> (running virtual machines, names only), true for <c>listAll</c>.</param>
    public ListCommand(bool all)
    {
        _all = all;
    }

    /// <inheritdoc />
    public override string Name => _all ? "listAll" : "list";

    /// <inheritdoc />
    public override string Syntax => string.Empty;

    /// <inheritdoc />
    public override string Summary => _all
        ? "Lists all virtual machines with their GUID, power state and name."
        : "Lists the running virtual machines.";

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CliContext context, IReadOnlyList<string> parameters)
    {
        IReadOnlyList<VirtualMachine> machines = await context.Services.Inventory.GetVirtualMachinesAsync(context.CancellationToken);
        if (_all)
        {
            context.Out.WriteLine($"Total VMs: {machines.Count}");
            foreach (VirtualMachine vm in machines)
            {
                context.Out.WriteLine($"{vm.Id}\t{VmStateText.Of(vm.State)}\t{vm.Name}");
            }

            return;
        }

        VirtualMachine[] running = machines.Where(m => VmStateText.IsRunning(m.State)).ToArray();
        context.Out.WriteLine($"Total running VMs: {running.Length}");
        foreach (VirtualMachine vm in running)
        {
            context.Out.WriteLine(vm.Name);
        }
    }
}
