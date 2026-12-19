using HyperVmware.Library;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the parallel group operation of a multiple selection.
/// </summary>
public sealed class GroupOperationTests
{
    private static readonly TestVm[] Members =
    {
        new("1", "A"), new("2", "B"), new("3", "C"), new("4", "D"), new("5", "E"), new("6", "F"),
    };

    /// <summary>
    /// The result keeps the order of the members, separates the completed, skipped and failed members,
    /// and an error on one member does not stop the others.
    /// </summary>
    [Fact]
    public async Task RunAsync_SortsOutcomesInMemberOrder()
    {
        var progress = new List<int>();
        GroupResult<TestVm> result = await GroupOperation.RunAsync<TestVm>(
            Members,
            async (vm, _) =>
            {
                // The members complete in a different order from the list.
                await Task.Delay(vm.Name == "A" ? 30 : 1, TestContext.Current.CancellationToken);
                return vm.Name switch
                {
                    "B" => throw new InvalidOperationException("No memory."),
                    "D" => GroupStepOutcome.Skipped,
                    _ => GroupStepOutcome.Completed,
                };
            },
            parallelism: 3,
            progress: new SynchronousProgress<int>(progress.Add),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "A", "C", "E", "F" }, result.Completed.Select(m => m.Name));
        Assert.Equal("D", Assert.Single(result.Skipped).Name);
        Assert.Equal("B: No memory.", result.FormatErrors(m => m.Name));
        Assert.False(result.Succeeded);
        Assert.Equal(Members.Length, progress.Count);
        Assert.Equal(Members.Length, progress.Max());
    }

    /// <summary>
    /// No more than the given number of operations run at the same time, and they do run in parallel.
    /// </summary>
    [Fact]
    public async Task RunAsync_LimitsParallelism()
    {
        int running = 0;
        int peak = 0;
        GroupResult<TestVm> result = await GroupOperation.RunAsync<TestVm>(
            Members,
            async (_, ct) =>
            {
                int now = Interlocked.Increment(ref running);
                InterlockedMax(ref peak, now);
                await Task.Delay(20, ct);
                Interlocked.Decrement(ref running);
                return GroupStepOutcome.Completed;
            },
            parallelism: 2,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, peak);
        Assert.True(result.Succeeded);
        Assert.Equal(Members.Length, result.Completed.Count);
    }

    /// <summary>
    /// An empty group completes at once with an empty result.
    /// </summary>
    [Fact]
    public async Task RunAsync_EmptyGroup()
    {
        GroupResult<TestVm> result = await GroupOperation.RunAsync<TestVm>(
            Array.Empty<TestVm>(), (_, _) => Task.FromResult(GroupStepOutcome.Completed), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(result.Completed);
        Assert.True(result.Succeeded);
    }

    /// <summary>
    /// A stop request stops the group: no new operation starts.
    /// </summary>
    [Fact]
    public async Task RunAsync_StopsOnCancel()
    {
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GroupOperation.RunAsync<TestVm>(
            Members,
            (_, _) =>
            {
                calls++;
                cancellation.Cancel();
                return Task.FromResult(GroupStepOutcome.Completed);
            },
            parallelism: 1,
            cancellationToken: cancellation.Token));
        Assert.Equal(1, calls);
    }

    /// <summary>
    /// Sets a value to a new value when the new value is larger, safely between threads.
    /// </summary>
    /// <param name="target">The value.</param>
    /// <param name="value">The new value.</param>
    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }

    /// <summary>
    /// A progress that calls its action at once, on the thread of the report.
    /// </summary>
    /// <typeparam name="T">The progress type.</typeparam>
    /// <param name="action">The action.</param>
    private sealed class SynchronousProgress<T>(Action<T> action) : IProgress<T>
    {
        /// <inheritdoc />
        public void Report(T value)
        {
            lock (this)
            {
                action(value);
            }
        }
    }
}
