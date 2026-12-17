using System.Globalization;

namespace HyperVmware.Displays;

/// <summary>
/// The host monitors that a virtual machine console uses in full screen. The first monitor in the
/// list is the primary monitor of the guest. A layout is immutable: each change gives a new layout.
/// </summary>
public sealed class MonitorLayout : IEquatable<MonitorLayout>
{
    private readonly int[] _ids;

    /// <summary>
    /// Makes a layout from monitor IDs. The caller makes sure that the list is not empty and has no duplicates.
    /// </summary>
    /// <param name="ids">The monitor IDs. The first ID is the primary monitor of the guest.</param>
    private MonitorLayout(int[] ids)
    {
        _ids = ids;
    }

    /// <summary>The monitor IDs. The first ID is the primary monitor of the guest.</summary>
    public IReadOnlyList<int> MonitorIds => _ids;

    /// <summary>The ID of the monitor that is the primary monitor of the guest.</summary>
    public int PrimaryId => _ids[0];

    /// <summary>The number of monitors in the layout.</summary>
    public int Count => _ids.Length;

    /// <summary>True when the layout has more than one monitor.</summary>
    public bool IsMultiMonitor => _ids.Length > 1;

    /// <summary>
    /// Makes a layout with one monitor.
    /// </summary>
    /// <param name="id">The monitor ID.</param>
    /// <returns>The layout.</returns>
    public static MonitorLayout Single(int id) => new([id]);

    /// <summary>
    /// Makes a layout with each monitor of the host. The primary monitor of the host is also the primary
    /// monitor of the guest. The other monitors follow from left to right, then from top to bottom.
    /// </summary>
    /// <param name="monitors">The host monitors. The list must not be empty.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentException">The list is empty.</exception>
    public static MonitorLayout AllOf(IReadOnlyList<HostMonitor> monitors)
    {
        if (monitors.Count == 0)
        {
            throw new ArgumentException("The host has no monitors.", nameof(monitors));
        }

        int[] ids = monitors
            .OrderByDescending(m => m.IsPrimary)
            .ThenBy(m => m.Bounds.X)
            .ThenBy(m => m.Bounds.Y)
            .Select(m => m.Id)
            .Distinct()
            .ToArray();
        return new MonitorLayout(ids);
    }

    /// <summary>
    /// Reads a layout from text, for example "1,0,2". A comma or a semicolon separates the IDs.
    /// This is the format of the Remote Desktop property "SelectedMonitors".
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="layout">The layout, or null when the text is not correct.</param>
    /// <returns>True when the text is correct: one or more different IDs, each 0 or more.</returns>
    public static bool TryParse(string? text, out MonitorLayout? layout)
    {
        layout = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string[] parts = text.Split([',', ';'], StringSplitOptions.TrimEntries);
        var ids = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || Array.IndexOf(ids, id, 0, i) >= 0)
            {
                return false;
            }

            ids[i] = id;
        }

        layout = new MonitorLayout(ids);
        return true;
    }

    /// <summary>
    /// Gives the text for the Remote Desktop property "SelectedMonitors", for example "1,0,2".
    /// </summary>
    /// <returns>The monitor IDs, separated by commas. The primary monitor is first.</returns>
    public string ToSelectedMonitorsText() => string.Join(',', _ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// Gives true when the layout has the monitor.
    /// </summary>
    /// <param name="id">The monitor ID.</param>
    /// <returns>True when the monitor is in the layout.</returns>
    public bool Contains(int id) => Array.IndexOf(_ids, id) >= 0;

    /// <summary>
    /// Adds a monitor to the layout, or removes it. The last monitor of a layout stays.
    /// When the primary monitor is removed, the next monitor becomes the primary monitor.
    /// </summary>
    /// <param name="id">The monitor ID.</param>
    /// <returns>The new layout.</returns>
    public MonitorLayout Toggle(int id)
    {
        if (!Contains(id))
        {
            return new MonitorLayout([.. _ids, id]);
        }

        return _ids.Length == 1 ? this : new MonitorLayout(_ids.Where(x => x != id).ToArray());
    }

    /// <summary>
    /// Makes a monitor the primary monitor of the guest. The monitor is added when it is not in the layout.
    /// </summary>
    /// <param name="id">The monitor ID.</param>
    /// <returns>The new layout.</returns>
    public MonitorLayout WithPrimary(int id)
    {
        if (_ids[0] == id)
        {
            return this;
        }

        return new MonitorLayout([id, .. _ids.Where(x => x != id)]);
    }

    /// <summary>
    /// Finds the monitors of the layout in the current list of host monitors.
    /// A monitor that is not connected now is ignored. When no monitor of the layout is connected,
    /// the result is the primary monitor of the host. Thus, the result is never empty when the host has a monitor.
    /// </summary>
    /// <param name="monitors">The current host monitors.</param>
    /// <returns>The monitors, in layout order.</returns>
    public IReadOnlyList<HostMonitor> Resolve(IReadOnlyList<HostMonitor> monitors)
    {
        var result = new List<HostMonitor>(_ids.Length);
        foreach (int id in _ids)
        {
            HostMonitor? match = FindById(monitors, id);
            if (match is not null)
            {
                result.Add(match);
            }
        }

        if (result.Count == 0 && monitors.Count > 0)
        {
            result.Add(monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0]);
        }

        return result;
    }

    /// <summary>
    /// Gives the layout that is usable with the current host monitors. See <see cref="Resolve"/>.
    /// </summary>
    /// <param name="monitors">The current host monitors. The list must not be empty.</param>
    /// <returns>The usable layout.</returns>
    public MonitorLayout Normalize(IReadOnlyList<HostMonitor> monitors)
    {
        IReadOnlyList<HostMonitor> resolved = Resolve(monitors);
        int[] ids = resolved.Select(m => m.Id).ToArray();
        return ids.AsSpan().SequenceEqual(_ids) ? this : new MonitorLayout(ids);
    }

    /// <summary>
    /// Gives the next layout for the "Cycle multiple monitors" command, as in VMware Workstation.
    /// Each step adds the host monitor that is nearest to the monitors of the current layout.
    /// A monitor that touches the current monitors comes before a monitor that does not touch them.
    /// After the step that uses all monitors, the cycle goes back to the primary monitor of the layout only.
    /// </summary>
    /// <param name="monitors">The current host monitors. The list must not be empty.</param>
    /// <returns>The next layout.</returns>
    public MonitorLayout Cycle(IReadOnlyList<HostMonitor> monitors)
    {
        IReadOnlyList<HostMonitor> current = Resolve(monitors);
        if (current.Count >= monitors.Count)
        {
            return Single(current[0].Id);
        }

        DisplayRect area = BoundsOf(current);
        HostMonitor? best = null;
        bool bestTouches = false;
        long bestDistance = long.MaxValue;
        foreach (HostMonitor candidate in monitors)
        {
            if (current.Any(m => m.Id == candidate.Id))
            {
                continue;
            }

            bool touches = current.Any(m => m.Bounds.Touches(candidate.Bounds));
            long distance = area.CenterDistanceSquared(candidate.Bounds);
            if (best is null || (touches && !bestTouches) || (touches == bestTouches && distance < bestDistance))
            {
                best = candidate;
                bestTouches = touches;
                bestDistance = distance;
            }
        }

        return new MonitorLayout([.. current.Select(m => m.Id), best!.Id]);
    }

    /// <summary>
    /// Gives the smallest rectangle that contains each monitor.
    /// </summary>
    /// <param name="monitors">The monitors.</param>
    /// <returns>The bounding rectangle. It is empty when the list is empty.</returns>
    public static DisplayRect BoundsOf(IEnumerable<HostMonitor> monitors)
    {
        var area = default(DisplayRect);
        foreach (HostMonitor monitor in monitors)
        {
            area = area.Union(monitor.Bounds);
        }

        return area;
    }

    /// <summary>
    /// Gives true when the monitors make one connected area: from each monitor, the other monitors
    /// can be reached through shared edges. A gap between monitors makes the guest desktop hard to use.
    /// </summary>
    /// <param name="monitors">The monitors.</param>
    /// <returns>True when the area is connected. An empty list is connected.</returns>
    public static bool IsConnected(IReadOnlyList<HostMonitor> monitors)
    {
        if (monitors.Count <= 1)
        {
            return true;
        }

        var reached = new bool[monitors.Count];
        var queue = new Queue<int>();
        reached[0] = true;
        queue.Enqueue(0);
        int count = 1;
        while (queue.Count > 0)
        {
            DisplayRect bounds = monitors[queue.Dequeue()].Bounds;
            for (int i = 0; i < monitors.Count; i++)
            {
                if (!reached[i] && bounds.Touches(monitors[i].Bounds))
                {
                    reached[i] = true;
                    count++;
                    queue.Enqueue(i);
                }
            }
        }

        return count == monitors.Count;
    }

    /// <inheritdoc />
    public bool Equals(MonitorLayout? other) => other is not null && _ids.AsSpan().SequenceEqual(other._ids);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as MonitorLayout);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (int id in _ids)
        {
            hash.Add(id);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString() => ToSelectedMonitorsText();

    /// <summary>
    /// Finds a monitor by its ID.
    /// </summary>
    /// <param name="monitors">The monitors.</param>
    /// <param name="id">The monitor ID.</param>
    /// <returns>The monitor, or null.</returns>
    private static HostMonitor? FindById(IReadOnlyList<HostMonitor> monitors, int id)
    {
        foreach (HostMonitor monitor in monitors)
        {
            if (monitor.Id == id)
            {
                return monitor;
            }
        }

        return null;
    }
}
