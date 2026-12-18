using System.Globalization;
using HyperVmware.Models.Replication;

namespace HyperVmware.Services.Replication;

/// <summary>
/// Changes the replication records to the property values of the Hyper-V WMI classes, and back.
/// The class does not use WMI, so that the unit tests can check the names and the values on all platforms.
/// The WMI service reads and writes the WMI objects with these values.
/// </summary>
public static class ReplicationWmiValues
{
    /// <summary>The RequestedState value of RequestReplicationStateChange that prepares a planned failover (PowerShell: Start-VMFailover -Prepare).</summary>
    public const ushort PrepareForFailoverState = 4;

    /// <summary>The RequestedState value of RequestReplicationStateChange that pauses the replication.</summary>
    public const ushort SuspendState = 7;

    /// <summary>The RequestedState value of RequestReplicationStateChange that continues the replication.</summary>
    public const ushort ResumeState = 3;

    /// <summary>The AllowedAuthenticationType bit for Kerberos.</summary>
    private const int KerberosBit = 1;

    /// <summary>The AllowedAuthenticationType bit for certificates.</summary>
    private const int CertificateBit = 2;

    /// <summary>
    /// Gives the Msvm_ReplicationSettingData values of the replication settings of a virtual machine.
    /// </summary>
    /// <param name="settings">The settings. <see cref="ReplicationRules.SettingsProblem"/> permits them.</param>
    /// <returns>The values, by property name. The numbers have the WMI types (uint16).</returns>
    public static IReadOnlyDictionary<string, object> SettingsProperties(VmReplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        bool certificate = settings.Authentication == ReplicationAuthentication.Certificate;
        return new Dictionary<string, object>
        {
            ["RecoveryConnectionPoint"] = settings.ReplicaServer.Trim(),
            ["RecoveryServerPortNumber"] = (ushort)settings.Port,
            ["AuthenticationType"] = (ushort)settings.Authentication,
            ["CertificateThumbPrint"] = certificate ? ReplicationRules.NormalizeThumbprint(settings.CertificateThumbprint) : string.Empty,
            ["ReplicationInterval"] = (ushort)settings.IntervalSeconds,
            ["RecoveryHistory"] = (ushort)settings.RecoveryPoints,
            ["ApplicationConsistentSnapshotInterval"] = (ushort)settings.AppConsistentIntervalHours,
            ["CompressionEnabled"] = settings.Compression,
        };
    }

    /// <summary>
    /// Makes the replication settings from the values of an Msvm_ReplicationSettingData.
    /// </summary>
    /// <param name="read">Reads a property by name. Gives null when the property is not there.</param>
    /// <returns>The settings, or null when the values do not name a Replica server.</returns>
    public static VmReplicationSettings? SettingsFrom(Func<string, object?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        string server = Text(read("RecoveryConnectionPoint"));
        if (server.Length == 0)
        {
            server = Text(read("RecoveryHostSystem"));
        }

        if (server.Length == 0)
        {
            return null;
        }

        var authentication = (ReplicationAuthentication)Number(read("AuthenticationType"), (int)ReplicationAuthentication.Kerberos);
        if (!Enum.IsDefined(authentication))
        {
            authentication = ReplicationAuthentication.Kerberos;
        }

        return new VmReplicationSettings
        {
            ReplicaServer = server,
            Port = Number(read("RecoveryServerPortNumber"), ReplicationRules.DefaultPort(authentication)),
            Authentication = authentication,
            CertificateThumbprint = Text(read("CertificateThumbPrint")),
            IntervalSeconds = Number(read("ReplicationInterval"), 300),
            RecoveryPoints = Number(read("RecoveryHistory"), 0),
            AppConsistentIntervalHours = Number(read("ApplicationConsistentSnapshotInterval"), 0),
            Compression = read("CompressionEnabled") is not false,
        };
    }

    /// <summary>
    /// Gives the Msvm_ReplicationServiceSettingData values of the Replica server settings of a host.
    /// The authorization entries are separate objects: see <see cref="AuthorizationProperties"/>.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The values, by property name. The numbers have the WMI types (uint16).</returns>
    public static IReadOnlyDictionary<string, object> ServerProperties(ReplicaServerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        int allowed = (settings.AllowKerberos ? KerberosBit : 0) | (settings.AllowCertificate ? CertificateBit : 0);
        return new Dictionary<string, object>
        {
            ["RecoveryServerEnabled"] = settings.Enabled,
            ["AllowedAuthenticationType"] = (ushort)allowed,
            ["HttpPort"] = (ushort)settings.KerberosPort,
            ["HttpsPort"] = (ushort)settings.CertificatePort,
            ["CertificateThumbPrint"] = settings.AllowCertificate ? ReplicationRules.NormalizeThumbprint(settings.CertificateThumbprint) : string.Empty,
        };
    }

    /// <summary>
    /// Makes the Replica server settings from the values of an Msvm_ReplicationServiceSettingData and the authorization entries.
    /// </summary>
    /// <param name="read">Reads a property by name. Gives null when the property is not there.</param>
    /// <param name="authorization">The authorization entries.</param>
    /// <returns>The settings.</returns>
    public static ReplicaServerSettings ServerFrom(Func<string, object?> read, IReadOnlyList<ReplicaAuthorizationEntry> authorization)
    {
        ArgumentNullException.ThrowIfNull(read);
        int allowed = Number(read("AllowedAuthenticationType"), KerberosBit);
        return new ReplicaServerSettings
        {
            Enabled = read("RecoveryServerEnabled") is true,
            AllowKerberos = (allowed & KerberosBit) != 0,
            KerberosPort = Number(read("HttpPort"), ReplicationRules.KerberosPort),
            AllowCertificate = (allowed & CertificateBit) != 0,
            CertificatePort = Number(read("HttpsPort"), ReplicationRules.CertificatePort),
            CertificateThumbprint = Text(read("CertificateThumbPrint")),
            Authorization = authorization,
        };
    }

    /// <summary>
    /// Gives the Msvm_ReplicationAuthorizationSettingData values of an authorization entry.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The values, by property name.</returns>
    public static IReadOnlyDictionary<string, object> AuthorizationProperties(ReplicaAuthorizationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new Dictionary<string, object>
        {
            ["AllowedPrimaryHostSystem"] = entry.PrimaryServer.Trim(),
            ["ReplicaStorageLocation"] = entry.StorageLocation.Trim(),
            ["TrustGroup"] = entry.TrustGroup.Trim(),
        };
    }

    /// <summary>
    /// Makes an authorization entry from the values of an Msvm_ReplicationAuthorizationSettingData.
    /// </summary>
    /// <param name="read">Reads a property by name. Gives null when the property is not there.</param>
    /// <returns>The entry.</returns>
    public static ReplicaAuthorizationEntry AuthorizationFrom(Func<string, object?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return new ReplicaAuthorizationEntry(
            Text(read("AllowedPrimaryHostSystem")),
            Text(read("ReplicaStorageLocation")),
            Text(read("TrustGroup")));
    }

    /// <summary>
    /// Gives the RequestReplicationStateChange value of an operation that only changes the replication state.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The requested state, or null when the operation is not a state change.</returns>
    public static ushort? RequestedState(ReplicationAction action) => action switch
    {
        ReplicationAction.PreparePlannedFailover => PrepareForFailoverState,
        ReplicationAction.Pause => SuspendState,
        ReplicationAction.Resume => ResumeState,
        _ => null,
    };

    /// <summary>
    /// Gives a WMI value as text without spaces at the two ends.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text. Empty for null.</returns>
    private static string Text(object? value) => value?.ToString()?.Trim() ?? string.Empty;

    /// <summary>
    /// Gives a WMI number as an integer.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="fallback">The value to give when there is no number.</param>
    /// <returns>The number, or the fallback.</returns>
    private static int Number(object? value, int fallback) => value switch
    {
        string s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback,
        IConvertible c => c.ToInt32(CultureInfo.InvariantCulture),
        _ => fallback,
    };
}
