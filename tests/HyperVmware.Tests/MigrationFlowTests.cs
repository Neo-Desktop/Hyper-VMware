using HyperVmware.Library;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.Migration;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the demo migration service, the Migrate dialog view model and the Team Settings view model.
/// </summary>
public sealed class MigrationFlowTests
{
    private const string VmId = "7A2E4C1D-3B8F-4D52-8C64-1C9B8D2F6B22";

    /// <summary>
    /// A demo move to a different host removes the virtual machine from the old host and adds it to the new host.
    /// The progress starts at 0 and ends at 100.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoMigration_MovesVmToNewHost()
    {
        var source = new HostConnection("migration-source");
        var destination = new HostConnection("migration-destination");
        VirtualMachine machine = (await new DemoHyperVService(source).GetVirtualMachinesAsync()).First(m => m.State == VmState.Off);
        var percents = new List<int>();

        await new DemoVmMigrationService(source, TimeSpan.Zero).MigrateAsync(
            machine.Id,
            machine.State,
            new VmMigrationOptions(VmMigrationScope.HostAndStorage, destination.Host, @"D:\VMs\Web"),
            new SynchronousProgress(p => percents.Add(p.Percent)));

        Assert.DoesNotContain(await new DemoHyperVService(source).GetVirtualMachinesAsync(), m => m.Id == machine.Id);
        Assert.Contains(await new DemoHyperVService(destination).GetVirtualMachinesAsync(), m => m.Id == machine.Id);
        Assert.Equal(0, percents[0]);
        Assert.Equal(100, percents[^1]);
    }

    /// <summary>
    /// The service base checks the settings before the hypervisor work, with the messages of <see cref="VmMigrationRules"/>.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Migration_RejectsWrongSettings()
    {
        var service = new DemoVmMigrationService(new HostConnection("hv01"), TimeSpan.Zero);

        var sameHost = await Assert.ThrowsAsync<HyperVServiceException>(() =>
            service.MigrateAsync(VmId, VmState.Off, new VmMigrationOptions(VmMigrationScope.Host, "HV01")));
        Assert.Contains("is the host", sameHost.Message);

        await Assert.ThrowsAsync<HyperVServiceException>(() =>
            service.CheckAsync("not a guid", VmState.Off, new VmMigrationOptions(VmMigrationScope.Host, "hv02")));
        await Assert.ThrowsAsync<HyperVServiceException>(() =>
            service.MigrateAsync(VmId, VmState.Starting, new VmMigrationOptions(VmMigrationScope.Host, "hv02")));
        Assert.Empty(await service.CheckAsync(VmId, VmState.Running, new VmMigrationOptions(VmMigrationScope.Host, "hv02")));
    }

    /// <summary>
    /// The demo steps follow the settings: a live move copies the memory, and a kept copy of the disks is not removed.
    /// </summary>
    [Fact]
    public void DemoMigration_StepsFollowSettings()
    {
        IReadOnlyList<string> live = DemoVmMigrationService.Steps(VmState.Running, new VmMigrationOptions(VmMigrationScope.Host, "hv02"));
        IReadOnlyList<string> storage = DemoVmMigrationService.Steps(VmState.Off, new VmMigrationOptions(VmMigrationScope.Storage, null, @"D:\X", KeepSourceFiles: true));

        Assert.Contains(live, s => s.Contains("memory", StringComparison.Ordinal));
        Assert.DoesNotContain(live, s => s.Contains("virtual hard disks", StringComparison.Ordinal));
        Assert.Contains(storage, s => s.Contains("virtual hard disks", StringComparison.Ordinal));
        Assert.DoesNotContain(storage, s => s.Contains("Removing", StringComparison.Ordinal));
    }

    /// <summary>
    /// The Migrate dialog selects the preferred host, moves host and files by default, and maps the settings.
    /// Without other hosts it can move only the storage.
    /// </summary>
    [Fact]
    public void MigrateDialog_MapsSettings()
    {
        var vm = new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = VmState.Running });
        var service = new DemoVmMigrationService(new HostConnection("hv01"), TimeSpan.Zero);
        var viewModel = new MigrateDialogViewModel(service, vm, "hv01", new[] { "hv02", "hv03" }, "HV03");

        Assert.Equal("hv03", viewModel.DestinationHost);
        Assert.True(viewModel.ScopeHostAndStorage);
        Assert.Equal(VmMigrationMode.Live, viewModel.Mode);
        Assert.Equal(@"C:\Hyper-V\Web01", viewModel.DestinationFolder);
        Assert.Null(viewModel.Problem);

        viewModel.ScopeHost = true;
        Assert.False(viewModel.ScopeHostAndStorage);
        Assert.False(viewModel.NeedsFolder);
        Assert.Equal(new VmMigrationOptions(VmMigrationScope.Host, "hv03"), viewModel.Options);

        viewModel.ScopeStorage = true;
        viewModel.DestinationFolder = "relative";
        viewModel.KeepSourceFiles = true;
        Assert.False(viewModel.NeedsHost);
        Assert.NotNull(viewModel.Problem);
        Assert.Equal(new VmMigrationOptions(VmMigrationScope.Storage, null, "relative", true), viewModel.Options);

        var alone = new MigrateDialogViewModel(service, vm, "hv01", Array.Empty<string>());
        Assert.True(alone.ScopeStorage);
        Assert.True(alone.NoDestinationHosts);
        Assert.Null(alone.DestinationHost);
    }

    /// <summary>
    /// The Migrate dialog reads the live migration setting of the source host and the destination host, and offers to turn
    /// it on where it is off. A move of the storage only does not need live migration, so the offer goes away.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task MigrateDialog_OffersToTurnOnLiveMigration()
    {
        var vm = new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = VmState.Running });
        var setup = new HostSetup { ["hv01"] = true, ["hv02"] = false };
        var viewModel = new MigrateDialogViewModel(
            new DemoVmMigrationService(new HostConnection("hv01"), TimeSpan.Zero), vm, "hv01", new[] { "hv02" }, liveMigrationSetup: setup);

        await viewModel.RefreshLiveMigrationAsync();
        Assert.Equal(new[] { "hv02" }, viewModel.LiveMigration!.OffHosts);

        Assert.True(await viewModel.LiveMigration.TurnOnAsync());
        Assert.False(viewModel.LiveMigration.HasProblem);

        setup["hv02"] = false;
        viewModel.ScopeStorage = true;
        await viewModel.RefreshLiveMigrationAsync();
        Assert.False(viewModel.LiveMigration.HasProblem);

        var without = new MigrateDialogViewModel(
            new DemoVmMigrationService(new HostConnection("hv01"), TimeSpan.Zero), vm, "hv01", new[] { "hv02" });
        await without.RefreshLiveMigrationAsync();
        Assert.Null(without.LiveMigration);
    }

    /// <summary>
    /// The compatibility check shows its result, and a change of the settings clears it.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task MigrateDialog_CheckShowsResult()
    {
        var vm = new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = VmState.Off });
        var viewModel = new MigrateDialogViewModel(
            new DemoVmMigrationService(new HostConnection("hv01"), TimeSpan.Zero), vm, "hv01", new[] { "hv02" });

        await viewModel.CheckAsync();
        Assert.Equal("Compatibility check passed.", viewModel.CheckText);

        viewModel.DestinationFolder = @"E:\VMs\Web01";
        Assert.Equal(string.Empty, viewModel.CheckText);
    }

    /// <summary>
    /// The Team Settings view model moves members, checks the delay and gives the team settings.
    /// </summary>
    [Fact]
    public void TeamSettings_OrderAndDelay()
    {
        var a = new VmItemViewModel(new VirtualMachine { Id = "A0000000-0000-0000-0000-000000000001", Name = "A" });
        var b = new VmItemViewModel(new VirtualMachine { Id = "B0000000-0000-0000-0000-000000000002", Name = "B" });
        var settings = new TeamSettingsViewModel("Lab", new[] { a, b }, null);

        Assert.False(settings.IsTeam);
        Assert.Null(settings.ToTeam());

        settings.IsTeam = true;
        settings.SelectedMember = b;
        settings.Move(-1);
        Assert.Equal(new[] { b, a }, settings.Members);
        Assert.Same(b, settings.SelectedMember);

        settings.DelayText = "abc";
        Assert.NotNull(settings.Problem);
        Assert.Throws<InvalidOperationException>(() => settings.ToTeam());

        settings.DelayText = "30";
        LibraryTeam team = Assert.IsType<LibraryTeam>(settings.ToTeam());
        Assert.Equal(30, team.StartDelaySeconds);
        Assert.Equal(new[] { b.Id, a.Id }, team.StartOrder);
    }

    /// <summary>
    /// An <see cref="IProgress{T}"/> that calls its action at once, on the same thread.
    /// </summary>
    /// <param name="action">The action to call for each value.</param>
    private sealed class SynchronousProgress(Action<VmTransferProgress> action) : IProgress<VmTransferProgress>
    {
        /// <summary>
        /// Calls the action with the value.
        /// </summary>
        /// <param name="value">The progress value.</param>
        public void Report(VmTransferProgress value) => action(value);
    }

    /// <summary>
    /// The live migration setting of each host, in memory. Turning it on always succeeds.
    /// </summary>
    private sealed class HostSetup : Dictionary<string, bool>, ILiveMigrationSetup
    {
        /// <summary>
        /// Makes the setup. Host names ignore case.
        /// </summary>
        public HostSetup()
            : base(StringComparer.OrdinalIgnoreCase)
        {
        }

        /// <inheritdoc />
        public Task<bool> IsEnabledAsync(string host, CancellationToken cancellationToken = default) => Task.FromResult(this[host]);

        /// <inheritdoc />
        public Task<bool> TurnOnAsync(string host)
        {
            this[host] = true;
            return Task.FromResult(true);
        }
    }
}
