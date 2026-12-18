using HyperVmware.Models;

namespace HyperVmware.Library;

/// <summary>
/// One step of a group power operation: one member, and what the group does with it.
/// </summary>
/// <typeparam name="T">The virtual machine type.</typeparam>
/// <param name="Member">The member.</param>
/// <param name="Run">True when the group does the operation on the member. False when the member is skipped, because its state does not accept the operation.</param>
/// <param name="DelayBefore">The time to wait before the operation on this member.</param>
public readonly record struct TeamPowerStep<T>(T Member, bool Run, TimeSpan DelayBefore);

/// <summary>
/// The progress of a group power operation.
/// </summary>
/// <param name="Done">The number of members that are complete or skipped.</param>
/// <param name="Total">The number of members.</param>
/// <param name="Text">The step text, for example "Powering on Web01 (2 of 4)".</param>
public readonly record struct TeamPowerProgress(int Done, int Total, string Text);

/// <summary>
/// The result of a group power operation.
/// </summary>
/// <typeparam name="T">The virtual machine type.</typeparam>
/// <param name="Completed">The members that accepted the operation.</param>
/// <param name="Skipped">The members that were skipped, because their state does not accept the operation.</param>
/// <param name="Failed">The members that gave an error, with the error text.</param>
public sealed record TeamPowerResult<T>(
    IReadOnlyList<T> Completed,
    IReadOnlyList<T> Skipped,
    IReadOnlyList<(T Member, string Error)> Failed)
{
    /// <summary>True when no member gave an error.</summary>
    public bool Succeeded => Failed.Count == 0;
}

/// <summary>
/// Plans and runs a power operation on a group of virtual machines: a team, a folder or a tag.
/// </summary>
/// <remarks>
/// The rules are the rules of a team in VMware Workstation:
/// <list type="bullet">
/// <item>Power On and Reset go through the members in start order, and wait the start delay between two members.</item>
/// <item>Shut Down, Suspend and Power Off go through the members in the opposite order, without a delay,
/// so that the clients stop before their servers.</item>
/// <item>A member whose state does not accept the operation is skipped (for example Power On of a running member).</item>
/// <item>An error on one member does not stop the group. The result has all errors.</item>
/// </list>
/// </remarks>
public static class TeamPower
{
    /// <summary>
    /// Gives true when an operation uses the start order and the start delay. Other operations use the opposite order.
    /// </summary>
    /// <param name="action">The power operation.</param>
    /// <returns>True for Power On and Reset.</returns>
    public static bool UsesStartOrder(VmPowerAction action) => action is VmPowerAction.PowerOn or VmPowerAction.Reset;

    /// <summary>
    /// Makes the plan of a group power operation.
    /// </summary>
    /// <typeparam name="T">The virtual machine type.</typeparam>
    /// <param name="members">The members in start order.</param>
    /// <param name="stateOf">Gives the power state of a member.</param>
    /// <param name="action">The power operation.</param>
    /// <param name="startDelay">The time between two members for Power On and Reset. A negative value is zero.</param>
    /// <returns>One step for each member, in the order of the operation.</returns>
    public static IReadOnlyList<TeamPowerStep<T>> Plan<T>(
        IReadOnlyList<T> members, Func<T, VmState> stateOf, VmPowerAction action, TimeSpan startDelay)
    {
        bool forward = UsesStartOrder(action);
        TimeSpan delay = forward && startDelay > TimeSpan.Zero ? startDelay : TimeSpan.Zero;
        var steps = new TeamPowerStep<T>[members.Count];
        bool anyRun = false;
        for (int i = 0; i < members.Count; i++)
        {
            T member = members[forward ? i : members.Count - 1 - i];
            bool run = VmPowerRules.IsAllowed(stateOf(member), action);

            // Wait only between two members that run: the first member that runs starts at once.
            steps[i] = new TeamPowerStep<T>(member, run, run && anyRun ? delay : TimeSpan.Zero);
            anyRun |= run;
        }

        return steps;
    }

    /// <summary>
    /// Runs a plan. The method waits for each operation before the next one, so that the start order is kept.
    /// </summary>
    /// <typeparam name="T">The virtual machine type.</typeparam>
    /// <param name="plan">The plan from <see cref="Plan{T}"/>.</param>
    /// <param name="action">The power operation.</param>
    /// <param name="nameOf">Gives the display name of a member, for the progress text.</param>
    /// <param name="change">Does the operation on one member. An exception is an error of that member.</param>
    /// <param name="delay">Waits a time. Null uses <see cref="Task.Delay(TimeSpan, CancellationToken)"/>. The tests give a delay that does not wait.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the group. The members that are complete stay in their new state.</param>
    /// <returns>The result.</returns>
    /// <exception cref="OperationCanceledException">The group was stopped.</exception>
    public static async Task<TeamPowerResult<T>> RunAsync<T>(
        IReadOnlyList<TeamPowerStep<T>> plan,
        VmPowerAction action,
        Func<T, string> nameOf,
        Func<T, CancellationToken, Task> change,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        IProgress<TeamPowerProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        delay ??= Task.Delay;
        var completed = new List<T>(plan.Count);
        var skipped = new List<T>();
        var failed = new List<(T, string)>();
        string verb = ProgressVerb(action);

        for (int i = 0; i < plan.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TeamPowerStep<T> step = plan[i];
            if (!step.Run)
            {
                skipped.Add(step.Member);
                continue;
            }

            string name = nameOf(step.Member);
            if (step.DelayBefore > TimeSpan.Zero)
            {
                progress?.Report(new TeamPowerProgress(i, plan.Count, $"Waiting {FormatDelay(step.DelayBefore)} before {name}"));
                await delay(step.DelayBefore, cancellationToken);
            }

            progress?.Report(new TeamPowerProgress(i, plan.Count, $"{verb} {name} ({i + 1} of {plan.Count})"));
            try
            {
                await change(step.Member, cancellationToken);
                completed.Add(step.Member);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed.Add((step.Member, ex.Message));
            }
        }

        progress?.Report(new TeamPowerProgress(plan.Count, plan.Count, string.Empty));
        return new TeamPowerResult<T>(completed, skipped, failed);
    }

    /// <summary>
    /// Gives the progress verb of an operation, for example "Powering on".
    /// </summary>
    /// <param name="action">The power operation.</param>
    /// <returns>The verb with a capital first letter.</returns>
    public static string ProgressVerb(VmPowerAction action) => action switch
    {
        VmPowerAction.PowerOn => "Powering on",
        VmPowerAction.ShutDown => "Shutting down",
        VmPowerAction.Suspend => "Suspending",
        VmPowerAction.PowerOff => "Powering off",
        VmPowerAction.Reset => "Resetting",
        VmPowerAction.Pause => "Pausing",
        _ => "Changing",
    };

    /// <summary>
    /// Gives a short text for a delay, for example "10 s" or "2 min 5 s".
    /// </summary>
    /// <param name="delay">The delay.</param>
    /// <returns>The text.</returns>
    public static string FormatDelay(TimeSpan delay)
    {
        int seconds = (int)Math.Round(delay.TotalSeconds);
        return seconds < 60 ? $"{seconds} s" : seconds % 60 == 0 ? $"{seconds / 60} min" : $"{seconds / 60} min {seconds % 60} s";
    }
}
