namespace HyperVmware.Models.Replication;

/// <summary>
/// Gives the texts of the replication operations: the error texts of the services, the progress texts and the result
/// texts of the dialogs. All the texts are in one place, so that they are the same in all the dialogs.
/// </summary>
public static class ReplicationActionText
{
    /// <summary>
    /// Gives the operation as a verb phrase for "Cannot ..." error texts, for example "start the test failover".
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The verb phrase.</returns>
    public static string Verb(ReplicationAction action) => action switch
    {
        ReplicationAction.Enable => "enable replication",
        ReplicationAction.StartInitialReplication => "start the initial replication",
        ReplicationAction.Pause => "pause replication",
        ReplicationAction.Resume => "resume replication",
        ReplicationAction.Remove => "remove replication",
        ReplicationAction.TestFailover => "start the test failover",
        ReplicationAction.StopTestFailover => "stop the test failover",
        ReplicationAction.PreparePlannedFailover => "prepare the planned failover",
        ReplicationAction.Failover => "fail over",
        ReplicationAction.CompleteFailover => "complete the failover",
        ReplicationAction.CancelFailover => "cancel the failover",
        ReplicationAction.Reverse => "reverse replication",
        _ => "do the replication operation",
    };

    /// <summary>
    /// Gives the progress text of an operation while it runs, for example "Starting the test failover".
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The progress text.</returns>
    public static string Step(ReplicationAction action) => action switch
    {
        ReplicationAction.Enable => "Enabling replication",
        ReplicationAction.StartInitialReplication => "Starting the initial replication",
        ReplicationAction.Pause => "Pausing replication",
        ReplicationAction.Resume => "Resuming replication",
        ReplicationAction.Remove => "Removing replication",
        ReplicationAction.TestFailover => "Starting the test failover",
        ReplicationAction.StopTestFailover => "Deleting the test virtual machine",
        ReplicationAction.PreparePlannedFailover => "Sending the last changes to the Replica server",
        ReplicationAction.Failover => "Failing over to the latest recovery point",
        ReplicationAction.CompleteFailover => "Completing the failover",
        ReplicationAction.CancelFailover => "Canceling the failover",
        ReplicationAction.Reverse => "Reversing replication",
        _ => "Working",
    };

    /// <summary>
    /// Gives the result text of an operation that is complete.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <param name="info">The replication data after the operation.</param>
    /// <returns>The result text.</returns>
    public static string Done(ReplicationAction action, VmReplicationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return action switch
        {
            ReplicationAction.Enable => info.State == VmReplicationState.ReadyForInitialReplication
                ? $"Replication to {info.ReplicaServer} is enabled. The initial replication starts at the scheduled time."
                : $"Replication to {info.ReplicaServer} is enabled.",
            ReplicationAction.StartInitialReplication => "The initial replication started.",
            ReplicationAction.Pause => "Replication is paused.",
            ReplicationAction.Resume => "Replication continues.",
            ReplicationAction.Remove => "Replication is removed. The virtual machine on the other server was not deleted.",
            ReplicationAction.TestFailover => $"The test virtual machine {info.TestVmName} is ready. Its network adapters are not connected.",
            ReplicationAction.StopTestFailover => "The test virtual machine is deleted.",
            ReplicationAction.PreparePlannedFailover => "The last changes are on the Replica server. Fail over the Replica virtual machine now.",
            ReplicationAction.Failover => "The virtual machine failed over. Start it, then complete the failover or reverse replication.",
            ReplicationAction.CompleteFailover => "The failover is complete.",
            ReplicationAction.CancelFailover => "The failover is canceled. The virtual machine is a Replica again.",
            ReplicationAction.Reverse => $"Replication is reversed. The changes now go to {info.ReplicaServer}.",
            _ => "Done.",
        };
    }

    /// <summary>
    /// Gives the question to ask before an operation that changes much or cannot be undone. Null when the operation needs no question.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <param name="info">The replication data before the operation.</param>
    /// <returns>The question, or null.</returns>
    public static string? Confirmation(ReplicationAction action, VmReplicationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return action switch
        {
            ReplicationAction.Remove =>
                $"Remove replication from {info.VmName}? The changes stop going to the other server. "
                + "The virtual machine on the other server is not deleted, and you must enable replication again with a new initial copy.",
            ReplicationAction.Failover =>
                $"Fail over {info.VmName} to the latest recovery point? Use this only when the primary virtual machine is not available, "
                + "or after you prepared a planned failover on the primary server.",
            ReplicationAction.CompleteFailover =>
                $"Complete the failover of {info.VmName}? All the other recovery points are deleted. You cannot undo this operation.",
            ReplicationAction.CancelFailover =>
                $"Cancel the failover of {info.VmName}? The changes since the failover are lost, and the virtual machine becomes a Replica again.",
            _ => null,
        };
    }
}
