using System.Globalization;

namespace HyperVmware.Models.Snapshots;

/// <summary>
/// The time between two AutoProtect snapshots, as in VMware Workstation.
/// </summary>
public enum AutoProtectInterval
{
    /// <summary>One snapshot each 30 minutes.</summary>
    HalfHourly,

    /// <summary>One snapshot each hour.</summary>
    Hourly,

    /// <summary>One snapshot each day.</summary>
    Daily,
}

/// <summary>
/// The AutoProtect settings of one virtual machine. AutoProtect takes a snapshot at a fixed interval while the
/// virtual machine runs and the application runs, and deletes the oldest AutoProtect snapshots above a maximum.
/// Hyper-V has no such function, so the application keeps these settings on this computer.
/// </summary>
public sealed record AutoProtectSettings
{
    /// <summary>The smallest value of <see cref="MaxSnapshots"/>.</summary>
    public const int MinKept = 1;

    /// <summary>
    /// The largest value of <see cref="MaxSnapshots"/>. Hyper-V permits 50 checkpoints for each virtual machine,
    /// and AutoProtect needs one free place to take a new snapshot before it deletes an old one.
    /// </summary>
    public const int MaxKept = 49;

    /// <summary>The settings of a virtual machine that has no saved settings: AutoProtect is off.</summary>
    public static AutoProtectSettings Off { get; } = new();

    /// <summary>True when AutoProtect takes snapshots.</summary>
    public bool Enabled { get; init; }

    /// <summary>The time between two snapshots.</summary>
    public AutoProtectInterval Interval { get; init; } = AutoProtectInterval.Daily;

    /// <summary>The most AutoProtect snapshots to keep. Snapshots that the user takes do not count.</summary>
    public int MaxSnapshots { get; init; } = 3;

    /// <summary>The time between two snapshots as a time span.</summary>
    public TimeSpan Period => AutoProtectRules.PeriodOf(Interval);
}

/// <summary>
/// What AutoProtect must do for one virtual machine now.
/// </summary>
/// <param name="Take">True when a new snapshot is due.</param>
/// <param name="DeleteFirst">
/// True when the old snapshots must be deleted before the new snapshot is taken, because the virtual machine
/// has the maximum number of checkpoints that Hyper-V permits.
/// </param>
/// <param name="DeleteIds">The AutoProtect snapshots to delete, the oldest first.</param>
/// <param name="NextDue">The time when the next snapshot is due, in local time.</param>
public sealed record AutoProtectPlan(bool Take, bool DeleteFirst, IReadOnlyList<string> DeleteIds, DateTime NextDue)
{
    /// <summary>True when there is nothing to do.</summary>
    public bool IsEmpty => !Take && DeleteIds.Count == 0;
}

/// <summary>
/// The AutoProtect rules: which snapshots AutoProtect made, when the next snapshot is due and which snapshots to delete.
/// The class has no WPF or WMI code, so the unit tests run on each platform.
/// </summary>
public static class AutoProtectRules
{
    /// <summary>
    /// The first line of the description of each AutoProtect snapshot. AutoProtect finds its snapshots with this line.
    /// When the user removes the line, the snapshot becomes a usual snapshot, and AutoProtect does not delete it.
    /// </summary>
    public const string Marker = "[AutoProtect]";

    /// <summary>The start of the name of each AutoProtect snapshot.</summary>
    public const string NamePrefix = "AutoProtect";

    /// <summary>The most checkpoints that Hyper-V permits for one virtual machine.</summary>
    public const int HostCheckpointLimit = 50;

    /// <summary>
    /// Gives the time between two snapshots.
    /// </summary>
    /// <param name="interval">The interval.</param>
    /// <returns>The time span.</returns>
    public static TimeSpan PeriodOf(AutoProtectInterval interval) => interval switch
    {
        AutoProtectInterval.HalfHourly => TimeSpan.FromMinutes(30),
        AutoProtectInterval.Hourly => TimeSpan.FromHours(1),
        _ => TimeSpan.FromDays(1),
    };

    /// <summary>
    /// Gives the display text of an interval.
    /// </summary>
    /// <param name="interval">The interval.</param>
    /// <returns>The text, for example "Hourly".</returns>
    public static string TextOf(AutoProtectInterval interval) => interval switch
    {
        AutoProtectInterval.HalfHourly => "Half-hourly",
        AutoProtectInterval.Hourly => "Hourly",
        _ => "Daily",
    };

    /// <summary>
    /// Gives the short summary of the settings, for the settings list.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The text, for example "Hourly, keep 3".</returns>
    public static string Summary(AutoProtectSettings settings) =>
        settings.Enabled ? $"{TextOf(settings.Interval)}, keep {settings.MaxSnapshots}" : "Off";

    /// <summary>
    /// Checks the settings.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The error message, or null when the settings are correct.</returns>
    public static string? Validate(AutoProtectSettings settings)
    {
        if (!Enum.IsDefined(settings.Interval))
        {
            return "Select an interval.";
        }

        return settings.MaxSnapshots is < AutoProtectSettings.MinKept or > AutoProtectSettings.MaxKept
            ? $"The maximum number of AutoProtect snapshots must be from {AutoProtectSettings.MinKept} to {AutoProtectSettings.MaxKept}."
            : null;
    }

    /// <summary>
    /// Tells if AutoProtect made a snapshot. A recovery checkpoint is never an AutoProtect snapshot.
    /// </summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>True when the description starts with <see cref="Marker"/>.</returns>
    public static bool IsAutoProtect(VmSnapshot snapshot) =>
        snapshot.Kind == SnapshotKind.Standard && snapshot.Notes.StartsWith(Marker, StringComparison.Ordinal);

    /// <summary>
    /// Makes the name of a new AutoProtect snapshot.
    /// </summary>
    /// <param name="now">The time, in local time.</param>
    /// <returns>The name, for example "AutoProtect 2026-12-19 14:30".</returns>
    public static string MakeName(DateTime now) =>
        $"{NamePrefix} {now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Makes the description of a new AutoProtect snapshot.
    /// </summary>
    /// <param name="settings">The settings that apply.</param>
    /// <returns>The description. The first line is <see cref="Marker"/>.</returns>
    public static string MakeNotes(AutoProtectSettings settings) =>
        $"{Marker}{Environment.NewLine}AutoProtect took this snapshot ({TextOf(settings.Interval).ToLowerInvariant()}, keep {settings.MaxSnapshots}). " +
        "To keep this snapshot after AutoProtect makes new ones, remove the first line of this description.";

    /// <summary>
    /// Decides what AutoProtect must do for one virtual machine. Call it only while the virtual machine runs.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="snapshots">All the snapshots of the virtual machine.</param>
    /// <param name="now">The time now, in local time.</param>
    /// <param name="lastTakenHere">
    /// The time when this process took the last AutoProtect snapshot, in local time, or null.
    /// The method uses it only when the host gives a snapshot time after <paramref name="now"/> (the host clock is fast).
    /// </param>
    /// <returns>The plan. It is empty when AutoProtect is off or no snapshot is due.</returns>
    /// <remarks>
    /// The time of the last AutoProtect snapshot comes from the host, so the plan is correct after the application starts again.
    /// The method reads the list one time and sorts only the AutoProtect snapshots: O(n + k log k) for n snapshots, k of them AutoProtect.
    /// </remarks>
    public static AutoProtectPlan Plan(AutoProtectSettings settings, IReadOnlyList<VmSnapshot> snapshots, DateTime now, DateTime? lastTakenHere = null)
    {
        if (!settings.Enabled || Validate(settings) is not null)
        {
            return new AutoProtectPlan(false, false, Array.Empty<string>(), DateTime.MaxValue);
        }

        var auto = new List<VmSnapshot>();
        DateTime last = DateTime.MinValue;
        foreach (VmSnapshot snapshot in snapshots)
        {
            if (IsAutoProtect(snapshot))
            {
                auto.Add(snapshot);
                if (snapshot.Created > last)
                {
                    last = snapshot.Created;
                }
            }
        }

        // A snapshot time after now comes from a fast host clock. Then use the time of this process, or wait one interval.
        if (last > now)
        {
            last = lastTakenHere is { } here && here <= now ? here : now;
        }

        DateTime nextDue = last == DateTime.MinValue ? now : last + settings.Period;
        if (now < nextDue)
        {
            return new AutoProtectPlan(false, false, Array.Empty<string>(), nextDue);
        }

        // After the new snapshot, keep MaxSnapshots: delete the oldest of the others.
        int excess = auto.Count + 1 - settings.MaxSnapshots;
        string[] delete = Array.Empty<string>();
        if (excess > 0)
        {
            auto.Sort(static (a, b) => a.Created.CompareTo(b.Created));
            delete = new string[excess];
            for (int i = 0; i < excess; i++)
            {
                delete[i] = auto[i].Id;
            }
        }

        bool full = snapshots.Count >= HostCheckpointLimit;
        if (full && delete.Length == 0)
        {
            // No free place and no AutoProtect snapshot to delete: the user must delete a snapshot.
            return new AutoProtectPlan(false, false, Array.Empty<string>(), now + settings.Period);
        }

        return new AutoProtectPlan(true, full, delete, now + settings.Period);
    }
}
