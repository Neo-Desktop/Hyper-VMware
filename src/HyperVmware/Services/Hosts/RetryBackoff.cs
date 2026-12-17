namespace HyperVmware.Services.Hosts;

/// <summary>
/// Calculates when to try a failed host connection again. The wait starts at <see cref="MinDelay"/>
/// and doubles after each failure, up to <see cref="MaxDelay"/>. Thus, a host that is off does not
/// slow the refresh of the other hosts.
/// </summary>
public sealed class RetryBackoff
{
    /// <summary>
    /// Makes a back-off calculator.
    /// </summary>
    /// <param name="minDelay">The wait after the first failure.</param>
    /// <param name="maxDelay">The longest wait.</param>
    public RetryBackoff(TimeSpan minDelay, TimeSpan maxDelay)
    {
        if (minDelay <= TimeSpan.Zero || maxDelay < minDelay)
        {
            throw new ArgumentOutOfRangeException(nameof(minDelay), "The delays must be positive, and the maximum must not be less than the minimum.");
        }

        MinDelay = minDelay;
        MaxDelay = maxDelay;
    }

    /// <summary>The wait after the first failure.</summary>
    public TimeSpan MinDelay { get; }

    /// <summary>The longest wait.</summary>
    public TimeSpan MaxDelay { get; }

    /// <summary>The number of failures since the last success.</summary>
    public int Failures { get; private set; }

    /// <summary>The time of the next try (UTC). <see cref="DateTime.MinValue"/> when a try is possible now.</summary>
    public DateTime NextTryUtc { get; private set; } = DateTime.MinValue;

    /// <summary>
    /// Gives true when the next try is possible at a time.
    /// </summary>
    /// <param name="nowUtc">The current time (UTC).</param>
    /// <returns>True when the wait is complete.</returns>
    public bool IsDue(DateTime nowUtc) => nowUtc >= NextTryUtc;

    /// <summary>
    /// Records a failure and sets the time of the next try.
    /// </summary>
    /// <param name="nowUtc">The time of the failure (UTC).</param>
    /// <returns>The wait until the next try.</returns>
    public TimeSpan RecordFailure(DateTime nowUtc)
    {
        Failures++;

        // Shift by at most 30 places. A larger shift overflows, and the maximum applies before that.
        int shift = Math.Min(Failures - 1, 30);
        long ticks = MinDelay.Ticks << shift;
        TimeSpan delay = ticks <= 0 || ticks > MaxDelay.Ticks ? MaxDelay : TimeSpan.FromTicks(ticks);
        NextTryUtc = nowUtc + delay;
        return delay;
    }

    /// <summary>
    /// Records a success. The next failure starts again at <see cref="MinDelay"/>.
    /// </summary>
    public void Reset()
    {
        Failures = 0;
        NextTryUtc = DateTime.MinValue;
    }
}
