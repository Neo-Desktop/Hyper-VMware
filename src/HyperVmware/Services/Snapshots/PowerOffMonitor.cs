using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// One virtual machine as the last read of its host gave it.
/// </summary>
/// <param name="Host">The host name. The stores use it with the GUID.</param>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="VmName">The display name, for the messages.</param>
/// <param name="State">The power state.</param>
/// <param name="Snapshots">The snapshot service of the host.</param>
/// <param name="IsTemplate">True when template mode is on. The monitor does not change a template, because linked clones can use its disks.</param>
/// <param name="IsBusy">True while the application does a different operation on the virtual machine. The monitor waits.</param>
/// <param name="IsReplicated">
/// True when Hyper-V Replica is on. The monitor asks before it reverts, because the power off can be a part of a planned failover.
/// </param>
public sealed record PowerOffTarget(
    string Host,
    string VmId,
    string VmName,
    VmState State,
    ISnapshotService Snapshots,
    bool IsTemplate = false,
    bool IsBusy = false,
    bool IsReplicated = false);

/// <summary>
/// The question that the monitor asks the user after a power off.
/// </summary>
/// <param name="VmName">The name of the virtual machine.</param>
/// <param name="Missed">True when the application did not see the power off, for example because it was closed.</param>
/// <param name="RevertTarget">The snapshot that a revert goes to. Null when there is none.</param>
public sealed record PowerOffQuestion(string VmName, bool Missed, VmSnapshot? RevertTarget);

/// <summary>
/// The result of the action for one virtual machine.
/// </summary>
/// <param name="Text">The text for the status bar.</param>
/// <param name="IsError">True when the action was not done.</param>
public sealed record PowerOffResult(string Text, bool IsError);

/// <summary>
/// Finds the virtual machines that powered off, and reverts them to a snapshot or takes a snapshot, as their settings tell.
/// Give each new read of the hosts to <see cref="ObserveAsync"/>. The class has no WPF code and is not thread-safe: use it from one thread.
/// </summary>
/// <remarks>
/// A revert discards data, so these rules apply:
/// <list type="bullet">
/// <item>The cause of the power off is not important: Power Off, Shut Down, the guest itself or a different program.
/// A restart of the guest or a suspend is not a power off.</item>
/// <item>The virtual machine must stay off for <see cref="SettleTime"/>. The revert uses <see cref="ISnapshotService.ApplyWhenOffAsync"/>,
/// which never turns off a virtual machine that started again.</item>
/// <item>When the application did not see the power off (it was closed, or the host was not available), a revert needs the answer of the user.
/// A new snapshot discards nothing, so the monitor takes it without a question.</item>
/// </list>
/// </remarks>
public sealed class PowerOffMonitor : IDisposable
{
    /// <summary>The time that a virtual machine must stay off before the action. A virtual machine that moves to a different host can be off for a moment.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);

    /// <summary>The longest time between two reads. After a longer time, the power off is a missed power off.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);

    /// <summary>The time between two tries. Hyper-V can refuse a revert while it merges an automatic checkpoint after the power off.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    /// <summary>The number of tries before the monitor stops with an error.</summary>
    public const int MaxTries = 3;

    /// <summary>The time after a manual revert in which the reads can still show the state before the revert.</summary>
    private static readonly TimeSpan StaleReadTime = TimeSpan.FromSeconds(10);

    private readonly IVmStore<PowerOffSettings> _settings;
    private readonly IVmStore<PowerOffWatch> _watch;
    private readonly Func<PowerOffQuestion, CancellationToken, Task<PowerOffAction>> _ask;
    private readonly Func<DateTime> _clock;
    private readonly Dictionary<(string Host, string VmId), Track> _tracks = new();
    private readonly Dictionary<string, (int Running, DateTime IgnoreUntil)> _replaced = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    /// <summary>
    /// Makes the monitor.
    /// </summary>
    /// <param name="settings">The settings of the virtual machines.</param>
    /// <param name="watch">The memory of the monitor.</param>
    /// <param name="ask">
    /// Asks the user and gives the selected action. <see cref="PowerOffAction.None"/> changes nothing.
    /// The token cancels when the question is not applicable, for example because the virtual machine started.
    /// </param>
    /// <param name="clock">Gives the time now, in local time. Null for <see cref="DateTime.Now"/>.</param>
    public PowerOffMonitor(
        IVmStore<PowerOffSettings> settings,
        IVmStore<PowerOffWatch> watch,
        Func<PowerOffQuestion, CancellationToken, Task<PowerOffAction>> ask,
        Func<DateTime>? clock = null)
    {
        _settings = settings;
        _watch = watch;
        _ask = ask;
        _clock = clock ?? (() => DateTime.Now);
    }

    /// <summary>Occurs after an action is done or stops with an error.</summary>
    public event Action<PowerOffResult>? Completed;

    /// <summary>
    /// Tells if an automatic action is waiting or in progress. The window does not let the user start the virtual machine in this time.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>True when the virtual machine must stay off. False while a question waits for an answer.</returns>
    public bool IsHolding(string host, string vmId) => _tracks.TryGetValue(Key(host, vmId), out Track? track) && track.Holding;

    /// <summary>
    /// Compares the states with the last states and starts the actions that are due.
    /// </summary>
    /// <param name="targets">The virtual machines of the connected hosts. Do not include a host with an error, because its states are old.</param>
    /// <returns>A task that completes when the started actions are done. It can wait for an answer of the user, so the window does not wait for it.</returns>
    public Task ObserveAsync(IEnumerable<PowerOffTarget> targets)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        DateTime now = _clock();
        List<Task>? started = null;
        foreach (PowerOffTarget target in targets.ToList())
        {
            if (Observe(target, now) is { } action)
            {
                (started ??= new List<Task>()).Add(action);
            }
        }

        return started is null ? Task.CompletedTask : Task.WhenAll(started);
    }

    /// <summary>
    /// Tells the monitor that the user goes to a snapshot. That operation can turn the virtual machine off, but it is not a power off:
    /// the monitor must not change the state that the user selected.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    public void BeginReplaceState(string vmId)
    {
        _replaced[vmId] = (_replaced.GetValueOrDefault(vmId).Running + 1, DateTime.MinValue);
        foreach (((string Host, string VmId) key, Track track) in _tracks)
        {
            if (string.Equals(key.VmId, vmId, StringComparison.OrdinalIgnoreCase) && !track.Working)
            {
                Forget(key, track);
            }
        }
    }

    /// <summary>
    /// Tells the monitor that the operation of <see cref="BeginReplaceState"/> ended.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    public void EndReplaceState(string vmId) =>
        _replaced[vmId] = (Math.Max(0, _replaced.GetValueOrDefault(vmId).Running - 1), _clock() + StaleReadTime);

    /// <summary>
    /// Stops the monitor and cancels the open questions. The memory stays, so the next start of the application asks again.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        foreach (Track track in _tracks.Values)
        {
            track.Question?.Cancel();
        }

        _tracks.Clear();
    }

    /// <summary>
    /// Compares the state of one virtual machine with its last state.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The started action, or null when no action is due.</returns>
    private Task? Observe(PowerOffTarget target, DateTime now)
    {
        if (_replaced.TryGetValue(target.VmId, out var replaced))
        {
            if (replaced.Running > 0 || now < replaced.IgnoreUntil)
            {
                return null;
            }

            _replaced.Remove(target.VmId);
        }

        (string, string) key = Key(target.Host, target.VmId);
        if (!_tracks.TryGetValue(key, out Track? track))
        {
            // The first read. When the memory tells that the virtual machine was on, LastSeen stays at the minimum: an off state is then a missed power off.
            bool wasOn = _watch.Load(target.Host, target.VmId).WasOn;
            _tracks[key] = track = new Track { WasOn = wasOn, Remembered = wasOn };
        }

        bool gap = now - track.LastSeen > MaxGap;
        track.LastSeen = now;
        if (track.Working)
        {
            // The host does the action now, and the action itself can change the state (a standard snapshot gives a suspended machine).
            return null;
        }

        if (VmPowerRules.IsPoweredOn(target.State))
        {
            OnPoweredOn(target, track);
            return null;
        }

        if (target.State == VmState.Saved && track.WasOn)
        {
            if (track.OffSince is not null)
            {
                // A different program replaced the state after the power off.
                Forget(key, track);
            }

            return null;
        }

        return target.State == VmState.Off && track.WasOn ? OnOff(target, key, track, now, gap) : null;
    }

    /// <summary>
    /// Records that a virtual machine is on. An action that waits stops, because it applies only to a virtual machine that is off.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="track">The memory of the virtual machine.</param>
    private void OnPoweredOn(PowerOffTarget target, Track track)
    {
        if (track.OffSince is not null)
        {
            bool automatic = track.Holding;
            track.Reset();
            if (automatic)
            {
                Completed?.Invoke(new PowerOffResult(
                    $"{target.VmName} started again before the action \"{PowerOffRules.TextOf(_settings.Load(target.Host, target.VmId).Action)}\". The action was not done.", true));
            }
        }

        track.WasOn = true;
        if (!track.Remembered && _settings.Load(target.Host, target.VmId).Action != PowerOffAction.None)
        {
            track.Remembered = _watch.Save(target.Host, target.VmId, new PowerOffWatch { WasOn = true });
        }
    }

    /// <summary>
    /// Processes a virtual machine that was on and is off now.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="key">The key of the virtual machine.</param>
    /// <param name="track">The memory of the virtual machine.</param>
    /// <param name="now">The time now.</param>
    /// <param name="gap">True when the last read is too old: the virtual machine can have done anything in that time.</param>
    /// <returns>The started action, or null when no action is due.</returns>
    private Task? OnOff(PowerOffTarget target, (string Host, string VmId) key, Track track, DateTime now, bool gap)
    {
        PowerOffAction action = _settings.Load(target.Host, target.VmId).Action;
        if (action == PowerOffAction.None || target.IsTemplate)
        {
            Forget(key, track);
            return null;
        }

        track.OffSince ??= now;
        track.Missed |= gap;

        if (track.Question is not null)
        {
            return null;
        }

        bool ask = action == PowerOffAction.Ask || (action == PowerOffAction.Revert && (track.Missed || target.IsReplicated));
        track.Holding = !ask;
        return target.IsBusy || now - track.OffSince < SettleTime || now < track.NextTry
            ? null
            : ActAsync(target, key, track, action, ask);
    }

    /// <summary>
    /// Does the action for one virtual machine that is off.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="key">The key of the virtual machine.</param>
    /// <param name="track">The memory of the virtual machine.</param>
    /// <param name="action">The action from the settings.</param>
    /// <param name="ask">True to ask the user which action to do.</param>
    /// <returns>A task that completes when the action is done or stops.</returns>
    private async Task ActAsync(PowerOffTarget target, (string Host, string VmId) key, Track track, PowerOffAction action, bool ask)
    {
        PowerOffResult? result = null;
        track.Working = true;
        try
        {
            VmSnapshotList list = await target.Snapshots.GetSnapshotsAsync(target.VmId);
            VmSnapshot? revertTarget = PowerOffRules.FindRevertTarget(list);

            // A revert without a snapshot is an error, not a question.
            if (ask && !(action == PowerOffAction.Revert && revertTarget is null))
            {
                using var question = new CancellationTokenSource();
                track.Question = question;
                track.Working = false;
                action = await _ask(new PowerOffQuestion(target.VmName, track.Missed, revertTarget), question.Token);
                if (question.IsCancellationRequested || _disposed)
                {
                    return;
                }

                track.Question = null;
                track.Working = true;
            }

            result = await RunAsync(target, action, list, revertTarget);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HyperVServiceException ex)
        {
            if (!ask && ++track.Tries < MaxTries)
            {
                track.NextTry = _clock() + RetryDelay;
                track.Working = false;
                return;
            }

            result = new PowerOffResult($"{target.VmName}, {PowerOffRules.TextOf(action).ToLowerInvariant()} at power off: {ex.Message}", true);
        }

        Forget(key, track);
        if (result is not null)
        {
            Completed?.Invoke(result);
        }
    }

    /// <summary>
    /// Reverts the virtual machine or takes the snapshot.
    /// </summary>
    /// <param name="target">The virtual machine.</param>
    /// <param name="action">The action to do.</param>
    /// <param name="list">The snapshots of the virtual machine.</param>
    /// <param name="revertTarget">The snapshot that a revert goes to, or null.</param>
    /// <returns>The result, or null when there was nothing to do.</returns>
    private async Task<PowerOffResult?> RunAsync(PowerOffTarget target, PowerOffAction action, VmSnapshotList list, VmSnapshot? revertTarget)
    {
        switch (action)
        {
            case PowerOffAction.Revert when revertTarget is null:
                return new PowerOffResult($"{target.VmName} has no snapshot to revert to. Take a snapshot first.", true);

            case PowerOffAction.Revert:
                await target.Snapshots.ApplyWhenOffAsync(target.VmId, revertTarget.Id);
                return new PowerOffResult($"{target.VmName} powered off and reverted to the snapshot \"{revertTarget.Name}\".", false);

            case PowerOffAction.TakeSnapshot when list.Snapshots.Count >= AutoProtectRules.HostCheckpointLimit:
                return new PowerOffResult(
                    $"{target.VmName} has {list.Snapshots.Count} snapshots, the Hyper-V maximum. No snapshot was taken at power off. Delete a snapshot.", true);

            case PowerOffAction.TakeSnapshot:
                string name = PowerOffRules.MakeName(_clock());
                await target.Snapshots.TakeAsync(target.VmId, name, "Hyper-VMware took this snapshot after the virtual machine powered off.");
                return new PowerOffResult($"{target.VmName} powered off. The snapshot \"{name}\" was taken.", false);

            default:
                return null;
        }
    }

    /// <summary>
    /// Ends the processing of a power off. The virtual machine must be on again before the next action.
    /// </summary>
    /// <param name="key">The key of the virtual machine.</param>
    /// <param name="track">The memory of the virtual machine.</param>
    private void Forget((string Host, string VmId) key, Track track)
    {
        track.Reset();
        track.WasOn = false;
        if (track.Remembered)
        {
            _watch.Save(key.Host, key.VmId, new PowerOffWatch());
            track.Remembered = false;
        }
    }

    /// <summary>
    /// Makes the dictionary key for a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The key, without a difference between upper and lower case.</returns>
    private static (string Host, string VmId) Key(string host, string vmId) => (host.ToLowerInvariant(), vmId.ToUpperInvariant());

    /// <summary>
    /// What the monitor knows about one virtual machine.
    /// </summary>
    private sealed class Track
    {
        /// <summary>True when the virtual machine was on and its power off is not processed.</summary>
        public bool WasOn { get; set; }

        /// <summary>The time of the last read of the virtual machine.</summary>
        public DateTime LastSeen { get; set; }

        /// <summary>True when the store has <see cref="PowerOffWatch.WasOn"/>.</summary>
        public bool Remembered { get; set; }

        /// <summary>The first read that showed the virtual machine off. Null while it is on.</summary>
        public DateTime? OffSince { get; set; }

        /// <summary>True when the application did not see the power off.</summary>
        public bool Missed { get; set; }

        /// <summary>True while an automatic action waits or runs.</summary>
        public bool Holding { get; set; }

        /// <summary>True while the host works for the action.</summary>
        public bool Working { get; set; }

        /// <summary>The open question, or null.</summary>
        public CancellationTokenSource? Question { get; set; }

        /// <summary>The number of failed tries.</summary>
        public int Tries { get; set; }

        /// <summary>The time of the next try after an error.</summary>
        public DateTime NextTry { get; set; }

        /// <summary>
        /// Removes all the data of the power off, and cancels the open question.
        /// </summary>
        public void Reset()
        {
            CancellationTokenSource? question = Question;
            Question = null;
            OffSince = null;
            Missed = false;
            Holding = false;
            Working = false;
            Tries = 0;
            NextTry = default;
            question?.Cancel();
        }
    }
}
