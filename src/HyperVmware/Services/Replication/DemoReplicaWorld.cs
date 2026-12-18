using HyperVmware.Models;
using HyperVmware.Models.Replication;

namespace HyperVmware.Services.Replication;

/// <summary>
/// The replication data of all the demo hosts (--demo). One instance is shared by the demo replication services of all hosts,
/// so that an operation on one host changes the other copy on the other host, as Hyper-V does.
/// The world also keeps the virtual machines that it made: the Replica copies and the test virtual machines.
/// <see cref="DemoHyperVService"/> shows them in the VM list of their host.
/// </summary>
public sealed class DemoReplicaWorld
{
    /// <summary>The name of the demo Replica server of the sample data.</summary>
    public const string SampleReplicaServer = "hv-dr01.contoso.lab";

    private readonly object _lock = new();
    private readonly Dictionary<string, ReplicaServerSettings> _servers = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Host, string VmId), VmReplicationInfo> _entries = new();
    private readonly Dictionary<(string Host, string VmId), VirtualMachine> _machines = new();

    /// <summary>The world of the application. It has the sample data.</summary>
    public static DemoReplicaWorld Shared { get; } = Sample();

    /// <summary>
    /// Gives the key of a host name in the world. The key ignores case and the domain part, so that
    /// "hv-dr01" and "hv-dr01.contoso.lab" are the same host. This computer has the key ".".
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The key.</returns>
    public static string HostKey(string? host)
    {
        string key = HostConnection.KeyOf(host);
        if (key == HostConnection.LocalKey || key.All(c => char.IsAsciiDigit(c) || c == '.'))
        {
            return key;
        }

        int dot = key.IndexOf('.');
        return dot > 0 ? key[..dot] : key;
    }

    /// <summary>
    /// Gives the replication status of a virtual machine on a host.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The status. <see cref="VmReplicationStatus.None"/> when the world does not know the virtual machine.</returns>
    public VmReplicationStatus StatusOf(string host, string vmId)
    {
        lock (_lock)
        {
            return _entries.TryGetValue((HostKey(host), vmId.ToUpperInvariant()), out VmReplicationInfo? info) ? info.Status : VmReplicationStatus.None;
        }
    }

    /// <summary>
    /// Gives the virtual machines that the world made on a host: the Replica copies and the test virtual machines,
    /// with their replication status.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The virtual machines, sorted by name.</returns>
    public IReadOnlyList<VirtualMachine> MachinesOn(string host)
    {
        string key = HostKey(host);
        lock (_lock)
        {
            return _machines
                .Where(m => m.Key.Host == key)
                .Select(m => m.Value with { Replication = _entries.TryGetValue(m.Key, out VmReplicationInfo? i) ? i.Status : VmReplicationStatus.None })
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
    }

    /// <summary>
    /// Changes the power state of a virtual machine that the world made.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="state">The new power state.</param>
    /// <returns>True when the world made the virtual machine and changed it. False for a sample virtual machine.</returns>
    public bool TrySetPowerState(string host, string vmId, VmState state)
    {
        var key = (HostKey(host), vmId.ToUpperInvariant());
        lock (_lock)
        {
            if (!_machines.TryGetValue(key, out VirtualMachine? machine))
            {
                return false;
            }

            _machines[key] = machine with { State = state };
            return true;
        }
    }

    /// <summary>
    /// Gives a virtual machine that the world made.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The virtual machine, or null when the world did not make it.</returns>
    public VirtualMachine? Machine(string host, string vmId)
    {
        lock (_lock)
        {
            return _machines.GetValueOrDefault((HostKey(host), vmId.ToUpperInvariant()));
        }
    }

    /// <summary>
    /// Gives the Replica server settings of a host.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The settings, or null when the world does not know the host.</returns>
    public ReplicaServerSettings? Server(string host)
    {
        lock (_lock)
        {
            return _servers.GetValueOrDefault(HostKey(host));
        }
    }

    /// <summary>
    /// Changes the Replica server settings of a host.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="settings">The settings.</param>
    public void SetServer(string host, ReplicaServerSettings settings)
    {
        lock (_lock)
        {
            _servers[HostKey(host)] = settings;
        }
    }

    /// <summary>
    /// Gives the replication data of a virtual machine on a host.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The data without the power state, or null when replication is not enabled.</returns>
    public VmReplicationInfo? Entry(string host, string vmId)
    {
        lock (_lock)
        {
            return _entries.GetValueOrDefault((HostKey(host), vmId.ToUpperInvariant()));
        }
    }

    /// <summary>
    /// Runs a change of the world under its lock, so that the two copies change together.
    /// </summary>
    /// <param name="change">The change. It gets an editor of the world.</param>
    public void Change(Action<Editor> change)
    {
        lock (_lock)
        {
            change(new Editor(this));
        }
    }

    /// <summary>
    /// Makes the world of the sample data: the sample virtual machine "Windows 11 Test" of this computer replicates to
    /// <see cref="SampleReplicaServer"/>, and that server accepts replication from all authenticated servers.
    /// </summary>
    /// <returns>The world.</returns>
    private static DemoReplicaWorld Sample()
    {
        var world = new DemoReplicaWorld();
        world._servers[HostKey(SampleReplicaServer)] = new ReplicaServerSettings
        {
            Enabled = true,
            Authorization = new[] { new ReplicaAuthorizationEntry(ReplicationRules.AnyServer, @"D:\Hyper-V\Replica") },
        };

        string id = DemoHyperVService.SampleId("Windows 11 Test");
        var settings = ReplicationRules.DefaultSettings(SampleReplicaServer) with { RecoveryPoints = 4 };
        var status = new VmReplicationStatus(VmReplicationMode.Primary, VmReplicationState.Replicating, VmReplicationHealth.Normal);
        var primary = new VmReplicationInfo
        {
            VmId = id,
            VmName = "Windows 11 Test",
            Status = status,
            PrimaryServer = Environment.MachineName,
            ReplicaServer = SampleReplicaServer,
            Settings = settings,
            LastReplicationTime = DateTime.Now.AddMinutes(-3),
        };
        world.Change(e => e.EnablePair(HostConnection.LocalKey, primary, VmReplicationState.Replicating, 4, 8192));
        return world;
    }

    /// <summary>
    /// Changes the world. Only <see cref="Change"/> makes it, so all the changes run under the lock of the world.
    /// </summary>
    public readonly struct Editor
    {
        private readonly DemoReplicaWorld _world;

        /// <summary>
        /// Makes the editor.
        /// </summary>
        /// <param name="world">The world.</param>
        internal Editor(DemoReplicaWorld world)
        {
            _world = world;
        }

        /// <summary>
        /// Gives the replication data of a virtual machine.
        /// </summary>
        /// <param name="host">The host name.</param>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <returns>The data, or null.</returns>
        public VmReplicationInfo? Get(string host, string vmId) => _world._entries.GetValueOrDefault((HostKey(host), vmId.ToUpperInvariant()));

        /// <summary>
        /// Sets or removes the replication data of a virtual machine.
        /// </summary>
        /// <param name="host">The host name.</param>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="info">The data, or null to remove it.</param>
        public void Set(string host, string vmId, VmReplicationInfo? info)
        {
            var key = (HostKey(host), vmId.ToUpperInvariant());
            if (info is null)
            {
                _world._entries.Remove(key);
            }
            else
            {
                _world._entries[key] = info;
            }
        }

        /// <summary>
        /// Changes the replication data of a virtual machine when the world has it.
        /// </summary>
        /// <param name="host">The host name.</param>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="update">Makes the new data from the old data.</param>
        public void Update(string host, string vmId, Func<VmReplicationInfo, VmReplicationInfo> update)
        {
            if (Get(host, vmId) is { } info)
            {
                Set(host, vmId, update(info));
            }
        }

        /// <summary>
        /// Adds a virtual machine that the world made, or removes it.
        /// </summary>
        /// <param name="host">The host name.</param>
        /// <param name="machine">The virtual machine.</param>
        /// <param name="add">True to add, false to remove.</param>
        public void Machine(string host, VirtualMachine machine, bool add)
        {
            var key = (HostKey(host), machine.Id.ToUpperInvariant());
            if (add)
            {
                _world._machines[key] = machine;
            }
            else
            {
                _world._machines.Remove(key);
            }
        }

        /// <summary>
        /// Gives the Replica server settings of a host.
        /// </summary>
        /// <param name="host">The host name.</param>
        /// <returns>The settings, or null when the world does not know the host.</returns>
        public ReplicaServerSettings? Server(string host) => _world._servers.GetValueOrDefault(HostKey(host));

        /// <summary>
        /// Puts the replication data of a primary virtual machine in the world, and makes its Replica copy on the Replica server.
        /// </summary>
        /// <param name="primaryHost">The host of the primary virtual machine.</param>
        /// <param name="primary">The data of the primary virtual machine.</param>
        /// <param name="state">The replication state of the two copies.</param>
        /// <param name="processors">The number of virtual processors of the copy.</param>
        /// <param name="memoryMB">The memory of the copy in megabytes.</param>
        public void EnablePair(string primaryHost, VmReplicationInfo primary, VmReplicationState state, int processors, long memoryMB)
        {
            VmReplicationInfo source = primary with
            {
                Status = new VmReplicationStatus(VmReplicationMode.Primary, state, VmReplicationHealth.Normal),
            };
            Set(primaryHost, primary.VmId, source);
            Set(primary.ReplicaServer, primary.VmId, source with
            {
                Status = source.Status with { Mode = VmReplicationMode.Replica },
                PowerState = VmState.Off,
            });

            Machine(primary.ReplicaServer, new VirtualMachine
            {
                Id = primary.VmId.ToUpperInvariant(),
                Name = primary.VmName,
                State = VmState.Off,
                ProcessorCount = processors,
                MemoryMB = memoryMB,
                Generation = 2,
                ConfigurationVersion = "11.0",
                Notes = $"Replica of {primary.VmName} on {primary.PrimaryServer}.",
                Health = "OK",
            }, add: true);
        }
    }
}
