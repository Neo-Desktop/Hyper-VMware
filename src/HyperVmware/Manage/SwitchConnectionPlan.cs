namespace HyperVmware.Manage;

/// <summary>
/// A virtual switch of the host.
/// </summary>
/// <param name="Id">The GUID of the switch.</param>
/// <param name="Name">The display name.</param>
public sealed record HostSwitch(string Id, string Name);

/// <summary>
/// The connection of one network adapter in an imported configuration.
/// </summary>
/// <param name="Id">The identifier of the connection settings.</param>
/// <param name="SwitchId">The GUID of the switch in the configuration.</param>
/// <param name="SwitchName">The last known name of the switch. Empty when the configuration does not have it.</param>
public sealed record AdapterConnection(string Id, string SwitchId, string SwitchName);

/// <summary>
/// A switch that the configuration needs and that the host does not have.
/// </summary>
/// <param name="Id">The GUID of the switch in the configuration.</param>
/// <param name="Name">The last known name of the switch. Empty when it is not known.</param>
public sealed record MissingSwitch(string Id, string Name);

/// <summary>
/// A change to one connection.
/// </summary>
/// <param name="ConnectionId">The identifier of the connection settings.</param>
/// <param name="Target">The new switch, or null to disconnect the adapter.</param>
public sealed record SwitchConnectionChange(string ConnectionId, HostSwitch? Target);

/// <summary>
/// Decides how to connect the network adapters of an imported virtual machine to the switches of the host.
/// The class does not use Hyper-V, so that the tests can run on all platforms.
/// </summary>
/// <param name="Changes">The connections to change.</param>
/// <param name="Missing">The switches for which the user must select a different switch. Each switch is in the list one time.</param>
public sealed record SwitchConnectionPlan(IReadOnlyList<SwitchConnectionChange> Changes, IReadOnlyList<MissingSwitch> Missing)
{
    /// <summary>
    /// Makes the plan. A connection does not change when the host has its switch. If not, the plan uses the selection
    /// of the user, and then a switch of the host with the same name.
    /// </summary>
    /// <param name="connections">The connections in the configuration.</param>
    /// <param name="hostSwitches">The switches of the host.</param>
    /// <param name="selection">
    /// The selection of the user: the GUID of a missing switch and the name of the switch to use. An empty name disconnects the adapter.
    /// </param>
    /// <returns>The plan.</returns>
    public static SwitchConnectionPlan Create(
        IEnumerable<AdapterConnection> connections,
        IReadOnlyCollection<HostSwitch> hostSwitches,
        IReadOnlyDictionary<string, string>? selection = null)
    {
        var ids = hostSwitches.Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string id, string name) in selection ?? new Dictionary<string, string>())
        {
            selected[id] = name;
        }

        var changes = new List<SwitchConnectionChange>();
        var missing = new Dictionary<string, MissingSwitch>(StringComparer.OrdinalIgnoreCase);
        foreach (AdapterConnection connection in connections.Where(c => !ids.Contains(c.SwitchId)))
        {
            bool hasSelection = selected.TryGetValue(connection.SwitchId, out string? wanted);
            if (hasSelection && string.IsNullOrEmpty(wanted))
            {
                changes.Add(new SwitchConnectionChange(connection.Id, null));
                continue;
            }

            string name = hasSelection ? wanted! : connection.SwitchName;
            HostSwitch? target = name.Length == 0
                ? null
                : hostSwitches.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (target is not null)
            {
                changes.Add(new SwitchConnectionChange(connection.Id, target));
            }
            else
            {
                missing.TryAdd(connection.SwitchId, new MissingSwitch(connection.SwitchId, connection.SwitchName));
            }
        }

        return new SwitchConnectionPlan(changes, missing.Values.ToList());
    }
}
