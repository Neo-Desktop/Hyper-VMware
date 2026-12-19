using HyperVmware.Models;

namespace HyperVmware.Cli.Core;

/// <summary>
/// Finds the virtual machine that a command line names. vmrun uses the path of the .vmx file.
/// Hyper-V has no such file, so hvrun uses the display name or the GUID of the virtual machine.
/// </summary>
public static class VmResolver
{
    /// <summary>
    /// Finds a virtual machine in a list.
    /// </summary>
    /// <param name="machines">The virtual machines of the host.</param>
    /// <param name="nameOrId">The GUID or the display name. The name comparison ignores case.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="CliException">No virtual machine has the name, or more than one virtual machine has it.</exception>
    public static VirtualMachine Find(IReadOnlyList<VirtualMachine> machines, string nameOrId)
    {
        if (Guid.TryParse(nameOrId, out Guid id))
        {
            foreach (VirtualMachine vm in machines)
            {
                if (Guid.TryParse(vm.Id, out Guid vmId) && vmId == id)
                {
                    return vm;
                }
            }
        }

        VirtualMachine? found = null;
        List<VirtualMachine>? duplicates = null;
        foreach (VirtualMachine vm in machines)
        {
            if (!vm.Name.Equals(nameOrId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (found is null)
            {
                found = vm;
            }
            else
            {
                (duplicates ??= [found]).Add(vm);
            }
        }

        if (duplicates is not null)
        {
            throw new CliException(
                $"More than one virtual machine has the name \"{nameOrId}\". Use the GUID: {string.Join(", ", duplicates.Select(d => d.Id))}.");
        }

        return found ?? throw new CliException($"The virtual machine \"{nameOrId}\" does not exist on the host.");
    }

    /// <summary>
    /// Reads the virtual machines of the host and finds one of them.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="nameOrId">The GUID or the display name.</param>
    /// <returns>The virtual machine, with its current state.</returns>
    /// <exception cref="CliException">The virtual machine is not found.</exception>
    public static async Task<VirtualMachine> FindAsync(CliContext context, string nameOrId) =>
        Find(await context.Services.Inventory.GetVirtualMachinesAsync(context.CancellationToken), nameOrId);
}
