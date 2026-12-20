using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace HyperVmware.Startup;

/// <summary>
/// Records the time of each startup step, from the start of the process.
/// With <c>--startup-trace</c>, the application writes the steps to a log file, so that you can find the slow steps.
/// This class does not use WPF or Windows APIs, so that the unit tests can run on Linux.
/// </summary>
public sealed class StartupTimeline
{
    private readonly List<(string Step, TimeSpan At)> _marks = [];
    private readonly Func<TimeSpan> _clock;

    /// <summary>
    /// Makes a timeline that measures from the start of this process.
    /// </summary>
    public StartupTimeline()
        : this(ProcessClock())
    {
    }

    /// <summary>
    /// Makes a timeline with a given clock. The unit tests use this constructor.
    /// </summary>
    /// <param name="clock">Gives the time since the start of the process.</param>
    public StartupTimeline(Func<TimeSpan> clock)
    {
        _clock = clock;
    }

    /// <summary>The recorded steps, in order, with the time since the start of the process.</summary>
    public IReadOnlyList<(string Step, TimeSpan At)> Marks => _marks;

    /// <summary>
    /// Records the end of a step.
    /// </summary>
    /// <param name="step">The name of the step.</param>
    public void Mark(string step) => _marks.Add((step, _clock()));

    /// <summary>
    /// Gives the steps as text: one line for each step, with the time since the process start and the duration of the step.
    /// </summary>
    /// <returns>The text.</returns>
    public string Format()
    {
        var text = new StringBuilder();
        TimeSpan previous = TimeSpan.Zero;
        foreach ((string step, TimeSpan at) in _marks)
        {
            text.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{at.TotalMilliseconds,8:F0} ms  (+{(at - previous).TotalMilliseconds,6:F0} ms)  {step}"));
            previous = at;
        }

        return text.ToString();
    }

    /// <summary>
    /// Gives a clock that measures from the start of this process. When the start time is not available,
    /// the clock measures from the first call.
    /// </summary>
    /// <returns>The clock.</returns>
    private static Func<TimeSpan> ProcessClock()
    {
        long now = Stopwatch.GetTimestamp();
        TimeSpan sinceStart;
        try
        {
            using Process process = Process.GetCurrentProcess();
            sinceStart = DateTime.Now - process.StartTime;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            sinceStart = TimeSpan.Zero;
        }

        return () => sinceStart + Stopwatch.GetElapsedTime(now);
    }
}
