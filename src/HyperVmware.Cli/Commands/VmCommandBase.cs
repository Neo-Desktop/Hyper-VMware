using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The base class of the commands that work on one virtual machine. The first parameter is the virtual machine:
/// its display name or its GUID. The base class finds the virtual machine with its current state.
/// </summary>
public abstract class VmCommandBase : CliCommand
{
    /// <inheritdoc />
    protected override int MinParameters => 1;

    /// <inheritdoc />
    protected sealed override async Task ExecuteAsync(CliContext context, IReadOnlyList<string> parameters)
    {
        VirtualMachine vm = await VmResolver.FindAsync(context, parameters[0]);
        await ExecuteOnVmAsync(context, vm, parameters.Skip(1).ToArray());
    }

    /// <summary>
    /// Makes sure that the virtual machine has a state that the command accepts.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <param name="accepted">The accepted states.</param>
    /// <exception cref="CliException">The virtual machine has a different state.</exception>
    protected void RequireState(VirtualMachine vm, params VmState[] accepted)
    {
        if (!accepted.Contains(vm.State))
        {
            throw new CliException(
                $"The command {Name} needs a virtual machine that is {string.Join(" or ", accepted.Select(VmStateText.Of))}. "
                + $"\"{vm.Name}\" is {VmStateText.Of(vm.State)}.");
        }
    }

    /// <summary>
    /// Does the work of the command on the virtual machine.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="vm">The virtual machine, with its current state.</param>
    /// <param name="parameters">The parameters that follow the virtual machine.</param>
    /// <returns>A task that completes when the command is done.</returns>
    protected abstract Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters);
}
