using HyperVmware.Performance;
using Xunit;

namespace HyperVmware.Performance.Tests;

/// <summary>
/// Tests for the ring buffer of performance values.
/// </summary>
public class PerformanceHistoryTests
{
    /// <summary>
    /// Makes sure that the values stay in order, oldest first, before the buffer is full.
    /// </summary>
    [Fact]
    public void KeepsOrderBeforeFull()
    {
        var history = new PerformanceHistory(4);
        history.Add(1);
        history.Add(2);
        history.Add(3);

        Assert.Equal(3, history.Count);
        Assert.Equal(new[] { 1.0, 2, 3 }, Values(history));
        Assert.Equal(3, history.Latest);
    }

    /// <summary>
    /// Makes sure that a full buffer drops the oldest value, and that the order stays correct after many wraps.
    /// </summary>
    [Fact]
    public void DropsOldestWhenFull()
    {
        var history = new PerformanceHistory(3);
        for (int i = 1; i <= 10; i++)
        {
            history.Add(i);
        }

        Assert.Equal(3, history.Count);
        Assert.Equal(new[] { 8.0, 9, 10 }, Values(history));
        Assert.Equal(10, history.Max());
    }

    /// <summary>
    /// Makes sure that a value that is not a finite positive number is kept as zero.
    /// </summary>
    [Fact]
    public void CleansBadValues()
    {
        var history = new PerformanceHistory(4);
        history.Add(double.NaN);
        history.Add(double.PositiveInfinity);
        history.Add(-5);

        Assert.Equal(new[] { 0.0, 0, 0 }, Values(history));
    }

    /// <summary>
    /// Makes sure that the maximum is found after a wrap, and that clear empties the buffer.
    /// </summary>
    [Fact]
    public void MaxAndClear()
    {
        var history = new PerformanceHistory(3);
        history.Add(50);
        history.Add(5);
        history.Add(6);
        history.Add(7);
        Assert.Equal(7, history.Max());

        history.Clear();
        Assert.Equal(0, history.Count);
        Assert.Equal(0, history.Latest);
        Assert.Equal(0, history.Max());
    }

    /// <summary>
    /// Makes sure that a position outside the history and a too small capacity are refused.
    /// </summary>
    [Fact]
    public void RefusesBadArguments()
    {
        var history = new PerformanceHistory(2);
        history.Add(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => history[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => history[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => new PerformanceHistory(1));
    }

    /// <summary>
    /// Copies the values of a history to an array, oldest first.
    /// </summary>
    /// <param name="history">The history.</param>
    /// <returns>The values.</returns>
    private static double[] Values(PerformanceHistory history) =>
        Enumerable.Range(0, history.Count).Select(i => history[i]).ToArray();
}
