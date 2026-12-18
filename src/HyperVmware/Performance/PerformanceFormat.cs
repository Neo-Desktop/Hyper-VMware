using System.Globalization;

namespace HyperVmware.Performance;

/// <summary>
/// Changes performance values to short texts, and finds the scale of a graph.
/// </summary>
public static class PerformanceFormat
{
    private static readonly string[] RateUnits = ["B/s", "KB/s", "MB/s", "GB/s"];

    /// <summary>
    /// Gives a data rate as text, for example "0 B/s", "512 B/s", "12.3 KB/s" or "4.5 MB/s". The units use 1024.
    /// </summary>
    /// <param name="bytesPerSecond">The rate in bytes for each second.</param>
    /// <returns>The text.</returns>
    public static string Rate(double bytesPerSecond)
    {
        double value = double.IsFinite(bytesPerSecond) && bytesPerSecond > 0 ? bytesPerSecond : 0;
        int unit = 0;
        while (value >= 1024 && unit < RateUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        string number = unit == 0 || value >= 100
            ? Math.Round(value).ToString("0", CultureInfo.CurrentCulture)
            : value.ToString("0.#", CultureInfo.CurrentCulture);
        return $"{number} {RateUnits[unit]}";
    }

    /// <summary>
    /// Gives a memory size in megabytes as text, for example "512 MB" or "3.5 GB".
    /// </summary>
    /// <param name="megabytes">The size in megabytes.</param>
    /// <returns>The text.</returns>
    public static string Memory(double megabytes)
    {
        double value = double.IsFinite(megabytes) && megabytes > 0 ? megabytes : 0;
        return value >= 1024
            ? $"{(value / 1024).ToString("0.#", CultureInfo.CurrentCulture)} GB"
            : $"{Math.Round(value).ToString("0", CultureInfo.CurrentCulture)} MB";
    }

    /// <summary>
    /// Gives a percent value as text, for example "37%". The value is limited to 0 through 100.
    /// </summary>
    /// <param name="percent">The value.</param>
    /// <returns>The text.</returns>
    public static string Percent(double percent)
    {
        double value = double.IsFinite(percent) ? Math.Clamp(percent, 0, 100) : 0;
        return $"{Math.Round(value).ToString("0", CultureInfo.CurrentCulture)}%";
    }

    /// <summary>
    /// Finds the top of the scale of a graph: the smallest value of the series 1, 2, 5, 10, 20, 50, ...
    /// that is equal to or more than <paramref name="max"/>, and not less than <paramref name="floor"/>.
    /// A round top keeps the graph steady when the values change a little.
    /// </summary>
    /// <param name="max">The largest value in the graph.</param>
    /// <param name="floor">The smallest top. It must be more than zero.</param>
    /// <returns>The top of the scale.</returns>
    public static double NiceCeiling(double max, double floor)
    {
        double target = double.IsFinite(max) && max > floor ? max : floor;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(target)));
        foreach (double step in (ReadOnlySpan<double>)[1, 2, 5, 10])
        {
            double candidate = step * magnitude;
            if (candidate >= target * (1 - 1e-12))
            {
                return candidate;
            }
        }

        return 10 * magnitude;
    }
}
