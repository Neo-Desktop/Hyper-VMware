using HyperVmware.Models;
using HyperVmware.Models.Replication;
using HyperVmware.ViewModels.Replication;
using Xunit;

namespace HyperVmware.Replication.Tests;

/// <summary>
/// Tests for <see cref="ReplicationViewModel"/> with two demo hosts.
/// </summary>
public sealed class ReplicationViewModelTests
{
    /// <summary>
    /// Makes the view model of the primary virtual machine, and reads its data.
    /// </summary>
    /// <param name="hosts">The demo hosts.</param>
    /// <param name="prompt">The user prompt.</param>
    /// <param name="connectedToReplica">True when the application is connected to the Replica server.</param>
    /// <returns>The view model.</returns>
    private static async Task<ReplicationViewModel> PrimaryAsync(TestHosts hosts, FakePrompt prompt, bool connectedToReplica = true)
    {
        var vm = new ReplicationViewModel(
            hosts.Primary,
            TestHosts.VmId,
            TestHosts.VmName,
            prompt,
            name => connectedToReplica && ReplicationRules.SameServer(name, TestHosts.ReplicaName)
                ? new ReplicaPeer(TestHosts.ReplicaName, hosts.Replica, hosts.ReplicaPower)
                : null,
            () => hosts.Now);
        await vm.LoadAsync();
        return vm;
    }

    /// <summary>
    /// Makes the view model of the Replica virtual machine, and reads its data.
    /// </summary>
    /// <param name="hosts">The demo hosts.</param>
    /// <param name="prompt">The user prompt.</param>
    /// <returns>The view model.</returns>
    private static async Task<ReplicationViewModel> ReplicaAsync(TestHosts hosts, FakePrompt prompt)
    {
        var vm = new ReplicationViewModel(hosts.Replica, TestHosts.VmId, TestHosts.VmName, prompt, _ => null, () => hosts.Now);
        await vm.LoadAsync();
        return vm;
    }

    /// <summary>Without replication, the dialog shows the Enable settings, and Enable waits for a server name.</summary>
    [Fact]
    public async Task DisabledVmShowsTheEnableSettings()
    {
        var hosts = new TestHosts();
        ReplicationViewModel vm = await PrimaryAsync(hosts, new FakePrompt());

        Assert.True(vm.ShowEnable);
        Assert.False(vm.ShowStatus);
        Assert.Empty(vm.VisibleActions);
        Assert.Equal("Type the name of the Replica server.", vm.EnableProblem);
        Assert.False(vm.EnableCommand.CanExecute(null));

        vm.ReplicaServer = TestHosts.ReplicaName;
        Assert.Null(vm.EnableProblem);
        Assert.True(vm.EnableCommand.CanExecute(null));
    }

    /// <summary>Certificate authentication changes the port to 443 and needs a thumbprint; a bad start time is refused.</summary>
    [Fact]
    public async Task EnableSettingsAreChecked()
    {
        var hosts = new TestHosts();
        ReplicationViewModel vm = await PrimaryAsync(hosts, new FakePrompt());
        vm.ReplicaServer = TestHosts.ReplicaName;

        vm.UseCertificate = true;
        Assert.Equal(443, vm.Port);
        Assert.Contains("thumbprint", vm.EnableProblem);
        vm.CertificateThumbprint = new string('A', 40);
        Assert.Null(vm.EnableProblem);
        vm.UseKerberos = true;
        Assert.Equal(80, vm.Port);

        vm.ScheduleStart = true;
        vm.StartTimeText = "not a time";
        Assert.Contains("start time", vm.EnableProblem);
        vm.StartTimeText = hosts.Now.AddHours(3).ToString("g", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Null(vm.EnableProblem);

        Assert.Equal(ReplicationAuthentication.Kerberos, vm.Settings.Authentication);
        Assert.Equal(string.Empty, vm.Settings.CertificateThumbprint);
    }

    /// <summary>Enable shows the status and the operations of the primary role.</summary>
    [Fact]
    public async Task EnableShowsThePrimaryOperations()
    {
        var hosts = new TestHosts();
        ReplicationViewModel vm = await PrimaryAsync(hosts, new FakePrompt());
        vm.ReplicaServer = TestHosts.ReplicaName;
        vm.RecoveryPoints = 4;

        await vm.EnableAsync();

        Assert.Null(vm.ErrorText);
        Assert.True(vm.ShowStatus);
        Assert.True(vm.ShowPlannedFailover);
        Assert.Equal("Primary", vm.ModeText);
        Assert.Equal("Replicating", vm.StateText);
        Assert.Equal(TestHosts.ReplicaName, vm.ReplicaServerText);
        Assert.Contains("4 hourly recovery points", vm.SettingsText);
        Assert.StartsWith("Replication to", vm.StepText);
        Assert.Equal(ReplicationViewModel.ActionsOf(VmReplicationMode.Primary), vm.VisibleActions.Select(a => a.Action));

        ReplicationActionViewModel pause = vm.VisibleActions.Single(a => a.Action == ReplicationAction.Pause);
        ReplicationActionViewModel resume = vm.VisibleActions.Single(a => a.Action == ReplicationAction.Resume);
        Assert.True(pause.IsAvailable);
        Assert.False(resume.IsAvailable);
        Assert.Contains("Not available", resume.ToolTip);
    }

    /// <summary>A refused confirmation does nothing; an accepted one removes replication.</summary>
    [Fact]
    public async Task RemoveAsksFirst()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var prompt = new FakePrompt(answer: false);
        ReplicationViewModel vm = await PrimaryAsync(hosts, prompt);

        await vm.RunActionAsync(ReplicationAction.Remove);
        Assert.Single(prompt.Questions);
        Assert.Equal(VmReplicationMode.Primary, vm.Info!.Mode);

        prompt.Answer = true;
        await vm.RunActionAsync(ReplicationAction.Remove);
        Assert.Equal(VmReplicationMode.None, vm.Info!.Mode);
        Assert.True(vm.ShowEnable);
    }

    /// <summary>A planned failover from the dialog does all the steps on the connected Replica server.</summary>
    [Fact]
    public async Task PlannedFailoverFromTheDialog()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var prompt = new FakePrompt();
        ReplicationViewModel vm = await PrimaryAsync(hosts, prompt);

        Assert.Null(vm.PlannedFailoverProblem);
        Assert.Equal(4, vm.PlannedFailoverSteps.Count);
        vm.StartAfterFailover = false;
        Assert.Equal(3, vm.PlannedFailoverSteps.Count);

        await vm.PlannedFailoverAsync();

        Assert.Null(vm.ErrorText);
        Assert.Contains("1. Send the last changes", Assert.Single(prompt.Questions));
        Assert.Equal(VmReplicationMode.Replica, vm.Info!.Mode);
        Assert.Equal(VmReplicationMode.Primary, (await hosts.Replica.GetReplicationAsync(TestHosts.VmId, cancellationToken: TestContext.Current.CancellationToken)).Mode);
        Assert.Empty(hosts.ReplicaPower.Calls);
    }

    /// <summary>Without a connection to the Replica server, the dialog says that the user must finish there.</summary>
    [Fact]
    public async Task PlannedFailoverWithoutTheReplicaServer()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        ReplicationViewModel vm = await PrimaryAsync(hosts, new FakePrompt(), connectedToReplica: false);

        Assert.Equal(2, vm.PlannedFailoverSteps.Count);
        Assert.Contains("not connected", vm.PlannedFailoverSteps[1]);
        await vm.PlannedFailoverAsync();
        Assert.Contains("Connect to", vm.StepText);
        Assert.Equal(VmReplicationState.PreparedForFailover, vm.Info!.State);
    }

    /// <summary>A running primary virtual machine cannot do a planned failover: the dialog tells why and asks nothing.</summary>
    [Fact]
    public async Task PlannedFailoverNeedsTheVmOff()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        hosts.SetPrimaryState(VmState.Running);
        var prompt = new FakePrompt();
        ReplicationViewModel vm = await PrimaryAsync(hosts, prompt);

        Assert.Contains("Shut down", vm.PlannedFailoverProblem);
        Assert.False(vm.PlannedFailoverCommand.CanExecute(null));
        await vm.PlannedFailoverAsync();
        Assert.Empty(prompt.Questions);
        Assert.Contains("Shut down", vm.ErrorText);
    }

    /// <summary>The Replica role shows its operations; test failover and failover follow the rules.</summary>
    [Fact]
    public async Task ReplicaOperations()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var prompt = new FakePrompt();
        ReplicationViewModel vm = await ReplicaAsync(hosts, prompt);

        Assert.False(vm.ShowPlannedFailover);
        Assert.Equal(ReplicationViewModel.ActionsOf(VmReplicationMode.Replica), vm.VisibleActions.Select(a => a.Action));

        await vm.RunActionAsync(ReplicationAction.TestFailover);
        Assert.Equal("Web01 - Test", vm.TestVmText);
        Assert.Empty(prompt.Questions);
        Assert.False(vm.Actions.Single(a => a.Action == ReplicationAction.Failover).IsAvailable);

        await vm.RunActionAsync(ReplicationAction.StopTestFailover);
        await vm.RunActionAsync(ReplicationAction.Failover);
        Assert.Single(prompt.Questions);
        Assert.Equal("Failed over (not complete)", vm.StateText);

        await vm.RunActionAsync(ReplicationAction.Reverse);
        Assert.Equal(2, prompt.Questions.Count);
        Assert.Contains(TestHosts.PrimaryName, prompt.Questions[1]);
        Assert.Equal("Primary", vm.ModeText);
        Assert.Equal(TestHosts.PrimaryName, vm.ReplicaServerText);
    }

    /// <summary>An operation that the rules refuse shows the reason and does not ask.</summary>
    [Fact]
    public async Task RefusedOperationShowsTheReason()
    {
        var hosts = new TestHosts();
        await hosts.EnableAsync();
        var prompt = new FakePrompt();
        ReplicationViewModel vm = await ReplicaAsync(hosts, prompt);

        await vm.RunActionAsync(ReplicationAction.CompleteFailover);
        Assert.Equal("No failover waits for completion.", vm.ErrorText);
        Assert.Empty(prompt.Questions);
    }

    /// <summary>The texts of the frequencies and the summary of the settings.</summary>
    [Fact]
    public void Texts()
    {
        Assert.Equal("30 seconds", ReplicationViewModel.IntervalText(30));
        Assert.Equal("15 minutes", ReplicationViewModel.IntervalText(900));
        Assert.Equal(
            "Certificate (HTTPS) on port 443, every 30 seconds, 2 hourly recovery points, application-consistent every 1 h",
            ReplicationViewModel.SettingsSummary(TestHosts.Settings with
            {
                Authentication = ReplicationAuthentication.Certificate,
                Port = 443,
                IntervalSeconds = 30,
                RecoveryPoints = 2,
                AppConsistentIntervalHours = 1,
                Compression = false,
            }));
    }
}
