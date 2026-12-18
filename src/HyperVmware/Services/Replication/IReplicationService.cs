using HyperVmware.Models;
using HyperVmware.Models.Replication;

namespace HyperVmware.Services.Replication;

/// <summary>
/// The Hyper-V Replica operations of one host: the Replica server settings of the host, and the replication of its virtual machines.
/// </summary>
public interface IReplicationService
{
    /// <summary>
    /// Reads the Replica server settings of the host.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<ReplicaServerSettings> GetServerSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the Replica server settings of the host, the authorization entries included.
    /// </summary>
    /// <param name="settings">The new settings.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host uses the new settings.</returns>
    /// <exception cref="HyperVServiceException">The settings are not correct, or the change failed.</exception>
    Task SetServerSettingsAsync(ReplicaServerSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the replication data of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The replication data. Its mode is <see cref="VmReplicationMode.None"/> when replication is not enabled.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VmReplicationInfo> GetReplicationAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables replication on a virtual machine and starts or schedules the initial replication.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The replication settings.</param>
    /// <param name="initial">How and when the initial replication starts.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The replication data after the operation.</returns>
    /// <exception cref="HyperVServiceException">The request is not correct, or the operation failed.</exception>
    Task<VmReplicationInfo> EnableAsync(
        string vmId,
        VmReplicationSettings settings,
        InitialReplication initial,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the changes of a virtual machine that failed over back to its original primary server (reverse replication).
    /// </summary>
    /// <param name="vmId">The virtual machine GUID on this host.</param>
    /// <param name="settings">The replication settings. The Replica server is the original primary server.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The replication data after the operation.</returns>
    /// <exception cref="HyperVServiceException">The request is not correct, or the operation failed.</exception>
    Task<VmReplicationInfo> ReverseAsync(string vmId, VmReplicationSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Does an operation that needs no other values: start the initial replication, pause, resume, remove,
    /// test failover, stop the test failover, prepare a planned failover, fail over, complete or cancel a failover.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="action">The operation. Not <see cref="ReplicationAction.Enable"/> and not <see cref="ReplicationAction.Reverse"/>.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The replication data after the operation.</returns>
    /// <exception cref="HyperVServiceException">The role or the state of the virtual machine does not permit the operation, or the operation failed.</exception>
    Task<VmReplicationInfo> RunAsync(
        string vmId,
        ReplicationAction action,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
