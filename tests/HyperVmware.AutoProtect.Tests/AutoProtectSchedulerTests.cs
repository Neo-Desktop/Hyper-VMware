using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;
using Xunit;

namespace HyperVmware.AutoProtect.Tests;

/// <summary>
/// Tests of <see cref="AutoProtectScheduler"/> with a fake snapshot service and a clock that the tests set.
/// </summary>
public sealed class AutoProtectSchedulerTests
{
    private const string Host = "HV-01";
    private static readonly string VmId = Guid.NewGuid().ToString();

    private DateTime _now = new(2026, 12, 19, 8, 0, 0);
    private readonly MemoryAutoProtectStore _store = new();
    private readonly FakeSnapshotService _service;
    private readonly AutoProtectScheduler _scheduler;

    /// <summary>
    /// Makes the scheduler, the store and the service with the same clock.
    /// </summary>
    public AutoProtectSchedulerTests()
    {
        _service = new FakeSnapshotService(() => _now);
        _scheduler = new AutoProtectScheduler(_store, () => _now);
    }

    /// <summary>The virtual machine as a target.</summary>
    private AutoProtectTarget[] Targets => new[] { new AutoProtectTarget(Host, VmId, "Web", _service) };

    /// <summary>
    /// Turns AutoProtect on for the virtual machine.
    /// </summary>
    /// <param name="interval">The interval.</param>
    /// <param name="max">The maximum to keep.</param>
    private void Enable(AutoProtectInterval interval = AutoProtectInterval.Hourly, int max = 3) =>
        _store.Save(Host, VmId, new AutoProtectSettings { Enabled = true, Interval = interval, MaxSnapshots = max });

    /// <summary>Without settings, the scheduler does not read the host.</summary>
    [Fact]
    public async Task OffDoesNothing()
    {
        Assert.Empty(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
        Assert.Equal(0, _service.Reads);
    }

    /// <summary>For a template, the scheduler does not read the host, take or delete, also when AutoProtect is on.</summary>
    [Fact]
    public async Task TemplateDoesNothing()
    {
        Enable();
        var template = new[] { new AutoProtectTarget(Host, VmId, "Web", _service, IsTemplate: true) };
        Assert.Empty(await _scheduler.RunDueAsync(template, TestContext.Current.CancellationToken));
        Assert.Equal(0, _service.Reads);
        Assert.Empty(_service.Snapshots);
        Assert.Null(_scheduler.NextDue(Host, VmId));
    }

    /// <summary>The first tick takes a snapshot. The next ticks in the interval do not read the host again.</summary>
    [Fact]
    public async Task TakesAtOnceThenWaitsWithoutQueries()
    {
        Enable();
        AutoProtectResult result = Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
        Assert.True(result.Taken);
        Assert.Null(result.Error);
        Assert.True(AutoProtectRules.IsAutoProtect(Assert.Single(_service.Snapshots)));

        for (int minute = 1; minute < 60; minute++)
        {
            _now = _now.AddMinutes(1);
            Assert.Empty(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
        }

        Assert.Equal(1, _service.Reads);
        Assert.Equal(_now.AddMinutes(1), _scheduler.NextDue(Host, VmId));

        _now = _now.AddMinutes(1);
        Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
        Assert.Equal(2, _service.Snapshots.Count);
    }

    /// <summary>The scheduler keeps the maximum: it takes first and then deletes the oldest AutoProtect snapshot.</summary>
    [Fact]
    public async Task KeepsTheMaximumAndTheUserSnapshots()
    {
        Enable(max: 2);
        _service.Add("Before update", _now.AddDays(-1), auto: false);
        string oldest = _service.Add("AutoProtect old", _now.AddHours(-3), auto: true);
        _service.Add("AutoProtect newer", _now.AddHours(-2), auto: true);

        AutoProtectResult result = Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));

        Assert.Equal(1, result.Deleted);
        Assert.Equal(new[] { "take", "delete:" + oldest }, _service.Log);
        Assert.Equal(2, _service.Snapshots.Count(AutoProtectRules.IsAutoProtect));
        Assert.Contains(_service.Snapshots, s => s.Name == "Before update");
    }

    /// <summary>A change of the settings takes effect at the next tick, without waiting for the old due time.</summary>
    [Fact]
    public async Task SettingsChangeIsReadAtTheNextTick()
    {
        Enable(AutoProtectInterval.Daily);
        await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken);
        _now = _now.AddMinutes(31);
        Assert.Empty(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));

        Enable(AutoProtectInterval.HalfHourly);
        Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
    }

    /// <summary>After an error, the scheduler reports it and waits the retry delay before it tries again.</summary>
    [Fact]
    public async Task ErrorIsReportedAndRetriedLater()
    {
        Enable();
        _service.TakeError = "Checkpoints are disabled.";
        AutoProtectResult failed = Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
        Assert.False(failed.Taken);
        Assert.Contains("disabled", failed.Error, StringComparison.Ordinal);

        _service.TakeError = null;
        _now = _now.AddMinutes(5);
        Assert.Empty(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));

        _now = _now + AutoProtectScheduler.RetryDelay;
        Assert.True(Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken)).Taken);
    }

    /// <summary>When a delete fails after the take, the result has the new snapshot and the error.</summary>
    [Fact]
    public async Task DeleteErrorKeepsTheNewSnapshot()
    {
        Enable(max: 1);
        _service.Add("AutoProtect old", _now.AddHours(-2), auto: true);
        _service.DeleteError = "The merge is in progress.";

        AutoProtectResult result = Assert.Single(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));

        Assert.True(result.Taken);
        Assert.NotNull(result.Error);
        Assert.Equal(2, _service.Snapshots.Count);
    }

    /// <summary>A second call while a call runs does nothing.</summary>
    [Fact]
    public async Task OverlappingCallDoesNothing()
    {
        Enable();
        var gate = new TaskCompletionSource();
        IEnumerable<AutoProtectTarget> Slow()
        {
            gate.Task.Wait();
            yield return Targets[0];
        }

        Task<IReadOnlyList<AutoProtectResult>> first = Task.Run(() => _scheduler.RunDueAsync(Slow()));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Empty(await _scheduler.RunDueAsync(Targets, TestContext.Current.CancellationToken));
        gate.SetResult();
        Assert.Single(await first);
    }
}
