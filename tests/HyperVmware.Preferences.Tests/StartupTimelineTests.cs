using HyperVmware.Startup;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="StartupTimeline"/>: the recorded startup steps and their text.
/// </summary>
public sealed class StartupTimelineTests
{
    /// <summary>
    /// The steps keep their order and the time of the clock.
    /// </summary>
    [Fact]
    public void Mark_RecordsStepsInOrder()
    {
        var now = TimeSpan.FromMilliseconds(100);
        var timeline = new StartupTimeline(() => now);

        timeline.Mark("First");
        now = TimeSpan.FromMilliseconds(350);
        timeline.Mark("Second");

        Assert.Equal(["First", "Second"], timeline.Marks.Select(m => m.Step));
        Assert.Equal(TimeSpan.FromMilliseconds(350), timeline.Marks[1].At);
    }

    /// <summary>
    /// The text has one line for each step, with the time since the process start and the duration of the step.
    /// </summary>
    [Fact]
    public void Format_GivesTimeAndDuration()
    {
        var now = TimeSpan.FromMilliseconds(100);
        var timeline = new StartupTimeline(() => now);
        timeline.Mark("Checks");
        now = TimeSpan.FromMilliseconds(350);
        timeline.Mark("Window");

        string[] lines = timeline.Format().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.Equal("     100 ms  (+   100 ms)  Checks", lines[0]);
        Assert.Equal("     350 ms  (+   250 ms)  Window", lines[1]);
    }

    /// <summary>
    /// The default clock measures from the start of the process, so the first step is not before zero.
    /// </summary>
    [Fact]
    public void DefaultClock_IsNotNegative()
    {
        var timeline = new StartupTimeline();

        timeline.Mark("Now");

        Assert.True(timeline.Marks[0].At >= TimeSpan.Zero);
    }
}
