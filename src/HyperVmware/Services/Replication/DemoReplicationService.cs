using HyperVmware.Models;
using HyperVmware.Models.Replication;

namespace HyperVmware.Services.Replication;

/// <summary>
/// The replication service for demo mode (--demo). It does not use Hyper-V: it changes the data of a
/// <see cref="DemoReplicaWorld"/> as Hyper-V changes the two copies of a virtual machine.
/// </summary>
public sealed class DemoReplicationService : ReplicationServiceBase
{
    private readonly HostConnection _host;
    private readonly DemoReplicaWorld _world;
    private readonly Func<string, CancellationToken, Task<VirtualMachine?>> _findVm;
    private readonly TimeSpan _delay;

    /// <summary>
    /// Makes the demo service of one host.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="world">The replication data of all demo hosts.</param>
    /// <param name="findVm">Finds a virtual machine of the host by GUID, for its name and power state. Gives null when it is not on the host.</param>
    /// <param name="delay">The time that an operation takes. Null for half a second.</param>
    /// <param name="clock">Gives the time now. Null for <see cref="DateTime.Now"/>.</param>
    public DemoReplicationService(
        HostConnection host,
        DemoReplicaWorld world,
        Func<string, CancellationToken, Task<VirtualMachine?>> findVm,
        TimeSpan? delay = null,
        Func<DateTime>? clock = null)
        : base(clock)
    {
        _host = host;
        _world = world;
        _findVm = findVm;
        _delay = delay ?? TimeSpan.FromMilliseconds(500);
    }

    /// <summary>The name of this host in the replication data.</summary>
    private string HostName => _host.DisplayName;

    /// <inheritdoc />
    protected override Task<ReplicaServerSettings> GetServerSettingsCoreAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_world.Server(HostName) ?? new ReplicaServerSettings());

    /// <inheritdoc />
    protected override async Task SetServerSettingsCoreAsync(ReplicaServerSettings current, ReplicaServerSettings settings, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        _world.SetServer(HostName, settings);
    }

    /// <inheritdoc />
    protected override async Task<VmReplicationInfo> GetReplicationCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        VirtualMachine vm = _world.Machine(HostName, vmId)
            ?? await _findVm(vmId, cancellationToken)
            ?? throw new HyperVServiceException("The virtual machine is not on the host. Refresh the list and try again.");

        VmReplicationInfo info = _world.Entry(HostName, vmId) ?? new VmReplicationInfo { VmId = vmId, VmName = vm.Name };
        return info with { VmId = vmId, VmName = vm.Name, PowerState = vm.State };
    }

    /// <inheritdoc />
    protected override async Task CreateRelationshipCoreAsync(VmReplicationInfo info, VmReplicationSettings settings, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        if (DemoReplicaWorld.HostKey(settings.ReplicaServer) == DemoReplicaWorld.HostKey(HostName))
        {
            throw new HyperVServiceException("The Replica server must be a different server.");
        }

        if (_world.Server(settings.ReplicaServer) is { Enabled: false })
        {
            throw new HyperVServiceException(
                $"The server {settings.ReplicaServer} is not a Replica server. Enable it in Edit > Replica Server Settings on that server.");
        }

        VirtualMachine? vm = await _findVm(info.VmId, cancellationToken);
        var primary = info with
        {
            PrimaryServer = HostName,
            ReplicaServer = settings.ReplicaServer,
            Settings = settings,
            LastReplicationTime = null,
        };
        _world.Change(e => e.EnablePair(HostName, primary, VmReplicationState.ReadyForInitialReplication, vm?.ProcessorCount ?? 2, vm?.MemoryMB ?? 2048));
    }

    /// <inheritdoc />
    protected override async Task StartInitialReplicationCoreAsync(VmReplicationInfo info, InitialReplication initial, CancellationToken cancellationToken)
    {
        if (initial.StartTime is not null)
        {
            // A scheduled start: the state stays "waiting for the initial replication".
            return;
        }

        await StartReplicatingAsync(info.VmId, cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ReverseCoreAsync(VmReplicationInfo info, VmReplicationSettings settings, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DateTime now = Clock();
        _world.Change(e =>
        {
            var replicating = new VmReplicationStatus(VmReplicationMode.Primary, VmReplicationState.Replicating, VmReplicationHealth.Normal);
            VmReplicationInfo reversed = info with
            {
                Status = replicating,
                PrimaryServer = HostName,
                ReplicaServer = settings.ReplicaServer,
                Settings = settings,
                LastReplicationTime = now,
                PowerState = VmState.Off,
            };
            e.Set(HostName, info.VmId, reversed);

            // The original primary virtual machine becomes the Replica.
            e.Set(settings.ReplicaServer, info.VmId, reversed with { Status = replicating with { Mode = VmReplicationMode.Replica } });
        });
    }

    /// <inheritdoc />
    protected override async Task RunActionCoreAsync(VmReplicationInfo info, ReplicationAction action, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        string vmId = info.VmId;
        switch (action)
        {
            case ReplicationAction.StartInitialReplication:
                await StartReplicatingAsync(vmId, cancellationToken);
                break;
            case ReplicationAction.Pause:
                SetState(HostName, vmId, VmReplicationState.Suspended);
                break;
            case ReplicationAction.Resume:
                SetState(HostName, vmId, VmReplicationState.Replicating);
                break;
            case ReplicationAction.Remove:
                _world.Change(e =>
                {
                    e.Set(HostName, vmId, null);
                    e.Set(OtherServer(info), vmId, null);
                });
                break;
            case ReplicationAction.TestFailover:
                StartTest(info);
                break;
            case ReplicationAction.StopTestFailover:
                _world.Change(e =>
                {
                    if (_world.Machine(HostName, info.TestVmId!) is { } test)
                    {
                        e.Machine(HostName, test, add: false);
                    }

                    e.Set(HostName, info.TestVmId!, null);
                    e.Update(HostName, vmId, i => i with { TestVmId = null, TestVmName = null });
                });
                break;
            case ReplicationAction.PreparePlannedFailover:
                SetState(HostName, vmId, VmReplicationState.PreparedForFailover);
                break;
            case ReplicationAction.Failover:
                SetState(HostName, vmId, VmReplicationState.FailedOverWaitingCompletion);
                break;
            case ReplicationAction.CompleteFailover:
                SetState(HostName, vmId, VmReplicationState.FailedOver);
                break;
            case ReplicationAction.CancelFailover:
                SetState(HostName, vmId, VmReplicationState.Replicating);
                break;
            default:
                throw new HyperVServiceException($"Cannot {ReplicationActionText.Verb(action)} in demo mode.");
        }
    }

    /// <summary>
    /// Gives the server of the other copy of a virtual machine.
    /// </summary>
    /// <param name="info">The replication data on this host.</param>
    /// <returns>The Replica server for a primary virtual machine, the primary server for a Replica virtual machine.</returns>
    private static string OtherServer(VmReplicationInfo info) =>
        info.Mode == VmReplicationMode.Primary ? info.ReplicaServer : info.PrimaryServer;

    /// <summary>
    /// Makes the initial copy: the two copies replicate after the delay.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the copies replicate.</returns>
    private async Task StartReplicatingAsync(string vmId, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        DateTime now = Clock();
        _world.Change(e =>
        {
            if (e.Get(HostName, vmId) is not { } info)
            {
                return;
            }

            foreach (string server in new[] { HostName, info.ReplicaServer })
            {
                e.Update(server, vmId, i => i with { Status = i.Status with { State = VmReplicationState.Replicating }, LastReplicationTime = now });
            }
        });
    }

    /// <summary>
    /// Changes the replication state of a virtual machine. The health becomes normal.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="state">The new state.</param>
    private void SetState(string host, string vmId, VmReplicationState state) =>
        _world.Change(e => e.Update(host, vmId, i => i with { Status = i.Status with { State = state, Health = VmReplicationHealth.Normal } }));

    /// <summary>
    /// Makes the test virtual machine of a test failover: a copy with the name "[name] - Test" that is off.
    /// </summary>
    /// <param name="info">The replication data of the Replica virtual machine.</param>
    private void StartTest(VmReplicationInfo info)
    {
        string testId = Guid.NewGuid().ToString().ToUpperInvariant();
        string testName = $"{info.VmName} - Test";
        VirtualMachine source = _world.Machine(HostName, info.VmId) ?? new VirtualMachine { Id = info.VmId, Name = info.VmName };
        _world.Change(e =>
        {
            e.Machine(HostName, source with { Id = testId, Name = testName, State = VmState.Off, Notes = $"Test failover of {info.VmName}." }, add: true);
            e.Set(HostName, testId, new VmReplicationInfo
            {
                VmId = testId,
                VmName = testName,
                Status = new VmReplicationStatus(VmReplicationMode.TestReplica, VmReplicationState.Disabled, VmReplicationHealth.NotApplicable),
                PrimaryServer = info.PrimaryServer,
                ReplicaServer = info.ReplicaServer,
            });
            e.Update(HostName, info.VmId, i => i with { TestVmId = testId, TestVmName = testName });
        });
    }
}
