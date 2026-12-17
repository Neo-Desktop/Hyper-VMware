using HyperVmware.Displays;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="DisplayRect"/>.
/// </summary>
public class DisplayRectTests
{
    /// <summary>
    /// Makes sure that the union contains both rectangles and that an empty rectangle has no effect.
    /// </summary>
    [Fact]
    public void Union_ContainsBothRectangles()
    {
        var a = new DisplayRect(-1920, 0, 1920, 1080);
        var b = new DisplayRect(0, -200, 2560, 1440);

        Assert.Equal(DisplayRect.FromEdges(-1920, -200, 2560, 1240), a.Union(b));
        Assert.Equal(a, a.Union(default));
        Assert.Equal(a, default(DisplayRect).Union(a));
    }

    /// <summary>
    /// Makes sure that rectangles with a shared edge or an overlap touch, and that other rectangles do not.
    /// </summary>
    /// <param name="x">The left edge of the second rectangle.</param>
    /// <param name="y">The top edge of the second rectangle.</param>
    /// <param name="expected">True when the rectangles must touch.</param>
    [Theory]
    [InlineData(100, 0, true)]      // Shared right edge.
    [InlineData(-100, 50, true)]    // Shared left edge, with a vertical offset.
    [InlineData(0, 100, true)]      // Shared bottom edge.
    [InlineData(50, 50, true)]      // Overlap.
    [InlineData(100, 100, false)]   // Only a corner.
    [InlineData(101, 0, false)]     // A gap of one pixel.
    [InlineData(0, -101, false)]    // A gap above.
    public void Touches_SharedEdgeOrOverlap(int x, int y, bool expected)
    {
        var a = new DisplayRect(0, 0, 100, 100);
        var b = new DisplayRect(x, y, 100, 100);

        Assert.Equal(expected, a.Touches(b));
        Assert.Equal(expected, b.Touches(a));
    }

    /// <summary>
    /// Makes sure that the center distance compares correctly, also for rectangles with an odd size.
    /// </summary>
    [Fact]
    public void CenterDistanceSquared_OrdersByDistance()
    {
        var origin = new DisplayRect(0, 0, 101, 101);
        var near = new DisplayRect(101, 0, 101, 101);
        var far = new DisplayRect(303, 0, 101, 101);

        Assert.Equal(0, origin.CenterDistanceSquared(origin));
        Assert.True(origin.CenterDistanceSquared(near) < origin.CenterDistanceSquared(far));
        Assert.Equal(origin.CenterDistanceSquared(near), near.CenterDistanceSquared(origin));
    }
}
