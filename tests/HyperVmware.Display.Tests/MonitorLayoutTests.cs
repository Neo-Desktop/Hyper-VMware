using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="MonitorLayout"/>.
/// </summary>
public class MonitorLayoutTests
{
    /// <summary>
    /// Makes sure that the layout with all monitors has the host primary monitor first, then the others from left to right.
    /// </summary>
    [Fact]
    public void AllOf_PrimaryFirstThenLeftToRight()
    {
        MonitorLayout layout = MonitorLayout.AllOf(TestMonitors.Row);

        Assert.Equal([1, 0, 2], layout.MonitorIds);
        Assert.Equal(1, layout.PrimaryId);
        Assert.True(layout.IsMultiMonitor);
        Assert.Equal("1,0,2", layout.ToSelectedMonitorsText());
    }

    /// <summary>
    /// Makes sure that a layout needs at least one monitor.
    /// </summary>
    [Fact]
    public void AllOf_ThrowsForNoMonitors()
    {
        Assert.Throws<ArgumentException>(() => MonitorLayout.AllOf([]));
    }

    /// <summary>
    /// Makes sure that the parser accepts the "SelectedMonitors" format with commas, semicolons and spaces.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The expected text after a round trip.</param>
    [Theory]
    [InlineData("0", "0")]
    [InlineData("1,0,2", "1,0,2")]
    [InlineData("2;0", "2,0")]
    [InlineData(" 3 , 1 ", "3,1")]
    public void TryParse_AcceptsCorrectText(string text, string expected)
    {
        Assert.True(MonitorLayout.TryParse(text, out MonitorLayout? layout));
        Assert.Equal(expected, layout!.ToSelectedMonitorsText());
    }

    /// <summary>
    /// Makes sure that the parser rejects empty text, negative or bad numbers, and duplicates.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("1,,2")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("a")]
    [InlineData("1,1")]
    [InlineData("1.5")]
    public void TryParse_RejectsBadText(string? text)
    {
        Assert.False(MonitorLayout.TryParse(text, out MonitorLayout? layout));
        Assert.Null(layout);
    }

    /// <summary>
    /// Makes sure that Toggle adds and removes monitors, keeps the last monitor, and moves the primary role.
    /// </summary>
    [Fact]
    public void Toggle_AddsRemovesAndKeepsLastMonitor()
    {
        MonitorLayout layout = MonitorLayout.Single(1);

        layout = layout.Toggle(2);
        Assert.Equal([1, 2], layout.MonitorIds);

        layout = layout.Toggle(1);
        Assert.Equal([2], layout.MonitorIds);
        Assert.Equal(2, layout.PrimaryId);

        Assert.Same(layout, layout.Toggle(2));
    }

    /// <summary>
    /// Makes sure that WithPrimary moves a monitor to the start, and adds it when it is not in the layout.
    /// </summary>
    [Fact]
    public void WithPrimary_MovesOrAddsMonitor()
    {
        MonitorLayout layout = MonitorLayout.AllOf(TestMonitors.Row);

        Assert.Equal([2, 1, 0], layout.WithPrimary(2).MonitorIds);
        Assert.Same(layout, layout.WithPrimary(1));
        Assert.Equal([5, 0], MonitorLayout.Single(0).WithPrimary(5).MonitorIds);
    }

    /// <summary>
    /// Makes sure that Resolve ignores monitors that are not connected, and falls back to the host primary monitor.
    /// </summary>
    [Fact]
    public void Resolve_IgnoresMissingMonitors()
    {
        Assert.True(MonitorLayout.TryParse("7,2,0", out MonitorLayout? layout));

        Assert.Equal([2, 0], layout!.Resolve(TestMonitors.Row).Select(m => m.Id));
        Assert.Equal([2, 0], layout.Normalize(TestMonitors.Row).MonitorIds);

        MonitorLayout missing = MonitorLayout.Single(9);
        Assert.Equal([1], missing.Resolve(TestMonitors.Row).Select(m => m.Id));
        Assert.Empty(missing.Resolve([]));
    }

    /// <summary>
    /// Makes sure that Normalize gives the same instance when nothing changes.
    /// </summary>
    [Fact]
    public void Normalize_KeepsInstanceWhenUsable()
    {
        MonitorLayout layout = MonitorLayout.AllOf(TestMonitors.Row);

        Assert.Same(layout, layout.Normalize(TestMonitors.Row));
    }

    /// <summary>
    /// Makes sure that the cycle adds the nearest touching monitor at each step, then goes back to one monitor.
    /// </summary>
    [Fact]
    public void Cycle_AddsNearestMonitorThenWraps()
    {
        MonitorLayout layout = MonitorLayout.Single(0);

        layout = layout.Cycle(TestMonitors.Row);
        Assert.Equal([0, 1], layout.MonitorIds);

        layout = layout.Cycle(TestMonitors.Row);
        Assert.Equal([0, 1, 2], layout.MonitorIds);

        layout = layout.Cycle(TestMonitors.Row);
        Assert.Equal([0], layout.MonitorIds);
    }

    /// <summary>
    /// Makes sure that the cycle prefers a monitor that touches the layout to a monitor that is nearer but does not touch.
    /// </summary>
    [Fact]
    public void Cycle_PrefersTouchingMonitor()
    {
        IReadOnlyList<HostMonitor> monitors =
        [
            new(0, "A", new DisplayRect(0, 0, 1000, 1000), true),
            new(1, "B", new DisplayRect(1050, 0, 100, 100), false),   // Near, but with a gap.
            new(2, "C", new DisplayRect(0, 1000, 3000, 1000), false), // Far center, but touches.
        ];

        Assert.Equal([0, 2], MonitorLayout.Single(0).Cycle(monitors).MonitorIds);
    }

    /// <summary>
    /// Makes sure that the cycle on a computer with one monitor stays on that monitor.
    /// </summary>
    [Fact]
    public void Cycle_OneMonitorStays()
    {
        Assert.Equal([0], MonitorLayout.Single(0).Cycle(TestMonitors.One).MonitorIds);
    }

    /// <summary>
    /// Makes sure that the bounding box covers each monitor.
    /// </summary>
    [Fact]
    public void BoundsOf_CoversEachMonitor()
    {
        Assert.Equal(DisplayRect.FromEdges(-1920, 0, 4480, 1440), MonitorLayout.BoundsOf(TestMonitors.Row));
        Assert.True(MonitorLayout.BoundsOf([]).IsEmpty);
    }

    /// <summary>
    /// Makes sure that the connected check finds gaps.
    /// </summary>
    [Fact]
    public void IsConnected_FindsGaps()
    {
        Assert.True(MonitorLayout.IsConnected(TestMonitors.Row));
        Assert.True(MonitorLayout.IsConnected(TestMonitors.One));
        Assert.True(MonitorLayout.IsConnected([]));
        Assert.False(MonitorLayout.IsConnected(TestMonitors.WithGap));

        // The left and right monitors of the row touch only through the center monitor.
        Assert.False(MonitorLayout.IsConnected([TestMonitors.Row[0], TestMonitors.Row[2]]));
    }

    /// <summary>
    /// Makes sure that two layouts with the same IDs in the same order are equal.
    /// </summary>
    [Fact]
    public void Equals_ComparesIdsInOrder()
    {
        Assert.True(MonitorLayout.TryParse("1,0", out MonitorLayout? a));
        Assert.True(MonitorLayout.TryParse("1;0", out MonitorLayout? b));
        Assert.True(MonitorLayout.TryParse("0,1", out MonitorLayout? c));

        Assert.Equal(a, b);
        Assert.Equal(a!.GetHashCode(), b!.GetHashCode());
        Assert.NotEqual(a, c);
    }
}
