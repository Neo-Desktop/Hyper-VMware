using HyperVmware.Models.Replication;
using HyperVmware.Services.Replication;
using Xunit;

namespace HyperVmware.Replication.Tests;

/// <summary>
/// Tests for <see cref="ReplicationWmiValues"/>: the WMI property names, the WMI types and the read back.
/// </summary>
public sealed class ReplicationWmiValuesTests
{
    /// <summary>The replication settings go to the Msvm_ReplicationSettingData names as uint16 values, and come back the same.</summary>
    [Fact]
    public void SettingsRoundTrip()
    {
        VmReplicationSettings settings = TestHosts.Settings with
        {
            Port = 443,
            Authentication = ReplicationAuthentication.Certificate,
            CertificateThumbprint = "ab cd ef 01 23 45 67 89 ab cd ef 01 23 45 67 89 ab cd ef 01",
            IntervalSeconds = 30,
            RecoveryPoints = 8,
            AppConsistentIntervalHours = 4,
            Compression = false,
        };

        IReadOnlyDictionary<string, object> values = ReplicationWmiValues.SettingsProperties(settings);
        Assert.Equal(TestHosts.ReplicaName, values["RecoveryConnectionPoint"]);
        Assert.Equal((ushort)443, values["RecoveryServerPortNumber"]);
        Assert.Equal((ushort)2, values["AuthenticationType"]);
        Assert.Equal((ushort)30, values["ReplicationInterval"]);
        Assert.Equal((ushort)8, values["RecoveryHistory"]);
        Assert.Equal((ushort)4, values["ApplicationConsistentSnapshotInterval"]);
        Assert.Equal(false, values["CompressionEnabled"]);
        Assert.Equal("ABCDEF0123456789ABCDEF0123456789ABCDEF01", values["CertificateThumbPrint"]);

        VmReplicationSettings? back = ReplicationWmiValues.SettingsFrom(n => values.GetValueOrDefault(n));
        Assert.Equal(settings with { CertificateThumbprint = "ABCDEF0123456789ABCDEF0123456789ABCDEF01" }, back);
    }

    /// <summary>Kerberos settings send an empty thumbprint, and settings without a server read as null.</summary>
    [Fact]
    public void KerberosAndEmptySettings()
    {
        IReadOnlyDictionary<string, object> values = ReplicationWmiValues.SettingsProperties(TestHosts.Settings with { CertificateThumbprint = "x" });
        Assert.Equal(string.Empty, values["CertificateThumbPrint"]);
        Assert.Null(ReplicationWmiValues.SettingsFrom(_ => null));

        // A host that gives text numbers or an unknown authentication type still gives correct settings.
        VmReplicationSettings? read = ReplicationWmiValues.SettingsFrom(n => n switch
        {
            "RecoveryHostSystem" => "hv-dr01",
            "AuthenticationType" => "7",
            "ReplicationInterval" => "bad",
            _ => null,
        });
        Assert.NotNull(read);
        Assert.Equal("hv-dr01", read.ReplicaServer);
        Assert.Equal(ReplicationAuthentication.Kerberos, read.Authentication);
        Assert.Equal(300, read.IntervalSeconds);
        Assert.Equal(80, read.Port);
    }

    /// <summary>The server settings use the AllowedAuthenticationType bits (1 Kerberos, 2 certificate, 3 both).</summary>
    [Fact]
    public void ServerRoundTrip()
    {
        var entries = new[] { new ReplicaAuthorizationEntry("*.contoso.com", @"D:\Replica", "Site A") };
        var settings = new ReplicaServerSettings
        {
            Enabled = true,
            AllowKerberos = true,
            KerberosPort = 8080,
            AllowCertificate = true,
            CertificatePort = 8443,
            CertificateThumbprint = new string('a', 40),
            Authorization = entries,
        };

        IReadOnlyDictionary<string, object> values = ReplicationWmiValues.ServerProperties(settings);
        Assert.Equal((ushort)3, values["AllowedAuthenticationType"]);
        Assert.Equal((ushort)8080, values["HttpPort"]);
        Assert.Equal((ushort)8443, values["HttpsPort"]);
        Assert.Equal(true, values["RecoveryServerEnabled"]);

        ReplicaServerSettings back = ReplicationWmiValues.ServerFrom(n => values.GetValueOrDefault(n), entries);
        Assert.Equal(settings with { CertificateThumbprint = new string('A', 40) }, back);

        Assert.Equal((ushort)2, ReplicationWmiValues.ServerProperties(settings with { AllowKerberos = false })["AllowedAuthenticationType"]);
        Assert.Equal((ushort)1, ReplicationWmiValues.ServerProperties(settings with { AllowCertificate = false })["AllowedAuthenticationType"]);
    }

    /// <summary>An authorization entry uses the Msvm_ReplicationAuthorizationSettingData names.</summary>
    [Fact]
    public void AuthorizationRoundTrip()
    {
        var entry = new ReplicaAuthorizationEntry(" hv-prod01 ", @" D:\Replica ", "Site A");
        IReadOnlyDictionary<string, object> values = ReplicationWmiValues.AuthorizationProperties(entry);
        Assert.Equal("hv-prod01", values["AllowedPrimaryHostSystem"]);
        Assert.Equal(@"D:\Replica", values["ReplicaStorageLocation"]);
        Assert.Equal("Site A", values["TrustGroup"]);
        Assert.Equal(new ReplicaAuthorizationEntry("hv-prod01", @"D:\Replica", "Site A"), ReplicationWmiValues.AuthorizationFrom(n => values.GetValueOrDefault(n)));
    }

    /// <summary>Only pause, resume and prepare are replication state changes.</summary>
    [Fact]
    public void RequestedStates()
    {
        Assert.Equal((ushort)4, ReplicationWmiValues.RequestedState(ReplicationAction.PreparePlannedFailover));
        Assert.Equal((ushort)7, ReplicationWmiValues.RequestedState(ReplicationAction.Pause));
        Assert.Equal((ushort)3, ReplicationWmiValues.RequestedState(ReplicationAction.Resume));
        Assert.Null(ReplicationWmiValues.RequestedState(ReplicationAction.Failover));
    }
}
