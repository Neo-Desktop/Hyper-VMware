using HyperVmware.Models.Snapshots;
using Xunit;

namespace HyperVmware.AutoProtect.Tests;

/// <summary>
/// Tests of <see cref="AutoProtectRules"/>.
/// </summary>
public sealed class AutoProtectRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0);

    private static readonly AutoProtectSettings Hourly = new() { Enabled = true, Interval = AutoProtectInterval.Hourly, MaxSnapshots = 3 };

    /// <summary>
    /// Makes a snapshot.
    /// </summary>
    /// <param name="minutesAgo">The age in minutes.</param>
    /// <param name="auto">True for an AutoProtect snapshot.</param>
    /// <param name="kind">The checkpoint type.</param>
    /// <returns>The snapshot.</returns>
    private static VmSnapshot Snap(int minutesAgo, bool auto, SnapshotKind kind = SnapshotKind.Standard) => new(
        Guid.NewGuid().ToString(),
        null,
        $"S{minutesAgo}",
        auto ? AutoProtectRules.Marker + "\nx" : "notes",
        Now.AddMinutes(-minutesAgo),
        kind);

    /// <summary>The intervals give 30 minutes, 1 hour and 1 day.</summary>
    [Fact]
    public void PeriodsAreCorrect()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), AutoProtectRules.PeriodOf(AutoProtectInterval.HalfHourly));
        Assert.Equal(TimeSpan.FromHours(1), AutoProtectRules.PeriodOf(AutoProtectInterval.Hourly));
        Assert.Equal(TimeSpan.FromDays(1), AutoProtectRules.PeriodOf(AutoProtectInterval.Daily));
    }

    /// <summary>The default settings are off, daily, keep 3, as in VMware Workstation.</summary>
    [Fact]
    public void DefaultsAreOffDailyThree()
    {
        AutoProtectSettings off = AutoProtectSettings.Off;
        Assert.False(off.Enabled);
        Assert.Equal(AutoProtectInterval.Daily, off.Interval);
        Assert.Equal(3, off.MaxSnapshots);
        Assert.Equal("Off", AutoProtectRules.Summary(off));
        Assert.Equal("Hourly, keep 3", AutoProtectRules.Summary(Hourly));
    }

    /// <summary>The maximum must be from 1 to 49.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(49, true)]
    [InlineData(50, false)]
    public void ValidateChecksTheMaximum(int max, bool valid)
    {
        Assert.Equal(valid, AutoProtectRules.Validate(Hourly with { MaxSnapshots = max }) is null);
    }

    /// <summary>Only a standard checkpoint whose description starts with the marker is an AutoProtect snapshot.</summary>
    [Fact]
    public void MarkerFindsAutoProtectSnapshots()
    {
        Assert.True(AutoProtectRules.IsAutoProtect(Snap(0, auto: true)));
        Assert.False(AutoProtectRules.IsAutoProtect(Snap(0, auto: false)));
        Assert.False(AutoProtectRules.IsAutoProtect(Snap(0, auto: true, SnapshotKind.Recovery)));
        Assert.False(AutoProtectRules.IsAutoProtect(Snap(0, auto: false) with { Notes = "see " + AutoProtectRules.Marker }));
        Assert.StartsWith(AutoProtectRules.Marker, AutoProtectRules.MakeNotes(Hourly), StringComparison.Ordinal);
        Assert.Equal("AutoProtect 2026-12-19 12:00", AutoProtectRules.MakeName(Now));
    }

    /// <summary>When AutoProtect is off, the plan is empty.</summary>
    [Fact]
    public void OffGivesEmptyPlan()
    {
        AutoProtectPlan plan = AutoProtectRules.Plan(AutoProtectSettings.Off, Array.Empty<VmSnapshot>(), Now);
        Assert.True(plan.IsEmpty);
        Assert.Equal(DateTime.MaxValue, plan.NextDue);
    }

    /// <summary>Without an AutoProtect snapshot, the first one is due at once. User snapshots do not count.</summary>
    [Fact]
    public void FirstSnapshotIsDueAtOnce()
    {
        AutoProtectPlan plan = AutoProtectRules.Plan(Hourly, new[] { Snap(1, auto: false) }, Now);
        Assert.True(plan.Take);
        Assert.Empty(plan.DeleteIds);
        Assert.Equal(Now.AddHours(1), plan.NextDue);
    }

    /// <summary>A snapshot is not due before the interval ends, and is due when it ends.</summary>
    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(600, true)]
    public void DueAfterTheInterval(int minutesAgo, bool due)
    {
        AutoProtectPlan plan = AutoProtectRules.Plan(Hourly, new[] { Snap(minutesAgo, auto: true) }, Now);
        Assert.Equal(due, plan.Take);
        if (!due)
        {
            Assert.Equal(Now.AddMinutes(60 - minutesAgo), plan.NextDue);
        }
    }

    /// <summary>With the maximum reached, the plan deletes the oldest AutoProtect snapshots and keeps the user snapshots.</summary>
    [Fact]
    public void DeletesTheOldestAboveTheMaximum()
    {
        VmSnapshot user = Snap(500, auto: false);
        VmSnapshot a1 = Snap(400, auto: true);
        VmSnapshot a2 = Snap(300, auto: true);
        VmSnapshot a3 = Snap(200, auto: true);
        VmSnapshot a4 = Snap(100, auto: true);

        AutoProtectPlan plan = AutoProtectRules.Plan(Hourly, new[] { a3, user, a1, a4, a2 }, Now);

        Assert.True(plan.Take);
        Assert.False(plan.DeleteFirst);
        Assert.Equal(new[] { a1.Id, a2.Id }, plan.DeleteIds);
    }

    /// <summary>When the virtual machine has 50 checkpoints, the plan deletes first. Without AutoProtect snapshots to delete, it does nothing.</summary>
    [Fact]
    public void HostLimitDeletesFirstOrWaits()
    {
        var list = Enumerable.Range(100, 49).Select(m => Snap(m, auto: false)).Append(Snap(99, auto: true)).ToList();
        AutoProtectPlan plan = AutoProtectRules.Plan(Hourly with { MaxSnapshots = 1 }, list, Now);
        Assert.True(plan.Take);
        Assert.True(plan.DeleteFirst);
        Assert.Single(plan.DeleteIds);

        var users = Enumerable.Range(100, 50).Select(m => Snap(m, auto: false)).ToList();
        AutoProtectPlan blocked = AutoProtectRules.Plan(Hourly, users, Now);
        Assert.True(blocked.IsEmpty);
        Assert.Equal(Now.AddHours(1), blocked.NextDue);
    }

    /// <summary>A snapshot time after now (a fast host clock) uses the time of this process.</summary>
    [Fact]
    public void FutureHostTimeUsesTheTimeOfThisProcess()
    {
        VmSnapshot future = Snap(-120, auto: true);
        Assert.False(AutoProtectRules.Plan(Hourly, new[] { future }, Now).Take);
        Assert.False(AutoProtectRules.Plan(Hourly, new[] { future }, Now, Now.AddMinutes(-30)).Take);
        Assert.True(AutoProtectRules.Plan(Hourly, new[] { future }, Now, Now.AddMinutes(-60)).Take);
    }
}
