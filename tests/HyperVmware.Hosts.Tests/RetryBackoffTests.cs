using HyperVmware.Services.Hosts;
using Xunit;

namespace HyperVmware.Hosts.Tests;

/// <summary>
/// Tests for the wait between the tries of a failed host.
/// </summary>
public class RetryBackoffTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Makes sure that the wait doubles after each failure and stops at the maximum.
    /// </summary>
    [Fact]
    public void WaitDoublesUpToMaximum()
    {
        var backoff = new RetryBackoff(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(5));
        int[] expected = { 10, 20, 40, 80, 160, 300, 300 };
        foreach (int seconds in expected)
        {
            Assert.Equal(TimeSpan.FromSeconds(seconds), backoff.RecordFailure(Now));
        }

        Assert.Equal(expected.Length, backoff.Failures);
    }

    /// <summary>
    /// Makes sure that many failures do not overflow the wait.
    /// </summary>
    [Fact]
    public void ManyFailuresStayAtMaximum()
    {
        var backoff = new RetryBackoff(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(5));
        for (int i = 0; i < 200; i++)
        {
            Assert.InRange(backoff.RecordFailure(Now), TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(5));
        }
    }

    /// <summary>
    /// Makes sure that a try is due only after the wait, and at once after a reset.
    /// </summary>
    [Fact]
    public void IsDueAfterWaitAndAfterReset()
    {
        var backoff = new RetryBackoff(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(5));
        Assert.True(backoff.IsDue(Now));

        backoff.RecordFailure(Now);
        Assert.False(backoff.IsDue(Now.AddSeconds(9)));
        Assert.True(backoff.IsDue(Now.AddSeconds(10)));

        backoff.Reset();
        Assert.True(backoff.IsDue(Now));
        Assert.Equal(TimeSpan.FromSeconds(10), backoff.RecordFailure(Now));
    }

    /// <summary>
    /// Makes sure that bad delays are refused.
    /// </summary>
    [Fact]
    public void BadDelaysAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryBackoff(TimeSpan.Zero, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryBackoff(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
    }
}
