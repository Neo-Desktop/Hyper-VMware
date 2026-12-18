using HyperVmware.Models;
using HyperVmware.Models.Replication;
using HyperVmware.Services;
using HyperVmware.Services.Replication;
using Xunit;

namespace HyperVmware.Replication.Tests;

/// <summary>
/// Tests for the checks of <see cref="ReplicationServiceBase"/> with <see cref="DemoReplicationService"/>, and for
/// <see cref="PlannedFailover"/> across two demo hosts.
/// </summary>
public sealed class DemoReplicationServiceTests
{
    /// <summary>Enable makes the Replica copy on the Replica server, and the initial copy makes the two copies replicate.</summary>
    [Fact]
    public async Task EnableMakesTheReplicaCopy()
    {
        var hosts = new TestHosts();
        var steps = new List<int>();
        VmReplicationInfo primary = await hosts.Primary.EnableAsync(
            TestHosts.VmId, TestHosts.Settings, InitialReplication.Now, new SyncProgress(p => steps.Add(p.Percent)),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(VmReplicationMode.Primary, primary.Mode);
        Assert.Equal(VmReplicationState.Replicating, primary.State);
        Assert.Equal(TestHosts.PrimaryName, primary.PrimaryServer);
        Assert.Equal(TestHosts.ReplicaName, primary.ReplicaServer);
        Assert.Equal(hosts.Now, primary.LastReplicationTime);
        Assert.Equal(100, steps[^1]);

        VmReplicationInfo replica = await hosts.Replica.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationMode.Replica, replica.Mode);
        Assert.Equal(VmReplicationState.Replicating, replica.State);
        Assert.Equal(TestHosts.VmName, replica.VmName);

        VirtualMachine copy = Assert.Single(hosts.World.MachinesOn("HV-DR01"));
        Assert.Equal(VmReplicationMode.Replica, copy.Replication.Mode);
        Assert.Equal(VmState.Off, copy.State);
    }

    /// <summary>A scheduled initial copy waits; Start Initial Replication starts it.</summary>
    [Fact]
    public async Task ScheduledInitialReplicationWaits()
    {
        var hosts = new TestHosts();
        VmReplicationInfo info = await hosts.Primary.EnableAsync(
            TestHosts.VmId, TestHosts.Settings, InitialReplication.Now with { StartTime = hosts.Now.AddHours(8) },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationState.ReadyForInitialReplication, info.State);
        Assert.Contains("scheduled", ReplicationActionText.Done(ReplicationAction.Enable, info));

        info = await hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.StartInitialReplication, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationState.Replicating, info.State);
    }

    /// <summary>The service refuses bad requests before the host gets them.</summary>
    [Fact]
    public async Task BadRequestsAreRefused()
    {
        var hosts = new TestHosts();
        await Assert.ThrowsAsync<HyperVServiceException>(() => hosts.Primary.GetReplicationAsync("not-a-guid", cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HyperVServiceException>(() =>
            hosts.Primary.EnableAsync(TestHosts.VmId, TestHosts.Settings with { IntervalSeconds = 1 }, InitialReplication.Now, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HyperVServiceException>(() =>
            hosts.Primary.EnableAsync(TestHosts.VmId, TestHosts.Settings, InitialReplication.Now with { StartTime = hosts.Now.AddDays(-1) }, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HyperVServiceException>(() =>
            hosts.Primary.EnableAsync(TestHosts.VmId, TestHosts.Settings with { ReplicaServer = TestHosts.PrimaryName }, InitialReplication.Now, cancellationToken: TestContext.Current.CancellationToken));
        var enable = await Assert.ThrowsAsync<HyperVServiceException>(() => hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.Enable, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("settings", enable.Message);

        // The rules refuse the operation; the text tells why.
        var failover = await Assert.ThrowsAsync<HyperVServiceException>(() => hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.TestFailover, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("not enabled", failover.Message);
    }

    /// <summary>A server that is not a Replica server refuses replication.</summary>
    [Fact]
    public async Task ServerThatIsNotAReplicaServerRefuses()
    {
        var hosts = new TestHosts();
        hosts.World.SetServer(TestHosts.ReplicaName, new ReplicaServerSettings { Enabled = false });
        var error = await Assert.ThrowsAsync<HyperVServiceException>(hosts.EnableAsync);
        Assert.Contains("is not a Replica server", error.Message);
        Assert.Equal(VmReplicationMode.None, (await hosts.Primary.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).Mode);
    }

    /// <summary>Pause and resume change the state of the primary virtual machine.</summary>
    [Fact]
    public async Task PauseAndResume()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        Assert.Equal(VmReplicationState.Suspended, (await hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.Pause, cancellationToken: TestContext.Current.CancellationToken)).State);
        await Assert.ThrowsAsync<HyperVServiceException>(() => hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.Pause, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(VmReplicationState.Replicating, (await hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.Resume, cancellationToken: TestContext.Current.CancellationToken)).State);
    }

    /// <summary>A test failover makes a test virtual machine; Stop Test Failover deletes it. Replication continues.</summary>
    [Fact]
    public async Task TestFailoverMakesAndDeletesTheTestVm()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();

        VmReplicationInfo replica = await hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.TestFailover, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Web01 - Test", replica.TestVmName);
        Assert.Equal(VmReplicationState.Replicating, replica.State);
        Assert.Contains(hosts.World.MachinesOn(TestHosts.ReplicaName), m => m.Name == "Web01 - Test" && m.Replication.Mode == VmReplicationMode.TestReplica);

        // A second test failover and a failover wait for the end of the test.
        await Assert.ThrowsAsync<HyperVServiceException>(() => hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.TestFailover, cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HyperVServiceException>(() => hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.Failover, cancellationToken: TestContext.Current.CancellationToken));

        replica = await hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.StopTestFailover, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(replica.TestVmId);
        Assert.DoesNotContain(hosts.World.MachinesOn(TestHosts.ReplicaName), m => m.Name == "Web01 - Test");
    }

    /// <summary>An unplanned failover can be canceled; the Replica copy then replicates again.</summary>
    [Fact]
    public async Task FailoverCanBeCanceled()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();

        VmReplicationInfo replica = await hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.Failover, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationState.FailedOverWaitingCompletion, replica.State);

        replica = await hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.CancelFailover, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationState.Replicating, replica.State);
        Assert.Equal(VmReplicationMode.Replica, replica.Mode);
    }

    /// <summary>A completed failover stays failed over; reverse replication then makes it the primary.</summary>
    [Fact]
    public async Task CompleteThenReverse()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        await hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.Failover, cancellationToken: TestContext.Current.CancellationToken);

        VmReplicationInfo replica = await hosts.Replica.RunAsync(TestHosts.VmId, ReplicationAction.CompleteFailover, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationState.FailedOver, replica.State);

        replica = await hosts.Replica.ReverseAsync(TestHosts.VmId, ReplicationRules.ReverseSettings(replica), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationMode.Primary, replica.Mode);
        Assert.Equal(TestHosts.PrimaryName, replica.ReplicaServer);
        Assert.Equal(VmReplicationMode.Replica, (await hosts.Primary.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).Mode);
    }

    /// <summary>Remove stops replication on the two copies. The Replica copy stays as a virtual machine.</summary>
    [Fact]
    public async Task RemoveKeepsTheCopy()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        VmReplicationInfo info = await hosts.Primary.RunAsync(TestHosts.VmId, ReplicationAction.Remove, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(VmReplicationMode.None, info.Mode);
        Assert.Equal(VmReplicationMode.None, (await hosts.Replica.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).Mode);
        Assert.Single(hosts.World.MachinesOn(TestHosts.ReplicaName));
    }

    /// <summary>
    /// A planned failover with a connected Replica server: prepare, fail over, reverse and start.
    /// The roles change places and the virtual machine runs on the Replica server.
    /// </summary>
    [Fact]
    public async Task PlannedFailoverAcrossTwoHosts()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var failover = new PlannedFailover(hosts.Primary, hosts.Replica, hosts.ReplicaPower);
        var options = new PlannedFailoverOptions();
        Assert.Equal(4, failover.Steps(options, TestHosts.ReplicaName).Count);

        var steps = new List<VmTransferProgress>();
        PlannedFailoverResult result = await failover.RunAsync(TestHosts.VmId, options, new SyncProgress(steps.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Complete);
        Assert.Contains(TestHosts.PrimaryName, result.Text);
        Assert.Equal(new[] { 0, 25, 50, 75, 100 }, steps.Select(s => s.Percent));

        VmReplicationInfo primary = await hosts.Primary.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken);
        VmReplicationInfo replica = await hosts.Replica.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(VmReplicationMode.Replica, primary.Mode);
        Assert.Equal(VmReplicationMode.Primary, replica.Mode);
        Assert.Equal(VmReplicationState.Replicating, replica.State);
        Assert.Equal(VmState.Running, replica.PowerState);
        Assert.Equal((TestHosts.VmId, VmPowerAction.PowerOn), Assert.Single(hosts.ReplicaPower.Calls));
    }

    /// <summary>Without reverse and start, the Replica copy waits for completion and stays off.</summary>
    [Fact]
    public async Task PlannedFailoverWithoutReverse()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var failover = new PlannedFailover(hosts.Primary, hosts.Replica, hosts.ReplicaPower);
        var options = new PlannedFailoverOptions(Reverse: false, StartReplica: false);
        Assert.Equal(2, failover.Steps(options, TestHosts.ReplicaName).Count);

        PlannedFailoverResult result = await failover.RunAsync(TestHosts.VmId, options, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Complete);
        Assert.Equal(VmReplicationState.FailedOverWaitingCompletion, (await hosts.Replica.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).State);
        Assert.Equal(VmReplicationState.PreparedForFailover, (await hosts.Primary.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).State);
        Assert.Empty(hosts.ReplicaPower.Calls);
    }

    /// <summary>Without a connection to the Replica server, only the primary server is prepared.</summary>
    [Fact]
    public async Task PlannedFailoverWithoutTheReplicaServer()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var failover = new PlannedFailover(hosts.Primary, null, null);
        Assert.False(failover.CanReachReplica);

        PlannedFailoverResult result = await failover.RunAsync(TestHosts.VmId, new PlannedFailoverOptions(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.Complete);
        Assert.Contains("Connect to", result.Text);
        Assert.Equal(VmReplicationState.PreparedForFailover, (await hosts.Primary.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).State);

        // A second run does not prepare again: the rules permit a prepared virtual machine.
        await failover.RunAsync(TestHosts.VmId, new PlannedFailoverOptions(), cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>A running primary virtual machine refuses a planned failover, and nothing changes.</summary>
    [Fact]
    public async Task PlannedFailoverNeedsTheVmOff()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        hosts.SetPrimaryState(VmState.Running);

        var error = await Assert.ThrowsAsync<HyperVServiceException>(() =>
            new PlannedFailover(hosts.Primary, hosts.Replica, hosts.ReplicaPower).RunAsync(TestHosts.VmId, new PlannedFailoverOptions(), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Shut down", error.Message);
        Assert.Equal(VmReplicationState.Replicating, (await hosts.Replica.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).State);
    }

    /// <summary>The server settings are checked, cleaned and kept.</summary>
    [Fact]
    public async Task ServerSettingsAreCheckedAndKept()
    {
        var hosts = new TestHosts();
        Assert.False((await hosts.Primary.GetServerSettingsAsync(cancellationToken: TestContext.Current.CancellationToken)).Enabled);
        await Assert.ThrowsAsync<HyperVServiceException>(() =>
            hosts.Primary.SetServerSettingsAsync(new ReplicaServerSettings { Enabled = true }, cancellationToken: TestContext.Current.CancellationToken));

        var settings = new ReplicaServerSettings
        {
            Enabled = true,
            Authorization = new[] { new ReplicaAuthorizationEntry(" hv-dr01 ", @" D:\Replica ") },
        };
        await hosts.Primary.SetServerSettingsAsync(settings, cancellationToken: TestContext.Current.CancellationToken);
        ReplicaAuthorizationEntry entry = Assert.Single((await hosts.Primary.GetServerSettingsAsync(cancellationToken: TestContext.Current.CancellationToken)).Authorization);
        Assert.Equal(new ReplicaAuthorizationEntry("hv-dr01", @"D:\Replica"), entry);
    }

    /// <summary>The world keys ignore case and the domain part, and the sample world has a replicating sample.</summary>
    [Fact]
    public void WorldKeysAndSampleData()
    {
        Assert.Equal("hv-dr01", DemoReplicaWorld.HostKey("HV-DR01.contoso.lab"));
        Assert.Equal("10.0.0.5", DemoReplicaWorld.HostKey("10.0.0.5"));
        Assert.Equal(HostConnection.LocalKey, DemoReplicaWorld.HostKey("localhost"));

        string id = DemoHyperVService.SampleId("Windows 11 Test");
        Assert.Equal(VmReplicationMode.Primary, DemoReplicaWorld.Shared.StatusOf(Environment.MachineName, id).Mode);
        Assert.Equal(VmReplicationMode.Replica, DemoReplicaWorld.Shared.StatusOf(DemoReplicaWorld.SampleReplicaServer, id).Mode);
    }
}
