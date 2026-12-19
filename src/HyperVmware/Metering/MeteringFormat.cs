using System.Globalization;
using HyperVmware.Performance;

namespace HyperVmware.Metering;

/// <summary>
/// Changes resource metering values to texts for the Resource Metering dialog.
/// </summary>
public static class MeteringFormat
{
    /// <summary>The text for a value that the host does not give.</summary>
    public const string NoValue = "—";

    /// <summary>
    /// Gives a processor speed as text, for example "850 MHz" or "2.4 GHz".
    /// </summary>
    /// <param name="mhz">The speed in megahertz, or null.</param>
    /// <returns>The text.</returns>
    public static string Mhz(double? mhz) => mhz switch
    {
        null => NoValue,
        >= 1000 => $"{(mhz.Value / 1000).ToString("0.#", CultureInfo.CurrentCulture)} GHz",
        _ => $"{Math.Round(Math.Max(0, mhz.Value)).ToString("0", CultureInfo.CurrentCulture)} MHz",
    };

    /// <summary>
    /// Gives a size in megabytes as text, for example "512 MB" or "3.5 GB". It uses the same rules as the performance graphs.
    /// </summary>
    /// <param name="megabytes">The size in megabytes, or null.</param>
    /// <returns>The text.</returns>
    public static string Megabytes(double? megabytes) => megabytes is { } value ? PerformanceFormat.Memory(value) : NoValue;

    /// <summary>
    /// Gives an operation rate as text, for example "120 IOPS".
    /// </summary>
    /// <param name="iops">The operations for each second, or null.</param>
    /// <returns>The text.</returns>
    public static string Iops(double? iops) =>
        iops is { } value ? $"{Math.Round(Math.Max(0, value)).ToString("N0", CultureInfo.CurrentCulture)} IOPS" : NoValue;

    /// <summary>
    /// Gives a duration as text, for example "3 days 4 hours", "2 hours 5 minutes" or "less than 1 minute".
    /// </summary>
    /// <param name="duration">The duration, or null.</param>
    /// <returns>The text.</returns>
    public static string Duration(TimeSpan? duration)
    {
        if (duration is not { } d || d < TimeSpan.Zero)
        {
            return NoValue;
        }

        static string Unit(int n, string name) => n == 1 ? $"1 {name}" : $"{n} {name}s";

        if (d.TotalDays >= 1)
        {
            return d.Hours == 0 ? Unit((int)d.TotalDays, "day") : $"{Unit((int)d.TotalDays, "day")} {Unit(d.Hours, "hour")}";
        }

        if (d.TotalHours >= 1)
        {
            return d.Minutes == 0 ? Unit(d.Hours, "hour") : $"{Unit(d.Hours, "hour")} {Unit(d.Minutes, "minute")}";
        }

        return d.TotalMinutes >= 1 ? Unit(d.Minutes, "minute") : "less than 1 minute";
    }

    /// <summary>
    /// Gives the rows of the value table of a report: a label and a value text for each value.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <returns>The rows, in the order that the dialog shows them.</returns>
    public static IReadOnlyList<KeyValuePair<string, string>> Rows(VmMeteringReport report) => new KeyValuePair<string, string>[]
    {
        new("Average processor use", Mhz(report.AverageCpuMhz)),
        new("Average memory", Megabytes(report.AverageMemoryMegabytes)),
        new("Minimum memory", Megabytes(report.MinimumMemoryMegabytes)),
        new("Maximum memory", Megabytes(report.MaximumMemoryMegabytes)),
        new("Total disk allocation", Megabytes(report.TotalDiskMegabytes)),
        new("Disk data read", Megabytes(report.DiskReadMegabytes)),
        new("Disk data written", Megabytes(report.DiskWrittenMegabytes)),
        new("Average disk operations", Iops(report.AverageNormalizedIops)),
        new("Network data received", report.Network.Count == 0 ? NoValue : Megabytes(report.TotalInboundMegabytes)),
        new("Network data sent", report.Network.Count == 0 ? NoValue : Megabytes(report.TotalOutboundMegabytes)),
    };
}
