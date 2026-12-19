using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>getState</c> command: writes the power state of one virtual machine as one word, for example "poweredOn".
/// </summary>
public sealed class GetStateCommand : VmCommandBase
{
    /// <inheritdoc />
    public override string Name => "getState";

    /// <inheritdoc />
    public override string Syntax => "VM";

    /// <inheritdoc />
    public override string Summary => "Writes the power state: poweredOn, poweredOff, suspended, paused, or a state change such as starting.";

    /// <inheritdoc />
    protected override Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        context.Out.WriteLine(VmStateText.Of(vm.State));
        return Task.CompletedTask;
    }
}
