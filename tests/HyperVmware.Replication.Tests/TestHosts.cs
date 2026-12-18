using HyperVmware.Models;
using HyperVmware.Models.Replication;
using HyperVmware.Services;
using HyperVmware.Services.Power;
using HyperVmware.Services.Replication;
using HyperVmware.ViewModels;

namespace HyperVmware.Replication.Tests;

/// <summary>
/// Two demo hosts that share one <see cref="DemoReplicaWorld"/>: a primary server with one virtual machine,
/// and a Replica server that accepts replication from all authenticated servers. The services do not wait.
/// </summary>
internal sealed class TestHosts
{
    /// <summary>The name of the primary server.</summary>
    public const string PrimaryName = "hv-prod01.contoso.lab";

    /// <summary>The name of the Replica server.</summary>
    public const string ReplicaName = "hv-dr01.contoso.lab";

    /// <summary>The GUID of the virtual machine on the primary server.</summary>
    public const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    /// <summary>The name of the virtual machine.</summary>
    public const string VmName = "Web01";

    private readonly Dictionary<string, VirtualMachine> _primaryVms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes the two hosts. The virtual machine is off.
    /// </summary>
    /// <param name="now">The time now for the services. Null for 2026-12-18 10:00.</param>
    public TestHosts(DateTime? now = null)
    {
        Now = now ?? new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Local);
        World.SetServer(ReplicaName, new ReplicaServerSettings
        {
            Enabled = true,
            Authorization = new[] { new ReplicaAuthorizationEntry(ReplicationRules.AnyServer, @"D:\Replica") },
        });
        _primaryVms[VmId] = new VirtualMachine { Id = VmId, Name = VmName, State = VmState.Off, ProcessorCount = 2, MemoryMB = 4096 };

        Primary = Service(PrimaryName, id => _primaryVms.GetValueOrDefault(id));
        Replica = Service(ReplicaName, _ => null);
        ReplicaPower = new FakePowerService(World, ReplicaName);
    }

    /// <summary>The time now for the services.</summary>
    public DateTime Now { get; }

    /// <summary>The shared replication data.</summary>
    public DemoReplicaWorld World { get; } = new();

    /// <summary>The replication service of the primary server.</summary>
    public DemoReplicationService Primary { get; }

    /// <summary>The replication service of the Replica server.</summary>
    public DemoReplicationService Replica { get; }

    /// <summary>The power service of the Replica server.</summary>
    public FakePowerService ReplicaPower { get; }

    /// <summary>The settings of a new replication to the Replica server.</summary>
    public static VmReplicationSettings Settings => ReplicationRules.DefaultSettings(ReplicaName);

    /// <summary>
    /// Changes the power state of the virtual machine on the primary server.
    /// </summary>
    /// <param name="state">The new state.</param>
    public void SetPrimaryState(VmState state) => _primaryVms[VmId] = _primaryVms[VmId] with { State = state };

    /// <summary>
    /// Enables replication and makes the initial copy.
    /// </summary>
    /// <returns>The replication data of the primary virtual machine.</returns>
    public Task<VmReplicationInfo> EnableAsync() => Primary.EnableAsync(VmId, Settings, InitialReplication.Now);

    /// <summary>
    /// Makes a demo service for a host of this test.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="find">Finds the sample virtual machines of the host.</param>
    /// <returns>The service.</returns>
    private DemoReplicationService Service(string host, Func<string, VirtualMachine?> find) =>
        new(new HostConnection(host), World, (id, _) => Task.FromResult(find(id)), TimeSpan.Zero, () => Now);
}

/// <summary>
/// A power service that changes the virtual machines of a <see cref="DemoReplicaWorld"/> and records the calls.
/// </summary>
internal sealed class FakePowerService(DemoReplicaWorld world, string host) : IVmPowerService
{
    /// <summary>The calls, in order.</summary>
    public List<(string VmId, VmPowerAction Action)> Calls { get; } = new();

    /// <inheritdoc />
    public Task ChangeStateAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken = default)
    {
        Calls.Add((vmId, action));
        world.TrySetPowerState(host, vmId, action == VmPowerAction.PowerOn ? VmState.Running : VmState.Off);
        return Task.CompletedTask;
    }
}

/// <summary>
/// A user prompt that gives a fixed answer and records the questions.
/// </summary>
internal sealed class FakePrompt(bool answer = true) : IUserPrompt
{
    /// <summary>The questions, in order.</summary>
    public List<string> Questions { get; } = new();

    /// <summary>The answer to the questions.</summary>
    public bool Answer { get; set; } = answer;

    /// <inheritdoc />
    public bool Confirm(string title, string text)
    {
        Questions.Add(text);
        return Answer;
    }

    /// <inheritdoc />
    public void Inform(string title, string text)
    {
    }

    /// <inheritdoc />
    public void ShowError(string title, string text)
    {
    }
}

/// <summary>
/// An <see cref="IProgress{T}"/> that calls its action on the same thread, so that the tests see all the reports.
/// </summary>
/// <param name="action">The action.</param>
internal sealed class SyncProgress(Action<VmTransferProgress> action) : IProgress<VmTransferProgress>
{
    /// <inheritdoc />
    public void Report(VmTransferProgress value) => action(value);
}
