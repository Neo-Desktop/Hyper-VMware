using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Snapshots;
using Xunit;

namespace HyperVmware.AutoProtect.Tests;

/// <summary>
/// Tests for <see cref="PowerOffMonitor"/> with a fake snapshot service and a clock that the tests move.
/// </summary>
public sealed class PowerOffMonitorTests : IDisposable
{
    private const string Host = "HOST1";
    private static readonly string Vm = Guid.NewGuid().ToString().ToUpperInvariant();

    private readonly MemoryVmStore<PowerOffSettings> _settings = new();
    private readonly MemoryVmStore<PowerOffWatch> _watch = new();
    private readonly FakeSnapshotService _snapshots;
    private readonly List<PowerOffQuestion> _questions = new();
    private readonly List<PowerOffResult> _results = new();
    private readonly string _clean;
    private PowerOffMonitor _monitor;
    private DateTime _now = new(2026, 12, 22, 14, 30, 0);
    private Func<CancellationToken, Task<PowerOffAction>> _answer = _ => Task.FromResult(PowerOffAction.None);

    /// <summary>Makes a virtual machine with one user snapshot.</summary>
    public PowerOffMonitorTests()
    {
        _snapshots = new FakeSnapshotService(() => _now);
        _clean = _snapshots.Add("Clean", _now.AddDays(-1), auto: false);
        _monitor = NewMonitor();
    }

    /// <inheritdoc />
    public void Dispose() => _monitor.Dispose();

    /// <summary>A power off reverts one time, after the settle time, and not again while the virtual machine stays off.</summary>
    [Fact]
    public async Task RevertsOnceAfterPowerOff()
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running);
        await See(VmState.ShuttingDown);
        await See(VmState.Off);
        Assert.Empty(_snapshots.Log);
        Assert.True(_monitor.IsHolding(Host, Vm));

        await See(VmState.Off);
        await See(VmState.Off);

        Assert.Equal(new[] { "apply:" + _clean }, _snapshots.Log);
        Assert.False(_monitor.IsHolding(Host, Vm));
        Assert.Empty(_questions);
        Assert.False(Assert.Single(_results).IsError);
        Assert.False(_watch.Load(Host, Vm).WasOn);
    }

    /// <summary>A new snapshot is taken after the power off, with the time in its name.</summary>
    [Fact]
    public async Task TakesASnapshot()
    {
        Use(PowerOffAction.TakeSnapshot);
        await See(VmState.Running, VmState.Off, VmState.Off);
        Assert.Equal(new[] { "take" }, _snapshots.Log);
        Assert.StartsWith("Power off 2026-12-22 14:30", _snapshots.Snapshots[^1].Name);
    }

    /// <summary>A restart, a suspend and a resume are not a power off, and the default setting does nothing.</summary>
    [Fact]
    public async Task OtherStateChangesDoNothing()
    {
        await See(VmState.Running, VmState.Off, VmState.Off);
        Use(PowerOffAction.Revert);
        await See(VmState.Off, VmState.Off, VmState.Starting, VmState.Running, VmState.Saving, VmState.Saved, VmState.Saved, VmState.Resuming, VmState.Running, VmState.Paused, VmState.Paused);
        Assert.Empty(_snapshots.Log);
        Assert.Empty(_results);
    }

    /// <summary>A template keeps its state.</summary>
    [Fact]
    public async Task TemplateDoesNotChange()
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running);
        await See(t => t with { State = VmState.Off, IsTemplate = true });
        await See(t => t with { State = VmState.Off, IsTemplate = true });
        Assert.Empty(_snapshots.Log);
    }

    /// <summary>A virtual machine that starts again before the revert keeps its state, and the user gets a message.</summary>
    [Fact]
    public async Task RestartStopsTheRevert()
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running, VmState.Off, VmState.Running, VmState.Running);
        Assert.Empty(_snapshots.Log);
        Assert.True(Assert.Single(_results).IsError);

        await See(VmState.Off, VmState.Off);
        Assert.Single(_snapshots.Log);
    }

    /// <summary>The live state of the host is the last check: the revert does not turn off a virtual machine that the last read showed as off.</summary>
    [Fact]
    public async Task LiveStateStopsTheRevert()
    {
        Use(PowerOffAction.Revert);
        _snapshots.LiveState = VmState.Running;
        await See(VmState.Running, VmState.Off, VmState.Off, VmState.Running);
        Assert.Empty(_snapshots.Log);
    }

    /// <summary>The monitor waits while the application does a different operation.</summary>
    [Fact]
    public async Task WaitsForABusyVm()
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running, VmState.Off);
        await See(t => t with { State = VmState.Off, IsBusy = true });
        Assert.Empty(_snapshots.Log);
        await See(VmState.Off);
        Assert.Single(_snapshots.Log);
    }

    /// <summary>After an application restart, a revert for a missed power off needs an answer. "None" keeps the state and does not ask again.</summary>
    /// <param name="answer">The answer of the user.</param>
    /// <param name="reverts">The number of reverts that the test expects.</param>
    [Theory]
    [InlineData(PowerOffAction.None, 0)]
    [InlineData(PowerOffAction.Revert, 1)]
    public async Task MissedRevertAsks(PowerOffAction answer, int reverts)
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running);
        Restart();
        _answer = _ => Task.FromResult(answer);

        await See(VmState.Off, VmState.Off, VmState.Off);

        PowerOffQuestion question = Assert.Single(_questions);
        Assert.True(question.Missed);
        Assert.Equal(_clean, question.RevertTarget?.Id);
        Assert.Equal(reverts, _snapshots.Log.Count);
        Restart();
        await See(VmState.Off, VmState.Off);
        Assert.Single(_questions);
    }

    /// <summary>A missed power off takes a snapshot without a question, because a snapshot discards nothing.</summary>
    [Fact]
    public async Task MissedSnapshotIsTaken()
    {
        Use(PowerOffAction.TakeSnapshot);
        await See(VmState.Running);
        Restart();
        await See(VmState.Off, VmState.Off);
        Assert.Equal(new[] { "take" }, _snapshots.Log);
        Assert.Empty(_questions);
    }

    /// <summary>After a long time without reads (the host was not available or the computer slept), the revert asks, also when the wait had started.</summary>
    /// <param name="seenOff">True when the monitor saw the power off before the gap.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GapInTheReadsAsks(bool seenOff)
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running);
        if (seenOff)
        {
            await See(VmState.Off);
        }

        _now += TimeSpan.FromHours(1);
        await See(VmState.Off, VmState.Off);
        Assert.True(Assert.Single(_questions).Missed);
        Assert.Empty(_snapshots.Log);
    }

    /// <summary>A question that is open when the application closes is asked again at the next start.</summary>
    [Fact]
    public async Task OpenQuestionStaysAfterClose()
    {
        Use(PowerOffAction.Ask);
        TaskCompletionSource<PowerOffAction> open = AnswerLater();
        Task pending = Drive(VmState.Running, VmState.Off, VmState.Off);
        Assert.Single(_questions);
        _monitor.Dispose();
        await pending;
        Assert.True(open.Task.IsCompleted);

        Restart();
        await See(VmState.Off, VmState.Off);
        Assert.Equal(2, _questions.Count);
    }

    /// <summary>The question closes when the virtual machine starts, and a late answer does nothing. The start is not blocked.</summary>
    [Fact]
    public async Task StartCancelsTheQuestion()
    {
        Use(PowerOffAction.Ask);
        AnswerLater();
        Task pending = Drive(VmState.Running, VmState.Off, VmState.Off);
        Assert.False(_monitor.IsHolding(Host, Vm));
        await See(VmState.Running);
        await pending;
        Assert.Empty(_snapshots.Log);
        Assert.Empty(_results);
        Assert.True(_watch.Load(Host, Vm).WasOn);
    }

    /// <summary>A replicated virtual machine asks before a revert, because the power off can be for a planned failover.</summary>
    [Fact]
    public async Task ReplicatedVmAsks()
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running);
        await See(t => t with { State = VmState.Off, IsReplicated = true });
        await See(t => t with { State = VmState.Off, IsReplicated = true });
        Assert.False(Assert.Single(_questions).Missed);
        Assert.Empty(_snapshots.Log);
    }

    /// <summary>After an error, the monitor tries again. It stops with one message after the last try.</summary>
    [Fact]
    public async Task RetriesThenStops()
    {
        Use(PowerOffAction.Revert);
        _snapshots.ApplyError = "The disks merge.";
        await See(VmState.Running, VmState.Off, VmState.Off);
        Assert.Empty(_results);
        _snapshots.ApplyError = null;
        await See(VmState.Off, VmState.Off, VmState.Off);
        Assert.Single(_snapshots.Log);

        _snapshots.ApplyError = "The disks merge.";
        await See(VmState.Running);
        await See(Enumerable.Repeat(VmState.Off, 20).ToArray());
        Assert.Contains("The disks merge.", Assert.Single(_results, r => r.IsError).Text);
        Assert.False(_monitor.IsHolding(Host, Vm));
    }

    /// <summary>Without a snapshot, the revert gives an error and changes nothing.</summary>
    [Fact]
    public async Task NoSnapshotIsAnError()
    {
        Use(PowerOffAction.Revert);
        _snapshots.Snapshots.Clear();
        await See(VmState.Running, VmState.Off, VmState.Off);
        Assert.True(Assert.Single(_results).IsError);
        Assert.Empty(_snapshots.Log);
    }

    /// <summary>When the user goes to a snapshot, the virtual machine turns off, but the monitor keeps the selected state. The next power off counts again.</summary>
    [Fact]
    public async Task GoToSnapshotIsNotAPowerOff()
    {
        Use(PowerOffAction.Revert);
        await See(VmState.Running);
        _monitor.BeginReplaceState(Vm.ToLowerInvariant());
        await See(VmState.Off, VmState.Off);
        _monitor.EndReplaceState(Vm);

        // The first read after the operation can be old.
        await See(VmState.Running);
        await See(VmState.Off, VmState.Off, VmState.Off);
        Assert.Empty(_snapshots.Log);

        await See(VmState.Running, VmState.Off, VmState.Off);
        Assert.Single(_snapshots.Log);
    }

    /// <summary>
    /// Sets the setting of the virtual machine.
    /// </summary>
    /// <param name="action">The action.</param>
    private void Use(PowerOffAction action) => _settings.Save(Host, Vm, new PowerOffSettings { Action = action });

    /// <summary>Makes a new monitor with the same stores, as an application restart one hour later.</summary>
    private void Restart()
    {
        _monitor.Dispose();
        _now += TimeSpan.FromHours(1);
        _monitor = NewMonitor();
    }

    /// <summary>
    /// Makes a monitor that records the questions and the results.
    /// </summary>
    /// <returns>The monitor.</returns>
    private PowerOffMonitor NewMonitor()
    {
        var monitor = new PowerOffMonitor(_settings, _watch, (question, token) =>
        {
            _questions.Add(question);
            return _answer(token);
        }, () => _now);
        monitor.Completed += _results.Add;
        return monitor;
    }

    /// <summary>
    /// Makes the user answer only when the question closes. The dialog gives "None" then.
    /// </summary>
    /// <returns>The source of the answer.</returns>
    private TaskCompletionSource<PowerOffAction> AnswerLater()
    {
        var source = new TaskCompletionSource<PowerOffAction>();
        _answer = token =>
        {
            token.Register(() => source.TrySetResult(PowerOffAction.None));
            return source.Task;
        };
        return source;
    }

    /// <summary>
    /// Gives reads to the monitor, five seconds apart, and waits for the actions.
    /// </summary>
    /// <param name="states">The states, in order.</param>
    /// <returns>A task that completes when the actions are done.</returns>
    private Task See(params VmState[] states) => Drive(states);

    /// <summary>
    /// Gives one read to the monitor.
    /// </summary>
    /// <param name="change">Changes the usual target.</param>
    /// <returns>A task that completes when the action is done.</returns>
    private Task See(Func<PowerOffTarget, PowerOffTarget> change)
    {
        _now += TimeSpan.FromSeconds(5);
        return _monitor.ObserveAsync(new[] { change(new PowerOffTarget(Host, Vm, "Lab", VmState.Running, _snapshots)) });
    }

    /// <summary>
    /// Gives all the reads to the monitor without a wait between them, so that a test can leave a question open.
    /// </summary>
    /// <param name="states">The states, in order.</param>
    /// <returns>A task that completes when all the actions are done.</returns>
    private Task Drive(params VmState[] states) =>
        Task.WhenAll(states.Select(state => See(t => t with { State = state })).ToList());
}
