using HyperVmware.Models;
using HyperVmware.Models.Replication;
using HyperVmware.Services.Power;

namespace HyperVmware.Services.Replication;

/// <summary>
/// The choices of a planned failover.
/// </summary>
/// <param name="Reverse">True to reverse the replication after the failover, so that the changes go back to the original primary server.</param>
/// <param name="StartReplica">True to start the virtual machine on the Replica server after the failover.</param>
public sealed record PlannedFailoverOptions(bool Reverse = true, bool StartReplica = true);

/// <summary>
/// The result of a planned failover.
/// </summary>
/// <param name="Complete">True when all the steps were done. False when only the primary server was prepared.</param>
/// <param name="Text">The result text for the user.</param>
public sealed record PlannedFailoverResult(bool Complete, string Text);

/// <summary>
/// Does a planned failover across two hosts, as the Planned Failover dialog of Hyper-V Manager does:
/// <list type="number">
/// <item>On the primary server: send the last changes (the virtual machine must be off).</item>
/// <item>On the Replica server: fail over to the latest recovery point.</item>
/// <item>On the Replica server: reverse the replication, so that the changes go back to the original primary server.</item>
/// <item>On the Replica server: start the virtual machine.</item>
/// </list>
/// The Replica server must be a host that the application is connected to. When it is not, the class does only step 1,
/// and the user does the other steps on the Replica server.
/// </summary>
public sealed class PlannedFailover
{
    private readonly IReplicationService _primary;
    private readonly IReplicationService? _replica;
    private readonly IVmPowerService? _replicaPower;

    /// <summary>
    /// Makes the planned failover.
    /// </summary>
    /// <param name="primary">The replication service of the primary server.</param>
    /// <param name="replica">The replication service of the Replica server. Null when the application is not connected to it.</param>
    /// <param name="replicaPower">The power service of the Replica server, to start the virtual machine. Null to not start it.</param>
    public PlannedFailover(IReplicationService primary, IReplicationService? replica, IVmPowerService? replicaPower)
    {
        _primary = primary ?? throw new ArgumentNullException(nameof(primary));
        _replica = replica;
        _replicaPower = replicaPower;
    }

    /// <summary>True when the class can do the steps on the Replica server.</summary>
    public bool CanReachReplica => _replica is not null;

    /// <summary>
    /// Gives the texts of the steps that <see cref="RunAsync"/> does with these choices, for the dialog.
    /// </summary>
    /// <param name="options">The choices.</param>
    /// <param name="replicaServer">The name of the Replica server.</param>
    /// <returns>The step texts, in order.</returns>
    public IReadOnlyList<string> Steps(PlannedFailoverOptions options, string replicaServer)
    {
        ArgumentNullException.ThrowIfNull(options);
        var steps = new List<string> { "Send the last changes to the Replica server" };
        if (_replica is null)
        {
            steps.Add($"You fail over the Replica virtual machine on {replicaServer} (this application is not connected to it)");
            return steps;
        }

        steps.Add($"Fail over the Replica virtual machine on {replicaServer}");
        if (options.Reverse)
        {
            steps.Add("Reverse replication to this server");
        }

        if (options.StartReplica && _replicaPower is not null)
        {
            steps.Add($"Start the virtual machine on {replicaServer}");
        }

        return steps;
    }

    /// <summary>
    /// Does the planned failover. A primary virtual machine that is already prepared is not prepared again.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID. Hyper-V gives the Replica virtual machine the same GUID.</param>
    /// <param name="options">The choices.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation between two steps.</param>
    /// <returns>The result.</returns>
    /// <exception cref="HyperVServiceException">A step failed. The steps before it stay done.</exception>
    public async Task<PlannedFailoverResult> RunAsync(
        string vmId, PlannedFailoverOptions options, IProgress<VmTransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        VmReplicationInfo primary = await _primary.GetReplicationAsync(vmId, cancellationToken);
        int total = Steps(options, primary.ReplicaServer).Count;
        int done = 0;

        // Reports the start of the next step.
        void Next(ReplicationAction action) =>
            progress?.Report(new VmTransferProgress(done++ * 100 / total, ReplicationActionText.Step(action)));

        Next(ReplicationAction.PreparePlannedFailover);
        if (primary.State != VmReplicationState.PreparedForFailover)
        {
            primary = await _primary.RunAsync(vmId, ReplicationAction.PreparePlannedFailover, null, cancellationToken);
        }

        if (_replica is null)
        {
            progress?.Report(new VmTransferProgress(100, ReplicationActionText.Step(ReplicationAction.PreparePlannedFailover)));
            return new PlannedFailoverResult(
                false,
                $"The last changes are on {primary.ReplicaServer}. Connect to {primary.ReplicaServer}, then fail over the Replica virtual machine "
                + "and reverse replication there.");
        }

        Next(ReplicationAction.Failover);
        VmReplicationInfo replica = await _replica.RunAsync(vmId, ReplicationAction.Failover, null, cancellationToken);
        var text = new List<string> { $"{replica.VmName} failed over to {primary.ReplicaServer}." };

        if (options.Reverse)
        {
            Next(ReplicationAction.Reverse);
            VmReplicationSettings reverse = ReplicationRules.ReverseSettings(replica with { PrimaryServer = OriginalPrimary(primary, replica) });
            replica = await _replica.ReverseAsync(vmId, reverse, cancellationToken);
            text.Add($"Replication now goes to {replica.ReplicaServer}.");
        }
        else
        {
            text.Add("Complete the failover or reverse replication on the Replica server.");
        }

        if (options.StartReplica && _replicaPower is not null)
        {
            progress?.Report(new VmTransferProgress(done++ * 100 / total, $"Starting the virtual machine on {primary.ReplicaServer}"));
            await _replicaPower.ChangeStateAsync(vmId, VmPowerAction.PowerOn, cancellationToken);
            text.Add("The virtual machine is starting.");
        }

        progress?.Report(new VmTransferProgress(100, "Planned failover complete"));
        return new PlannedFailoverResult(true, string.Join(" ", text));
    }

    /// <summary>
    /// Gives the name of the original primary server. The Replica server knows it; the primary server data is the fallback.
    /// </summary>
    /// <param name="primary">The data on the primary server.</param>
    /// <param name="replica">The data on the Replica server.</param>
    /// <returns>The server name.</returns>
    private static string OriginalPrimary(VmReplicationInfo primary, VmReplicationInfo replica) =>
        replica.PrimaryServer.Length > 0 ? replica.PrimaryServer : primary.PrimaryServer;
}
