using HyperVmware.Models;
using HyperVmware.Models.Replication;
using Xunit;

namespace HyperVmware.Replication.Tests;

/// <summary>
/// Tests for <see cref="ReplicationRules"/>: the operations that each role and state permit, and the checks of the settings.
/// </summary>
public sealed class ReplicationRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 10, 0, 0, DateTimeKind.Local);

    /// <summary>
    /// Makes replication data.
    /// </summary>
    /// <param name="mode">The role.</param>
    /// <param name="state">The replication state.</param>
    /// <param name="power">The power state.</param>
    /// <param name="testVm">True when a test virtual machine exists.</param>
    /// <returns>The data.</returns>
    private static VmReplicationInfo Info(VmReplicationMode mode, VmReplicationState state, VmState power = VmState.Off, bool testVm = false) => new()
    {
        VmId = TestHosts.VmId,
        VmName = TestHosts.VmName,
        PowerState = power,
        Status = new VmReplicationStatus(mode, state, VmReplicationHealth.Normal),
        PrimaryServer = TestHosts.PrimaryName,
        ReplicaServer = TestHosts.ReplicaName,
        TestVmId = testVm ? "11111111-2222-3333-4444-555555555555" : null,
        TestVmName = testVm ? "Web01 - Test" : null,
    };

    /// <summary>Each operation is permitted only for its role and its states.</summary>
    /// <param name="action">The operation.</param>
    /// <param name="mode">The role.</param>
    /// <param name="state">The replication state.</param>
    /// <param name="power">The power state.</param>
    /// <param name="testVm">True when a test virtual machine exists.</param>
    /// <param name="permitted">True when the rules must permit the operation.</param>
    [Theory]
    [InlineData(ReplicationAction.Enable, VmReplicationMode.None, VmReplicationState.Disabled, VmState.Running, false, true)]
    [InlineData(ReplicationAction.Enable, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Off, false, false)]
    [InlineData(ReplicationAction.StartInitialReplication, VmReplicationMode.Primary, VmReplicationState.ReadyForInitialReplication, VmState.Running, false, true)]
    [InlineData(ReplicationAction.StartInitialReplication, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Running, false, false)]
    [InlineData(ReplicationAction.Pause, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Running, false, true)]
    [InlineData(ReplicationAction.Pause, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, false, false)]
    [InlineData(ReplicationAction.Resume, VmReplicationMode.Primary, VmReplicationState.Suspended, VmState.Running, false, true)]
    [InlineData(ReplicationAction.Resume, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Running, false, false)]
    [InlineData(ReplicationAction.Remove, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Running, false, true)]
    [InlineData(ReplicationAction.Remove, VmReplicationMode.None, VmReplicationState.Disabled, VmState.Off, false, false)]
    [InlineData(ReplicationAction.Remove, VmReplicationMode.TestReplica, VmReplicationState.Disabled, VmState.Off, false, false)]
    [InlineData(ReplicationAction.Remove, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, true, false)]
    [InlineData(ReplicationAction.TestFailover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, false, true)]
    [InlineData(ReplicationAction.TestFailover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, true, false)]
    [InlineData(ReplicationAction.TestFailover, VmReplicationMode.Replica, VmReplicationState.InitialReplicationInProgress, VmState.Off, false, false)]
    [InlineData(ReplicationAction.TestFailover, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Off, false, false)]
    [InlineData(ReplicationAction.StopTestFailover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, true, true)]
    [InlineData(ReplicationAction.StopTestFailover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, false, false)]
    [InlineData(ReplicationAction.PreparePlannedFailover, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Off, false, true)]
    [InlineData(ReplicationAction.PreparePlannedFailover, VmReplicationMode.Primary, VmReplicationState.PreparedForFailover, VmState.Off, false, true)]
    [InlineData(ReplicationAction.PreparePlannedFailover, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Running, false, false)]
    [InlineData(ReplicationAction.PreparePlannedFailover, VmReplicationMode.Primary, VmReplicationState.Suspended, VmState.Off, false, false)]
    [InlineData(ReplicationAction.Failover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, false, true)]
    [InlineData(ReplicationAction.Failover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Running, false, false)]
    [InlineData(ReplicationAction.Failover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, true, false)]
    [InlineData(ReplicationAction.Failover, VmReplicationMode.Replica, VmReplicationState.FailedOverWaitingCompletion, VmState.Off, false, false)]
    [InlineData(ReplicationAction.CompleteFailover, VmReplicationMode.Replica, VmReplicationState.FailedOverWaitingCompletion, VmState.Running, false, true)]
    [InlineData(ReplicationAction.CompleteFailover, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, false, false)]
    [InlineData(ReplicationAction.CancelFailover, VmReplicationMode.Replica, VmReplicationState.FailedOverWaitingCompletion, VmState.Off, false, true)]
    [InlineData(ReplicationAction.CancelFailover, VmReplicationMode.Replica, VmReplicationState.FailedOverWaitingCompletion, VmState.Running, false, false)]
    [InlineData(ReplicationAction.Reverse, VmReplicationMode.Replica, VmReplicationState.FailedOverWaitingCompletion, VmState.Running, false, true)]
    [InlineData(ReplicationAction.Reverse, VmReplicationMode.Replica, VmReplicationState.FailedOver, VmState.Running, false, true)]
    [InlineData(ReplicationAction.Reverse, VmReplicationMode.Replica, VmReplicationState.Replicating, VmState.Off, false, false)]
    [InlineData(ReplicationAction.Reverse, VmReplicationMode.Primary, VmReplicationState.Replicating, VmState.Off, false, false)]
    public void ActionsArePermittedOnlyForTheirRoleAndState(
        ReplicationAction action, VmReplicationMode mode, VmReplicationState state, VmState power, bool testVm, bool permitted)
    {
        string? problem = ReplicationRules.ActionProblem(action, Info(mode, state, power, testVm));
        Assert.True(permitted == (problem is null), problem ?? "No problem.");
    }

    /// <summary>The problem text of a wrong role names the role that permits the operation.</summary>
    [Fact]
    public void WrongRoleTellsWhereTheOperationIsPossible()
    {
        string? problem = ReplicationRules.ActionProblem(ReplicationAction.TestFailover, Info(VmReplicationMode.Primary, VmReplicationState.Replicating));
        Assert.Contains("Replica virtual machine", problem);
        Assert.Contains("primary", problem);
    }

    /// <summary>The default settings are correct, and each bad value gives a problem.</summary>
    [Fact]
    public void SettingsChecks()
    {
        VmReplicationSettings good = TestHosts.Settings;
        Assert.Null(ReplicationRules.SettingsProblem(good));
        Assert.Null(ReplicationRules.SettingsProblem(good with { RecoveryPoints = 24, AppConsistentIntervalHours = 12, IntervalSeconds = 30 }));

        Assert.NotNull(ReplicationRules.SettingsProblem(good with { ReplicaServer = " " }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { ReplicaServer = "bad name!" }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { Port = 0 }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { Port = 70000 }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { IntervalSeconds = 60 }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { RecoveryPoints = 25 }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { AppConsistentIntervalHours = 13, RecoveryPoints = 4 }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { AppConsistentIntervalHours = 4, RecoveryPoints = 0 }));
        Assert.NotNull(ReplicationRules.SettingsProblem(good with { Authentication = ReplicationAuthentication.Certificate }));
        Assert.Null(ReplicationRules.SettingsProblem(good with
        {
            Authentication = ReplicationAuthentication.Certificate,
            CertificateThumbprint = "\u200eab cd ef 01 23 45 67 89 ab cd ef 01 23 45 67 89 ab cd ef 01",
        }));
    }

    /// <summary>An export needs a full path; a scheduled start must be in the next 7 days.</summary>
    [Fact]
    public void InitialReplicationChecks()
    {
        Assert.Null(ReplicationRules.InitialProblem(InitialReplication.Now, Now));
        Assert.NotNull(ReplicationRules.InitialProblem(new InitialReplication(InitialReplicationMethod.Export, "Export"), Now));
        Assert.Null(ReplicationRules.InitialProblem(new InitialReplication(InitialReplicationMethod.Export, @"E:\Seed"), Now));
        Assert.Null(ReplicationRules.InitialProblem(new InitialReplication(InitialReplicationMethod.Export, @"\\nas\seed"), Now));
        Assert.NotNull(ReplicationRules.InitialProblem(InitialReplication.Now with { StartTime = Now.AddMinutes(-1) }, Now));
        Assert.NotNull(ReplicationRules.InitialProblem(InitialReplication.Now with { StartTime = Now.AddDays(8) }, Now));
        Assert.Null(ReplicationRules.InitialProblem(InitialReplication.Now with { StartTime = Now.AddHours(15) }, Now));
    }

    /// <summary>The Replica server checks: authentication types, ports, certificate and the authorization entries.</summary>
    [Fact]
    public void ServerChecks()
    {
        var any = new ReplicaAuthorizationEntry(ReplicationRules.AnyServer, @"D:\Replica");
        var good = new ReplicaServerSettings { Enabled = true, Authorization = new[] { any } };
        Assert.Null(ReplicationRules.ServerProblem(good));
        Assert.Null(ReplicationRules.ServerProblem(new ReplicaServerSettings()));

        Assert.NotNull(ReplicationRules.ServerProblem(good with { AllowKerberos = false }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with { KerberosPort = 0 }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with { AllowCertificate = true, CertificatePort = 80, CertificateThumbprint = new string('A', 40) }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with { AllowCertificate = true, CertificateThumbprint = "1234" }));
        Assert.Null(ReplicationRules.ServerProblem(good with { AllowCertificate = true, CertificateThumbprint = new string('A', 40) }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with { Authorization = Array.Empty<ReplicaAuthorizationEntry>() }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with { Authorization = new[] { any with { StorageLocation = "Replica" } } }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with { Authorization = new[] { new ReplicaAuthorizationEntry(" ", @"D:\R") } }));
        Assert.NotNull(ReplicationRules.ServerProblem(good with
        {
            Authorization = new[] { new ReplicaAuthorizationEntry("hv01", @"D:\R"), new ReplicaAuthorizationEntry("HV01", @"D:\S") },
        }));
        Assert.Null(ReplicationRules.ServerProblem(good with { Authorization = new[] { new ReplicaAuthorizationEntry("*.contoso.com", @"D:\R", "Site A") } }));
    }

    /// <summary>A short name is the same server as a full name that starts with it; two different full names are not.</summary>
    /// <param name="a">The first name.</param>
    /// <param name="b">The second name.</param>
    /// <param name="same">The expected result.</param>
    [Theory]
    [InlineData("hv-dr01", "hv-dr01", true)]
    [InlineData("HV-DR01", "hv-dr01.contoso.lab", true)]
    [InlineData("hv-dr01.contoso.lab.", "hv-dr01.contoso.lab", true)]
    [InlineData("hv-dr01.contoso.lab", "hv-dr01.fabrikam.lab", false)]
    [InlineData("hv-dr0", "hv-dr01.contoso.lab", false)]
    [InlineData("10", "10.0.0.1", false)]
    [InlineData("", "hv-dr01", false)]
    public void SameServer(string a, string b, bool same)
    {
        Assert.Equal(same, ReplicationRules.SameServer(a, b));
        Assert.Equal(same, ReplicationRules.SameServer(b, a));
    }

    /// <summary>Server names: host names and IPv4 addresses are correct; other texts are not.</summary>
    /// <param name="name">The name.</param>
    /// <param name="valid">The expected result.</param>
    [Theory]
    [InlineData("hv-dr01", true)]
    [InlineData("hv-dr01.contoso.lab", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("-bad", false)]
    [InlineData("bad_name", false)]
    [InlineData("a..b", false)]
    [InlineData("", false)]
    public void ServerNames(string name, bool valid) => Assert.Equal(valid, ReplicationRules.IsValidServerName(name));

    /// <summary>Reverse replication sends the changes to the original primary server and keeps the other settings.</summary>
    [Fact]
    public void ReverseSettingsGoToThePrimaryServer()
    {
        VmReplicationInfo info = Info(VmReplicationMode.Replica, VmReplicationState.FailedOverWaitingCompletion) with
        {
            Settings = TestHosts.Settings with { RecoveryPoints = 6, IntervalSeconds = 30 },
        };

        VmReplicationSettings reverse = ReplicationRules.ReverseSettings(info);
        Assert.Equal(TestHosts.PrimaryName, reverse.ReplicaServer);
        Assert.Equal(6, reverse.RecoveryPoints);
        Assert.Equal(30, reverse.IntervalSeconds);
    }

    /// <summary>The thumbprint loses the spaces and the hidden marks, and becomes upper case.</summary>
    [Fact]
    public void ThumbprintIsNormalized()
    {
        Assert.Equal("ABCDEF", ReplicationRules.NormalizeThumbprint("\u200eab cd ef"));
        Assert.False(ReplicationRules.IsValidThumbprint(new string('G', 40)));
    }

    /// <summary>The status texts of the summary page.</summary>
    [Fact]
    public void StatusTexts()
    {
        Assert.Equal("Not enabled", VmReplicationText.Summary(VmReplicationStatus.None));
        Assert.Equal(
            "Primary, Replicating (Normal)",
            VmReplicationText.Summary(new VmReplicationStatus(VmReplicationMode.Primary, VmReplicationState.Replicating, VmReplicationHealth.Normal)));

        VmReplicationStatus unknown = VmReplicationStatus.FromWmi(9, 99, 9);
        Assert.Equal(VmReplicationMode.None, unknown.Mode);
        Assert.Equal(VmReplicationState.Critical, unknown.State);
        Assert.Equal(VmReplicationHealth.NotApplicable, unknown.Health);
        foreach (VmReplicationState state in Enum.GetValues<VmReplicationState>())
        {
            Assert.False(string.IsNullOrWhiteSpace(VmReplicationText.State(state)));
        }
    }
}
