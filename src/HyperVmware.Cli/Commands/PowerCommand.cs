using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// One keyword of a power command and the power operations that it does, in order.
/// </summary>
/// <param name="Keyword">The keyword, for example "hard".</param>
/// <param name="Steps">The power operations. A soft reset, for example, is a shut down, then a power on.</param>
public sealed record PowerMode(string Keyword, params VmPowerAction[] Steps);

/// <summary>
/// A power command: start, stop, reset, suspend, pause or unpause. One class does all of them:
/// each command is a set of <see cref="PowerMode"/> values, and the first mode is the default.
/// </summary>
/// <remarks>
/// Before the first operation, the command checks the state with <see cref="VmPowerRules.IsAllowed"/>, so that the error
/// message is clear. Before each next operation, it waits until the host accepts that operation.
/// After the last operation, it waits until the virtual machine has the final state, as vmrun does.
/// With <c>--timeout 0</c>, it does not wait after the last operation.
/// </remarks>
public sealed class PowerCommand : VmCommandBase
{
    private readonly PowerMode[] _modes;
    private readonly VmState? _requiredState;

    /// <summary>
    /// Makes a power command.
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="summary">One sentence that tells what the command does.</param>
    /// <param name="modes">The keywords and their operations. The first one is the default.</param>
    /// <param name="requiredState">The state that the virtual machine must have, or null to use only the power rules.</param>
    public PowerCommand(string name, string summary, PowerMode[] modes, VmState? requiredState = null)
    {
        if (modes.Length == 0 || modes.Any(m => m.Steps.Length == 0))
        {
            throw new ArgumentException("A power command must have modes with at least one operation.", nameof(modes));
        }

        Name = name;
        Summary = summary;
        _modes = modes;
        _requiredState = requiredState;
    }

    /// <inheritdoc />
    public override string Name { get; }

    /// <inheritdoc />
    public override string Summary { get; }

    /// <inheritdoc />
    public override string Syntax =>
        _modes.Length == 1 ? "VM" : $"VM [{string.Join('|', _modes.Select(m => m.Keyword))}]";

    /// <inheritdoc />
    protected override int MaxParameters => _modes.Length == 1 ? 1 : 2;

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        string keyword = Keyword(parameters, 0, _modes.Select(m => m.Keyword).ToArray());
        VmPowerAction[] steps = _modes.First(m => m.Keyword == keyword).Steps;

        if (_requiredState is { } required && vm.State != required)
        {
            throw new CliException(
                $"The command {Name} needs a virtual machine that is {VmStateText.Of(required)}. \"{vm.Name}\" is {VmStateText.Of(vm.State)}.");
        }

        if (!VmPowerRules.IsAllowed(vm.State, steps[0]))
        {
            throw new CliException(
                $"Cannot {VmPowerRules.Verb(steps[0])} \"{vm.Name}\" because it is {VmStateText.Of(vm.State)}.");
        }

        TimeSpan stepTimeout = context.Timeout > TimeSpan.Zero ? context.Timeout : CliContext.DefaultTimeout;
        for (int i = 0; i < steps.Length; i++)
        {
            VmPowerAction step = steps[i];
            if (i > 0)
            {
                await VmStateWaiter.WaitAsync(
                    context, vm.Id, s => VmPowerRules.IsAllowed(s, step), $"can {VmPowerRules.Verb(step)}", stepTimeout);
            }

            await context.Services.Power.ChangeStateAsync(vm.Id, step, context.CancellationToken);
        }

        if (context.Timeout > TimeSpan.Zero)
        {
            VmState final = VmPowerRules.ResultState(steps[^1]);
            await VmStateWaiter.WaitAsync(context, vm.Id, s => s == final, $"is {VmStateText.Of(final)}", context.Timeout);
        }
    }
}
