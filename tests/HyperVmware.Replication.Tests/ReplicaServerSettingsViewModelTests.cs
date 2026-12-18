using HyperVmware.Models.Replication;
using HyperVmware.ViewModels.Replication;
using Xunit;

namespace HyperVmware.Replication.Tests;

/// <summary>
/// Tests for <see cref="ReplicaServerSettingsViewModel"/> with a demo host.
/// </summary>
public sealed class ReplicaServerSettingsViewModelTests
{
    /// <summary>
    /// Makes the view model of the primary demo host and reads its settings.
    /// </summary>
    /// <param name="hosts">The demo hosts.</param>
    /// <returns>The view model.</returns>
    private static async Task<ReplicaServerSettingsViewModel> LoadAsync(TestHosts hosts)
    {
        var vm = new ReplicaServerSettingsViewModel(hosts.Primary, TestHosts.PrimaryName);
        await vm.LoadAsync();
        return vm;
    }

    /// <summary>The loaded settings are not dirty; Save waits for a change.</summary>
    [Fact]
    public async Task LoadedSettingsAreNotDirty()
    {
        ReplicaServerSettingsViewModel vm = await LoadAsync(new TestHosts());
        Assert.False(vm.Enabled);
        Assert.True(vm.AllowAnyServer);
        Assert.False(vm.IsDirty);
        Assert.Equal("No changes.", vm.SaveProblem);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.Contains("firewall", vm.FirewallNote);
    }

    /// <summary>Enable with "any server" saves one entry "*" with the folder.</summary>
    [Fact]
    public async Task EnableForAnyServer()
    {
        var hosts = new TestHosts();
        ReplicaServerSettingsViewModel vm = await LoadAsync(hosts);
        vm.Enabled = true;
        vm.DefaultStorage = @"E:\Replica";
        Assert.True(vm.IsDirty);
        Assert.Null(vm.SaveProblem);

        await vm.SaveAsync();

        Assert.Null(vm.ErrorText);
        Assert.False(vm.IsDirty);
        ReplicaServerSettings saved = await hosts.Primary.GetServerSettingsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(saved.Enabled);
        Assert.Equal(new ReplicaAuthorizationEntry("*", @"E:\Replica"), Assert.Single(saved.Authorization));
    }

    /// <summary>A list of servers: a new row must have a name; Remove takes the selected row away.</summary>
    [Fact]
    public async Task ListedServers()
    {
        var hosts = new TestHosts();
        ReplicaServerSettingsViewModel vm = await LoadAsync(hosts);
        vm.Enabled = true;
        vm.AddEntryCommand.Execute(null);

        Assert.True(vm.AllowListedServers);
        AuthorizationEntryViewModel row = Assert.Single(vm.Entries);
        Assert.Same(row, vm.SelectedEntry);
        Assert.Contains("name of each primary server", vm.SaveProblem);

        row.PrimaryServer = "*.contoso.lab";
        row.TrustGroup = "Site A";
        Assert.Null(vm.SaveProblem);

        vm.AddEntryCommand.Execute(null);
        vm.Entries[1].PrimaryServer = "*.CONTOSO.lab";
        Assert.Contains("two times", vm.SaveProblem);
        vm.RemoveEntryCommand.Execute(null);
        Assert.Single(vm.Entries);

        await vm.SaveAsync();
        ReplicaServerSettings saved = await hosts.Primary.GetServerSettingsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new ReplicaAuthorizationEntry("*.contoso.lab", @"C:\Hyper-V\Replica", "Site A"), Assert.Single(saved.Authorization));

        // Load again: the list comes back and "any server" is off.
        ReplicaServerSettingsViewModel again = await LoadAsync(hosts);
        Assert.True(again.AllowListedServers);
        Assert.Equal("*.contoso.lab", Assert.Single(again.Entries).PrimaryServer);
        Assert.False(again.IsDirty);
    }

    /// <summary>Certificate authentication needs a thumbprint and a port that is not the HTTP port.</summary>
    [Fact]
    public async Task CertificateChecks()
    {
        ReplicaServerSettingsViewModel vm = await LoadAsync(new TestHosts());
        vm.Enabled = true;
        vm.AllowCertificate = true;
        Assert.Contains("thumbprint", vm.SaveProblem);
        vm.CertificateThumbprint = new string('b', 40);
        Assert.Null(vm.SaveProblem);
        vm.CertificatePort = 80;
        Assert.Contains("must be different", vm.SaveProblem);
    }
}
