using HyperVmware.Library;
using HyperVmware.Models;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the schedule that tells which thumbnails of the running virtual machines get a new picture.
/// </summary>
public sealed class ThumbnailScheduleTests
{
    private static readonly DateTime Start = new(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The virtual machines without a picture come first, in the order of the bar, up to the budget.
    /// </summary>
    [Fact]
    public void Due_NewPicturesFirstUpToBudget()
    {
        var schedule = new ThumbnailSchedule(TimeSpan.FromSeconds(4), budget: 2);
        Assert.Equal(new[] { "a", "b" }, schedule.Due(new[] { "a", "b", "c" }, Start));
    }

    /// <summary>
    /// A picture is not taken again before the interval. After the interval the oldest picture comes first.
    /// </summary>
    [Fact]
    public void Due_OldestFirstAfterInterval()
    {
        var schedule = new ThumbnailSchedule(TimeSpan.FromSeconds(4), budget: 2);
        string[] ids = { "a", "b", "c" };
        schedule.MarkTaken("a", Start);
        schedule.MarkTaken("b", Start.AddSeconds(1));
        schedule.MarkTaken("c", Start.AddSeconds(2));

        Assert.Empty(schedule.Due(ids, Start.AddSeconds(3)));
        Assert.Equal(new[] { "a" }, schedule.Due(ids, Start.AddSeconds(4)));
        Assert.Equal(new[] { "a", "b" }, schedule.Due(ids, Start.AddSeconds(10)));
    }

    /// <summary>
    /// With more running virtual machines than the budget, each picture updates in turn.
    /// </summary>
    [Fact]
    public void Due_RotatesThroughAllMachines()
    {
        var schedule = new ThumbnailSchedule(TimeSpan.Zero, budget: 2);
        string[] ids = { "a", "b", "c", "d", "e" };
        var seen = new List<string>();
        for (int tick = 0; tick < 3; tick++)
        {
            DateTime now = Start.AddSeconds(tick);
            foreach (string id in schedule.Due(ids, now))
            {
                seen.Add(id);
                schedule.MarkTaken(id, now);
            }
        }

        Assert.Equal(new[] { "a", "b", "c", "d", "e", "a" }, seen);
    }

    /// <summary>
    /// A reset virtual machine gets a picture at the next refresh, and a virtual machine that leaves the bar is forgotten.
    /// </summary>
    [Fact]
    public void ResetAndForget()
    {
        var schedule = new ThumbnailSchedule(TimeSpan.FromMinutes(1), budget: 4);
        schedule.MarkTaken("a", Start);
        schedule.MarkTaken("b", Start);
        schedule.Reset("a");
        Assert.Equal(new[] { "a" }, schedule.Due(new[] { "a", "b" }, Start));

        // "b" leaves the bar and comes back: it has no picture time, so it gets a picture.
        schedule.MarkTaken("a", Start);
        Assert.Empty(schedule.Due(new[] { "a" }, Start));
        Assert.Equal(new[] { "b" }, schedule.Due(new[] { "a", "b" }, Start));
    }

    /// <summary>
    /// The bar shows the running and paused virtual machines and the ones that change from or to these states.
    /// It does not show the virtual machines that are off or suspended.
    /// </summary>
    [Fact]
    public void IsPoweredOn_SelectsBarStates()
    {
        VmState[] on = { VmState.Running, VmState.Paused, VmState.Starting, VmState.Resuming, VmState.Pausing, VmState.Saving, VmState.ShuttingDown, VmState.Stopping };
        foreach (VmState state in Enum.GetValues<VmState>())
        {
            Assert.Equal(on.Contains(state), VmPowerRules.IsPoweredOn(state));
        }
    }
}
