using HyperVmware.Models;

namespace HyperVmware.Preferences;

/// <summary>
/// One power state change of a virtual machine, for a notification.
/// </summary>
/// <param name="Id">The ID of the virtual machine.</param>
/// <param name="Name">The name of the virtual machine.</param>
/// <param name="Old">The state before the change.</param>
/// <param name="New">The state after the change.</param>
public sealed record VmStateChange(string Id, string Name, VmState Old, VmState New)
{
    /// <summary>
    /// Gives the notification text, for example "Ubuntu Server is now on.".
    /// </summary>
    public string Text => $"{Name} is now {Describe(New)}.";

    /// <summary>
    /// Gives a short text for a stable state.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The text, for example "on" or "suspended".</returns>
    private static string Describe(VmState state) => state switch
    {
        VmState.Running => "on",
        VmState.Off => "off",
        VmState.Saved => "suspended",
        VmState.Paused => "paused",
        _ => state.ToString().ToLowerInvariant(),
    };
}

/// <summary>
/// Finds the virtual machines that changed to a stable power state since the last call.
/// The icon in the notification area uses it to show notifications.
/// </summary>
/// <remarks>
/// The watcher reports only changes to on, off, suspended and paused. The states between them (starting, saving and
/// the other "-ing" states) are not reported, so that one power operation gives one notification.
/// A virtual machine that the watcher sees for the first time gives no notification.
/// Each call is O(n) for n virtual machines, with one dictionary look-up for each virtual machine.
/// </remarks>
public sealed class VmStateWatcher
{
    private Dictionary<string, VmState> _last = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, VmState> _next = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Compares the states with the states of the last call and keeps the new states.
    /// </summary>
    /// <param name="machines">The ID, the name and the state of each virtual machine.</param>
    /// <returns>The changes to a stable state. Empty on the first call.</returns>
    public IReadOnlyList<VmStateChange> Update(IEnumerable<(string Id, string Name, VmState State)> machines)
    {
        List<VmStateChange>? changes = null;
        _next.Clear();
        foreach ((string id, string name, VmState state) in machines)
        {
            // A state between two stable states keeps the last stable state, so that the next stable state is compared with it.
            VmState kept = state;
            if (_last.TryGetValue(id, out VmState old))
            {
                if (!IsStable(state))
                {
                    kept = old;
                }
                else if (state != old && IsStable(old))
                {
                    (changes ??= new List<VmStateChange>()).Add(new VmStateChange(id, name, old, state));
                }
            }

            _next[id] = kept;
        }

        (_last, _next) = (_next, _last);
        return changes ?? (IReadOnlyList<VmStateChange>)Array.Empty<VmStateChange>();
    }

    /// <summary>
    /// Tells if a state is a stable state that the watcher reports.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>True for on, off, suspended and paused.</returns>
    private static bool IsStable(VmState state) => state is VmState.Running or VmState.Off or VmState.Saved or VmState.Paused;
}
