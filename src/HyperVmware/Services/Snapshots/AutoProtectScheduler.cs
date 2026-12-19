using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// One running virtual machine that AutoProtect can protect.
/// </summary>
/// <param name="Host">The host name. The settings store uses it with the GUID.</param>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="VmName">The display name, for the messages.</param>
/// <param name="Snapshots">The snapshot service of the host.</param>
/// <param name="IsTemplate">
/// True when template mode is on. Linked clones can use the snapshot disks of a template, so AutoProtect does not operate.
/// </param>
public sealed record AutoProtectTarget(string Host, string VmId, string VmName, ISnapshotService Snapshots, bool IsTemplate = false);

/// <summary>
/// The result of AutoProtect for one virtual machine.
/// </summary>
/// <param name="Target">The virtual machine.</param>
/// <param name="Taken">True when AutoProtect took a new snapshot.</param>
/// <param name="Deleted">The number of old AutoProtect snapshots that AutoProtect deleted.</param>
/// <param name="Error">The error message, or null when all the steps were done.</param>
public sealed record AutoProtectResult(AutoProtectTarget Target, bool Taken, int Deleted, string? Error);

/// <summary>
/// Runs AutoProtect: at each tick, it takes the snapshots that are due and deletes the oldest AutoProtect snapshots
/// above the maximum. The window calls <see cref="RunDueAsync"/> each <see cref="TickInterval"/> with the running
/// virtual machines. The class has no WPF code, so the unit tests use it with a clock that they set.
/// </summary>
/// <remarks>
/// The scheduler keeps the next due time of each virtual machine in memory, so a tick reads the snapshot list of
/// a virtual machine only when a snapshot can be due. With the default daily interval, the host gets one query each day.
/// After an error, the scheduler waits <see cref="RetryDelay"/> before it tries the same virtual machine again.
/// </remarks>
public sealed class AutoProtectScheduler
{
    /// <summary>The time between two ticks.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(1);

    /// <summary>The time to wait after an error before the scheduler tries the same virtual machine again.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(10);

    private readonly IAutoProtectStore _store;
    private readonly Func<DateTime> _clock;
    private readonly Dictionary<string, (AutoProtectSettings Settings, DateTime NextDue)> _due = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _retryAfter = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _lastTaken = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _firstSeen = new(StringComparer.Ordinal);
    private int _running;

    /// <summary>
    /// Makes the scheduler.
    /// </summary>
    /// <param name="store">The AutoProtect settings.</param>
    /// <param name="clock">Gives the time now, in local time. Null for <see cref="DateTime.Now"/>.</param>
    public AutoProtectScheduler(IAutoProtectStore store, Func<DateTime>? clock = null)
    {
        _store = store;
        _clock = clock ?? (() => DateTime.Now);
    }

    /// <summary>
    /// Does the AutoProtect work that is due for the running virtual machines. The virtual machines run one after
    /// the other, so that the host does not get many snapshot jobs at the same time.
    /// When a call runs, a second call does nothing and gives an empty list.
    /// </summary>
    /// <param name="running">The virtual machines that run now.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A result for each virtual machine where AutoProtect did work or failed.</returns>
    public async Task<IReadOnlyList<AutoProtectResult>> RunDueAsync(IEnumerable<AutoProtectTarget> running, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return Array.Empty<AutoProtectResult>();
        }

        try
        {
            var results = new List<AutoProtectResult>();
            foreach (AutoProtectTarget target in running.ToList())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (await RunOneAsync(target, cancellationToken) is { } result)
                {
                    results.Add(result);
                }
            }

            return results;
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    /// <summary>
    /// Gives the time when the next AutoProtect snapshot of a virtual machine is due, as the scheduler knows it.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The time in local time, or null when the scheduler has not read the virtual machine.</returns>
    public DateTime? NextDue(string host, string vmId) =>
        _due.TryGetValue(Key(host, vmId), out var due) && due.NextDue != DateTime.MaxValue ? due.NextDue : null;

    /// <summary>
    /// Does the AutoProtect work of one virtual machine when it is due.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result, or null when there was nothing to do.</returns>
    private async Task<AutoProtectResult?> RunOneAsync(AutoProtectTarget target, CancellationToken cancellationToken)
    {
        string key = Key(target.Host, target.VmId);
        if (target.IsTemplate)
        {
            // A delete merges a snapshot disk that a linked clone can use, so AutoProtect stops for a template.
            _due.Remove(key);
            return null;
        }

        AutoProtectSettings settings = _store.Load(target.Host, target.VmId);
        if (!settings.Enabled)
        {
            _due.Remove(key);
            return null;
        }

        DateTime now = _clock();
        if (_retryAfter.TryGetValue(key, out DateTime retry) && now < retry)
        {
            return null;
        }

        if (_due.TryGetValue(key, out var known) && known.Settings == settings && now < known.NextDue)
        {
            return null;
        }

        _firstSeen.TryAdd(key, now);
        int deleted = 0;
        bool taken = false;
        try
        {
            VmSnapshotList list = await target.Snapshots.GetSnapshotsAsync(target.VmId, cancellationToken);
            DateTime here = _lastTaken.TryGetValue(key, out DateTime last) ? last : _firstSeen[key];
            AutoProtectPlan plan = AutoProtectRules.Plan(settings, list.Snapshots, now, here);
            _due[key] = (settings, plan.NextDue);
            _retryAfter.Remove(key);
            if (!plan.Take)
            {
                return null;
            }

            if (plan.DeleteFirst)
            {
                deleted = await DeleteAsync(target, plan.DeleteIds, cancellationToken);
            }

            await target.Snapshots.TakeAsync(target.VmId, AutoProtectRules.MakeName(now), AutoProtectRules.MakeNotes(settings), cancellationToken);
            taken = true;
            _lastTaken[key] = now;

            if (!plan.DeleteFirst)
            {
                deleted = await DeleteAsync(target, plan.DeleteIds, cancellationToken);
            }

            return new AutoProtectResult(target, true, deleted, null);
        }
        catch (HyperVServiceException ex)
        {
            _retryAfter[key] = now + RetryDelay;
            if (!taken)
            {
                // Read the list again at the next try: the failed step can have changed it.
                _due.Remove(key);
            }

            return new AutoProtectResult(target, taken, deleted, ex.Message);
        }
    }

    /// <summary>
    /// Deletes old AutoProtect snapshots one at a time. Hyper-V merges each one into its children.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="ids">The snapshot GUIDs, the oldest first.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The number of deleted snapshots.</returns>
    private static async Task<int> DeleteAsync(AutoProtectTarget target, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        int count = 0;
        foreach (string id in ids)
        {
            await target.Snapshots.DeleteAsync(target.VmId, id, includeChildren: false, cancellationToken);
            count++;
        }

        return count;
    }

    /// <summary>
    /// Makes the dictionary key for a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The key "host|GUID".</returns>
    private static string Key(string host, string vmId) => $"{host.ToLowerInvariant()}|{vmId.ToUpperInvariant()}";
}
