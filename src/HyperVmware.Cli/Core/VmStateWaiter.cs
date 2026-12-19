using System.Diagnostics;
using HyperVmware.Models;

namespace HyperVmware.Cli.Core;

/// <summary>
/// Waits until a virtual machine has a power state. It reads the state each <see cref="CliContext.PollInterval"/>.
/// </summary>
public static class VmStateWaiter
{
    /// <summary>
    /// Waits until the state of a virtual machine meets a condition.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="condition">The condition on the state.</param>
    /// <param name="goal">The text of the goal for the error message, for example "is powered off".</param>
    /// <param name="timeout">The maximum time.</param>
    /// <returns>The state that meets the condition.</returns>
    /// <exception cref="CliException">The time ended first, or the virtual machine was deleted.</exception>
    public static async Task<VmState> WaitAsync(
        CliContext context,
        string vmId,
        Func<VmState, bool> condition,
        string goal,
        TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            VmState state = (await VmResolver.FindAsync(context, vmId)).State;
            if (condition(state))
            {
                return state;
            }

            if (clock.Elapsed >= timeout)
            {
                throw new CliException(
                    $"The virtual machine did not get to the state where it {goal} in {timeout.TotalSeconds:0} seconds. Its state is {VmStateText.Of(state)}.");
            }

            await Task.Delay(context.PollInterval, context.CancellationToken);
        }
    }
}
