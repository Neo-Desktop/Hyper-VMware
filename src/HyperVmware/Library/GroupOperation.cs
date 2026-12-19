namespace HyperVmware.Library;

/// <summary>
/// The result of an operation on a group of virtual machines.
/// </summary>
/// <typeparam name="T">The virtual machine type.</typeparam>
/// <param name="Completed">The members that the operation is complete for.</param>
/// <param name="Skipped">The members that were skipped, because the operation does not apply to them.</param>
/// <param name="Failed">The members that gave an error, with the error text.</param>
public record GroupResult<T>(
    IReadOnlyList<T> Completed,
    IReadOnlyList<T> Skipped,
    IReadOnlyList<(T Member, string Error)> Failed)
{
    /// <summary>True when no member gave an error.</summary>
    public bool Succeeded => Failed.Count == 0;

    /// <summary>
    /// Gives the errors as text: one line for each member that failed, for example "Web01: Access denied".
    /// </summary>
    /// <param name="nameOf">Gives the display name of a member.</param>
    /// <returns>The lines, or an empty string when no member failed.</returns>
    public string FormatErrors(Func<T, string> nameOf) =>
        string.Join("\n", Failed.Select(f => $"{nameOf(f.Member)}: {f.Error}"));
}

/// <summary>
/// The result of one member of a group operation.
/// </summary>
public enum GroupStepOutcome
{
    /// <summary>The operation is complete for the member.</summary>
    Completed,

    /// <summary>The operation does not apply to the member, for example a revert of a virtual machine without a snapshot.</summary>
    Skipped,
}

/// <summary>
/// Runs one operation on a group of virtual machines at the same time, for example the power or the snapshot command
/// of a multiple selection. The members do not have an order, so the operation runs on some members in parallel.
/// For a team, which has a start order, use <see cref="TeamPower"/>.
/// </summary>
/// <remarks>
/// A Hyper-V host runs each power or checkpoint operation as a job, and the client waits for the job.
/// A small number of parallel operations makes the group much faster than one member after the other,
/// and does not put too much load on the host. The synthetic load test in tools/LibraryBenchmark compares the two.
/// </remarks>
public static class GroupOperation
{
    /// <summary>The number of operations that run at the same time by default.</summary>
    public const int DefaultParallelism = 4;

    /// <summary>
    /// Runs an operation on all members. An error on one member does not stop the other members. The result has all errors.
    /// </summary>
    /// <typeparam name="T">The virtual machine type.</typeparam>
    /// <param name="members">The members.</param>
    /// <param name="operation">Does the operation on one member and tells if it was done or skipped. An exception is an error of that member.</param>
    /// <param name="parallelism">The largest number of operations at the same time. A value less than 1 is 1.</param>
    /// <param name="progress">Gets the number of members that are done, after each member. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the group. Operations that started complete; no new operation starts.</param>
    /// <returns>The result. Each list has the members in the order of <paramref name="members"/>.</returns>
    /// <exception cref="OperationCanceledException">The group was stopped.</exception>
    public static async Task<GroupResult<T>> RunAsync<T>(
        IReadOnlyList<T> members,
        Func<T, CancellationToken, Task<GroupStepOutcome>> operation,
        int parallelism = DefaultParallelism,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // One slot for each member, so that the result keeps the order of the members, whatever the order of completion.
        var outcomes = new GroupStepOutcome?[members.Count];
        var errors = new string?[members.Count];
        int next = -1;
        int done = 0;

        async Task WorkerAsync()
        {
            int index;
            while ((index = Interlocked.Increment(ref next)) < members.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    outcomes[index] = await operation(members[index], cancellationToken).ConfigureAwait(true);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errors[index] = ex.Message;
                }

                progress?.Report(Interlocked.Increment(ref done));
            }
        }

        int workers = Math.Clamp(parallelism, 1, Math.Max(1, members.Count));
        var tasks = new Task[workers];
        for (int i = 0; i < workers; i++)
        {
            tasks[i] = WorkerAsync();
        }

        await Task.WhenAll(tasks).ConfigureAwait(true);

        var completed = new List<T>(members.Count);
        var skipped = new List<T>();
        var failed = new List<(T, string)>();
        for (int i = 0; i < members.Count; i++)
        {
            if (errors[i] is { } error)
            {
                failed.Add((members[i], error));
            }
            else if (outcomes[i] == GroupStepOutcome.Skipped)
            {
                skipped.Add(members[i]);
            }
            else
            {
                completed.Add(members[i]);
            }
        }

        return new GroupResult<T>(completed, skipped, failed);
    }
}
