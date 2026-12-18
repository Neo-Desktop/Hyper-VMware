using HyperVmware.Services;
using HyperVmware.Services.Replication;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the Hyper-V Replica services.
/// </summary>
public partial class App
{
    /// <summary>The replication services of the real hosts, by connection. A planned failover uses the services of two hosts.</summary>
    private static readonly Dictionary<HostConnection, IReplicationService> ReplicationServices = new();

    /// <summary>
    /// Gets the replication service for a host. With --demo on the command line, the service is
    /// <see cref="DemoReplicationService"/>, which changes only the shared demo data of <see cref="DemoReplicaWorld"/>.
    /// For a real host, the service of each host is kept, so that it does not connect each time.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IReplicationService GetReplicationService(HostConnection connection)
    {
        if (IsDemo)
        {
            var machines = new DemoHyperVService(connection);
            return new DemoReplicationService(
                connection,
                DemoReplicaWorld.Shared,
                async (id, token) => (await machines.GetVirtualMachinesAsync(token))
                    .FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase)));
        }

        lock (ReplicationServices)
        {
            if (!ReplicationServices.TryGetValue(connection, out IReplicationService? service))
            {
                service = new WmiReplicationService(connection);
                ReplicationServices[connection] = service;
            }

            return service;
        }
    }
}
