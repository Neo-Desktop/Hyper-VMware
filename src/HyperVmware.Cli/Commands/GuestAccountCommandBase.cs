using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The base class of the commands that sign in to the guest. It makes sure that the command line has a guest account
/// and that the virtual machine is on.
/// </summary>
public abstract class GuestAccountCommandBase : VmCommandBase
{
    /// <inheritdoc />
    protected sealed override Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        GuestCredential credential = context.GuestCredential is { UserName.Length: > 0 } given
            ? given
            : throw CliException.Usage($"The command {Name} needs a guest account. Put -gu USER and -gp PASSWORD before the command.");
        RequireState(vm, VmState.Running);
        return ExecuteInGuestAsync(context, vm, credential, parameters);
    }

    /// <summary>
    /// Does the work of the command in the guest.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="vm">The virtual machine, which is on.</param>
    /// <param name="credential">The guest account.</param>
    /// <param name="parameters">The parameters that follow the virtual machine.</param>
    /// <returns>A task that completes when the command is done.</returns>
    protected abstract Task ExecuteInGuestAsync(
        CliContext context, VirtualMachine vm, GuestCredential credential, IReadOnlyList<string> parameters);
}
