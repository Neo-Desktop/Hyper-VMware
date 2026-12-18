namespace HyperVmware.Models.Replication;

/// <summary>
/// The authentication that a primary server and a Replica server use. The values are the AuthenticationType values of
/// Msvm_ReplicationSettingData.
/// </summary>
public enum ReplicationAuthentication
{
    /// <summary>Kerberos over HTTP. The data is not encrypted on the network. The servers must be in the same domain or in trusted domains.</summary>
    Kerberos = 1,

    /// <summary>A certificate over HTTPS. The data is encrypted on the network.</summary>
    Certificate = 2,
}

/// <summary>
/// How the first copy of the virtual machine goes to the Replica server. The values are the InitialReplicationType values of
/// Msvm_ReplicationService.StartReplication.
/// </summary>
public enum InitialReplicationMethod
{
    /// <summary>Send the copy over the network.</summary>
    Network = 1,

    /// <summary>Write the copy to a folder. You move the folder to the Replica server and import it there.</summary>
    Export = 2,
}

/// <summary>
/// The operations of Hyper-V Replica on one virtual machine. <see cref="ReplicationRules.ActionProblem"/> tells
/// which operations the role and the state of the virtual machine permit.
/// </summary>
public enum ReplicationAction
{
    /// <summary>Enable replication on a primary virtual machine.</summary>
    Enable,

    /// <summary>Start the initial replication that was not started when replication was enabled.</summary>
    StartInitialReplication,

    /// <summary>Pause the replication.</summary>
    Pause,

    /// <summary>Continue a paused replication.</summary>
    Resume,

    /// <summary>Remove replication. The other copy of the virtual machine stays.</summary>
    Remove,

    /// <summary>Make a test virtual machine from the latest recovery point on the Replica server. Replication continues.</summary>
    TestFailover,

    /// <summary>Delete the test virtual machine.</summary>
    StopTestFailover,

    /// <summary>On the primary server: send the last changes before a planned failover. The virtual machine must be off.</summary>
    PreparePlannedFailover,

    /// <summary>On the Replica server: start the failover to the latest recovery point.</summary>
    Failover,

    /// <summary>On the Replica server: make the failover permanent. The other recovery points are deleted.</summary>
    CompleteFailover,

    /// <summary>On the Replica server: cancel the failover. The Replica virtual machine goes back to the replica role.</summary>
    CancelFailover,

    /// <summary>On the Replica server after a failover: send the changes back to the original primary server.</summary>
    Reverse,
}

/// <summary>
/// The replication settings of one virtual machine: the Enable Replication wizard of Hyper-V Manager collects the same values.
/// </summary>
public sealed record VmReplicationSettings
{
    /// <summary>The name of the Replica server, for example "hv-dr01.contoso.com".</summary>
    public required string ReplicaServer { get; init; }

    /// <summary>The port of the Replica server: 80 for Kerberos (HTTP) and 443 for a certificate (HTTPS) by default.</summary>
    public int Port { get; init; } = ReplicationRules.KerberosPort;

    /// <summary>The authentication type.</summary>
    public ReplicationAuthentication Authentication { get; init; } = ReplicationAuthentication.Kerberos;

    /// <summary>The thumbprint of the certificate for certificate authentication. Empty for Kerberos.</summary>
    public string CertificateThumbprint { get; init; } = string.Empty;

    /// <summary>The time between two replication cycles in seconds: 30, 300 or 900.</summary>
    public int IntervalSeconds { get; init; } = 300;

    /// <summary>The number of additional hourly recovery points, from 0 to 24. Zero keeps only the latest recovery point.</summary>
    public int RecoveryPoints { get; init; }

    /// <summary>The hours between two application-consistent (VSS) recovery points, from 1 to 12. Zero does not make them.</summary>
    public int AppConsistentIntervalHours { get; init; }

    /// <summary>True to compress the data that goes on the network.</summary>
    public bool Compression { get; init; } = true;
}

/// <summary>
/// How and when the initial copy starts.
/// </summary>
/// <param name="Method">How the copy goes to the Replica server.</param>
/// <param name="ExportPath">The folder on the primary host for <see cref="InitialReplicationMethod.Export"/>. Empty for the network.</param>
/// <param name="StartTime">The time to start the copy, in local time. Null starts it immediately.</param>
public sealed record InitialReplication(InitialReplicationMethod Method, string ExportPath = "", DateTime? StartTime = null)
{
    /// <summary>Send the copy over the network immediately.</summary>
    public static InitialReplication Now { get; } = new(InitialReplicationMethod.Network);
}

/// <summary>
/// The replication data of one virtual machine on one host.
/// </summary>
public sealed record VmReplicationInfo
{
    /// <summary>The virtual machine GUID.</summary>
    public required string VmId { get; init; }

    /// <summary>The virtual machine name.</summary>
    public required string VmName { get; init; }

    /// <summary>The power state of the virtual machine.</summary>
    public VmState PowerState { get; init; } = VmState.Off;

    /// <summary>The replication role, state and health.</summary>
    public VmReplicationStatus Status { get; init; }

    /// <summary>The name of the primary server. Empty when replication is not enabled.</summary>
    public string PrimaryServer { get; init; } = string.Empty;

    /// <summary>The name of the Replica server. Empty when replication is not enabled.</summary>
    public string ReplicaServer { get; init; } = string.Empty;

    /// <summary>The replication settings. Null when replication is not enabled.</summary>
    public VmReplicationSettings? Settings { get; init; }

    /// <summary>The time of the last replication cycle, in local time. Null when there was no cycle.</summary>
    public DateTime? LastReplicationTime { get; init; }

    /// <summary>The GUID of the test virtual machine of a test failover. Null when there is no test virtual machine.</summary>
    public string? TestVmId { get; init; }

    /// <summary>The name of the test virtual machine of a test failover. Null when there is no test virtual machine.</summary>
    public string? TestVmName { get; init; }

    /// <summary>The role of the virtual machine.</summary>
    public VmReplicationMode Mode => Status.Mode;

    /// <summary>The replication state of the virtual machine.</summary>
    public VmReplicationState State => Status.State;
}

/// <summary>
/// One primary server that can send replication to this Replica server, and the folder for its replica files.
/// The values are the values of Msvm_ReplicationAuthorizationSettingData.
/// </summary>
/// <param name="PrimaryServer">The name of the primary server, a name with wildcards (for example "*.contoso.com"), or "*" for all authenticated servers.</param>
/// <param name="StorageLocation">The folder on this host for the replica files of the virtual machines of the primary server.</param>
/// <param name="TrustGroup">The trust group. Servers in the same trust group can move the replication between them. Can be empty.</param>
public sealed record ReplicaAuthorizationEntry(string PrimaryServer, string StorageLocation, string TrustGroup = "")
{
    /// <summary>True when the entry permits all authenticated servers.</summary>
    public bool IsAnyServer => PrimaryServer.Trim() == ReplicationRules.AnyServer;
}

/// <summary>
/// The Hyper-V Replica server settings of one host (Hyper-V Settings > Replication Configuration in Hyper-V Manager).
/// The values are the values of Msvm_ReplicationServiceSettingData and the authorization entries.
/// </summary>
public sealed record ReplicaServerSettings
{
    /// <summary>True when this host can get replication from primary servers.</summary>
    public bool Enabled { get; init; }

    /// <summary>True to permit Kerberos authentication over HTTP.</summary>
    public bool AllowKerberos { get; init; } = true;

    /// <summary>The HTTP port for Kerberos authentication.</summary>
    public int KerberosPort { get; init; } = ReplicationRules.KerberosPort;

    /// <summary>True to permit certificate authentication over HTTPS.</summary>
    public bool AllowCertificate { get; init; }

    /// <summary>The HTTPS port for certificate authentication.</summary>
    public int CertificatePort { get; init; } = ReplicationRules.CertificatePort;

    /// <summary>The thumbprint of the server certificate for certificate authentication.</summary>
    public string CertificateThumbprint { get; init; } = string.Empty;

    /// <summary>The primary servers that can send replication to this host.</summary>
    public IReadOnlyList<ReplicaAuthorizationEntry> Authorization { get; init; } = Array.Empty<ReplicaAuthorizationEntry>();

    /// <summary>
    /// Compares two settings by value, the authorization entries included.
    /// </summary>
    /// <param name="other">The other settings.</param>
    /// <returns>True when all the values are the same.</returns>
    public bool Equals(ReplicaServerSettings? other) =>
        other is not null
        && Enabled == other.Enabled
        && AllowKerberos == other.AllowKerberos
        && KerberosPort == other.KerberosPort
        && AllowCertificate == other.AllowCertificate
        && CertificatePort == other.CertificatePort
        && CertificateThumbprint == other.CertificateThumbprint
        && Authorization.SequenceEqual(other.Authorization);

    /// <summary>
    /// Gives a hash code that agrees with <see cref="Equals(ReplicaServerSettings?)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(Enabled, AllowKerberos, KerberosPort, AllowCertificate, CertificatePort, CertificateThumbprint, Authorization.Count);
}
