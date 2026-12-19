namespace HyperVmware.Library;

/// <summary>
/// Tells which virtual machines of the thumbnail bar get a new picture from the host.
/// </summary>
/// <remarks>
/// Each request for a picture is a call to the host. To keep the load on the host low, a picture is old only after
/// <see cref="Interval"/>, and each refresh asks for <see cref="Budget"/> pictures at most. The oldest pictures come first,
/// and a virtual machine without a picture comes before all others. With many running virtual machines,
/// the pictures thus update one group after the other, and each picture updates in turn.
/// </remarks>
public sealed class ThumbnailSchedule
{
    private readonly Dictionary<string, DateTime> _taken = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Id, DateTime Taken)> _due = new();

    /// <summary>
    /// Makes a schedule.
    /// </summary>
    /// <param name="interval">The age of a picture before it gets a new one. A negative value is zero.</param>
    /// <param name="budget">The largest number of pictures for each refresh. A value less than 1 is 1.</param>
    public ThumbnailSchedule(TimeSpan interval, int budget)
    {
        Interval = interval < TimeSpan.Zero ? TimeSpan.Zero : interval;
        Budget = Math.Max(1, budget);
    }

    /// <summary>The age of a picture before it gets a new one.</summary>
    public TimeSpan Interval { get; }

    /// <summary>The largest number of pictures for each refresh.</summary>
    public int Budget { get; }

    /// <summary>
    /// Gives the virtual machines that get a new picture now: no picture first, then the oldest pictures.
    /// The schedule forgets the virtual machines that are not in the list.
    /// </summary>
    /// <param name="ids">The identifiers of the virtual machines in the bar.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The identifiers, <see cref="Budget"/> at most.</returns>
    public IReadOnlyList<string> Due(IReadOnlyList<string> ids, DateTime now)
    {
        Forget(ids);

        // Keep the oldest pictures in a small sorted list while the method reads the bar one time.
        // The budget is small, so this is faster than a sort of all running virtual machines (see tools/LibraryBenchmark).
        _due.Clear();
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            DateTime taken = _taken.TryGetValue(id, out DateTime t) ? t : DateTime.MinValue;
            if (now - taken < Interval || (_due.Count == Budget && taken >= _due[^1].Taken))
            {
                continue;
            }

            // Insert after the entries of the same age, so that the order of the bar decides between them.
            int at = _due.Count;
            while (at > 0 && _due[at - 1].Taken > taken)
            {
                at--;
            }

            if (_due.Count == Budget)
            {
                _due.RemoveAt(_due.Count - 1);
            }

            _due.Insert(at, (id, taken));
        }

        var result = new string[_due.Count];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = _due[i].Id;
        }

        return result;
    }

    /// <summary>
    /// Records that a virtual machine has a new picture. Call this also after a failed request,
    /// so that a host that gives no picture is not asked again at each refresh.
    /// </summary>
    /// <param name="id">The identifier of the virtual machine.</param>
    /// <param name="now">The time of the picture.</param>
    public void MarkTaken(string id, DateTime now) => _taken[id] = now;

    /// <summary>
    /// Forgets the picture time of one virtual machine, so that it gets a picture at the next refresh.
    /// </summary>
    /// <param name="id">The identifier of the virtual machine.</param>
    public void Reset(string id) => _taken.Remove(id);

    /// <summary>
    /// Removes the times of the virtual machines that are not in the bar.
    /// The method does nothing when the schedule has no more entries than the bar.
    /// </summary>
    /// <param name="ids">The identifiers of the virtual machines in the bar.</param>
    private void Forget(IReadOnlyList<string> ids)
    {
        if (_taken.Count <= ids.Count)
        {
            return;
        }

        var keep = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        foreach (string id in _taken.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _taken.Remove(id);
        }
    }
}
