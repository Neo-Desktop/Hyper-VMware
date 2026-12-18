namespace HyperVmware.Models;

/// <summary>
/// The Hyper-V Replica role of a virtual machine. The values are the ReplicationMode values of Msvm_ComputerSystem.
/// </summary>
public enum VmReplicationMode
{
    /// <summary>Replication is not enabled.</summary>
    None = 0,

    /// <summary>The virtual machine sends its changes to a Replica server.</summary>
    Primary = 1,

    /// <summary>The virtual machine is the copy on the Replica server. It gets the changes of the primary virtual machine.</summary>
    Replica = 2,

    /// <summary>The virtual machine is a test copy that a test failover made.</summary>
    TestReplica = 3,

    /// <summary>The virtual machine is the copy on an extended (second) Replica server.</summary>
    ExtendedReplica = 4,
}

/// <summary>
/// The replication state of a virtual machine. The values are the ReplicationState values of Msvm_ComputerSystem
/// and Msvm_ReplicationRelationship. The names are the names that Hyper-V Manager and PowerShell show.
/// </summary>
public enum VmReplicationState
{
    /// <summary>Replication is not enabled.</summary>
    Disabled = 0,

    /// <summary>Replication is enabled, but the initial copy has not started.</summary>
    ReadyForInitialReplication = 1,

    /// <summary>The initial copy is in progress.</summary>
    InitialReplicationInProgress = 2,

    /// <summary>The changes go to the Replica server at each replication interval.</summary>
    Replicating = 3,

    /// <summary>A planned failover sent the last changes. The primary virtual machine waits for the failover on the Replica server.</summary>
    PreparedForFailover = 4,

    /// <summary>The Replica virtual machine failed over. The failover is not complete: you can still cancel it.</summary>
    FailedOverWaitingCompletion = 5,

    /// <summary>The failover is complete. The recovery points were removed.</summary>
    FailedOver = 6,

    /// <summary>Replication is paused.</summary>
    Suspended = 7,

    /// <summary>Replication stopped because of an error.</summary>
    Critical = 8,

    /// <summary>The primary and the Replica are not in sync. Resynchronization must start.</summary>
    WaitingForResynchronization = 9,

    /// <summary>Resynchronization is in progress.</summary>
    Resynchronizing = 10,

    /// <summary>Resynchronization is paused.</summary>
    ResynchronizationSuspended = 11,

    /// <summary>A failover is in progress.</summary>
    FailoverInProgress = 12,

    /// <summary>A failback is in progress.</summary>
    FailbackInProgress = 13,

    /// <summary>A failback is complete.</summary>
    FailbackComplete = 14,
}

/// <summary>
/// The replication health of a virtual machine. The values are the ReplicationHealth values of Msvm_ComputerSystem.
/// </summary>
public enum VmReplicationHealth
{
    /// <summary>Replication is not enabled.</summary>
    NotApplicable = 0,

    /// <summary>Replication works correctly.</summary>
    Normal = 1,

    /// <summary>Replication works, but some replication cycles were missed.</summary>
    Warning = 2,

    /// <summary>Replication does not work.</summary>
    Critical = 3,
}

/// <summary>
/// The replication role, state and health of a virtual machine. The VM list reads these values with the other
/// values of Msvm_ComputerSystem, so that the summary page can show them without an extra query.
/// </summary>
/// <param name="Mode">The replication role.</param>
/// <param name="State">The replication state.</param>
/// <param name="Health">The replication health.</param>
public readonly record struct VmReplicationStatus(VmReplicationMode Mode, VmReplicationState State, VmReplicationHealth Health)
{
    /// <summary>The status of a virtual machine without replication.</summary>
    public static VmReplicationStatus None => default;

    /// <summary>True when the virtual machine has a replication role.</summary>
    public bool IsEnabled => Mode != VmReplicationMode.None;

    /// <summary>
    /// Makes a status from the raw WMI values. A value that this version does not know becomes the "not known" value
    /// of its type: no role, the critical state, or the not applicable health.
    /// </summary>
    /// <param name="mode">The ReplicationMode value.</param>
    /// <param name="state">The ReplicationState value.</param>
    /// <param name="health">The ReplicationHealth value.</param>
    /// <returns>The status.</returns>
    public static VmReplicationStatus FromWmi(int mode, int state, int health)
    {
        var m = (VmReplicationMode)mode;
        var s = (VmReplicationState)state;
        var h = (VmReplicationHealth)health;
        return new VmReplicationStatus(
            Enum.IsDefined(m) ? m : VmReplicationMode.None,
            Enum.IsDefined(s) ? s : VmReplicationState.Critical,
            Enum.IsDefined(h) ? h : VmReplicationHealth.NotApplicable);
    }
}

/// <summary>
/// Gives the texts of the replication values. The summary page, the VM list and the Replication dialog use the same texts.
/// </summary>
public static class VmReplicationText
{
    /// <summary>
    /// Gives the text of a replication role.
    /// </summary>
    /// <param name="mode">The role.</param>
    /// <returns>The text, for example "Primary".</returns>
    public static string Mode(VmReplicationMode mode) => mode switch
    {
        VmReplicationMode.Primary => "Primary",
        VmReplicationMode.Replica => "Replica",
        VmReplicationMode.TestReplica => "Test replica",
        VmReplicationMode.ExtendedReplica => "Extended replica",
        _ => "Not enabled",
    };

    /// <summary>
    /// Gives the text of a replication state.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The text, for example "Replicating".</returns>
    public static string State(VmReplicationState state) => state switch
    {
        VmReplicationState.Disabled => "Disabled",
        VmReplicationState.ReadyForInitialReplication => "Waiting for the initial replication",
        VmReplicationState.InitialReplicationInProgress => "Initial replication in progress",
        VmReplicationState.Replicating => "Replicating",
        VmReplicationState.PreparedForFailover => "Prepared for planned failover",
        VmReplicationState.FailedOverWaitingCompletion => "Failed over (not complete)",
        VmReplicationState.FailedOver => "Failed over",
        VmReplicationState.Suspended => "Paused",
        VmReplicationState.Critical => "Error",
        VmReplicationState.WaitingForResynchronization => "Resynchronization required",
        VmReplicationState.Resynchronizing => "Resynchronizing",
        VmReplicationState.ResynchronizationSuspended => "Resynchronization paused",
        VmReplicationState.FailoverInProgress => "Failover in progress",
        VmReplicationState.FailbackInProgress => "Failback in progress",
        VmReplicationState.FailbackComplete => "Failback complete",
        _ => state.ToString(),
    };

    /// <summary>
    /// Gives the text of a replication health.
    /// </summary>
    /// <param name="health">The health.</param>
    /// <returns>The text, for example "Normal".</returns>
    public static string Health(VmReplicationHealth health) => health switch
    {
        VmReplicationHealth.Normal => "Normal",
        VmReplicationHealth.Warning => "Warning",
        VmReplicationHealth.Critical => "Critical",
        _ => "-",
    };

    /// <summary>
    /// Gives a one-line text of a status for the summary page, for example "Primary, Replicating (Normal)".
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns>The text. "Not enabled" when the virtual machine has no replication role.</returns>
    public static string Summary(VmReplicationStatus status) =>
        status.IsEnabled
            ? $"{Mode(status.Mode)}, {State(status.State)} ({Health(status.Health)})"
            : Mode(VmReplicationMode.None);
}
