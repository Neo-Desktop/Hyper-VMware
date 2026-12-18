using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.Services.HostSettings;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.HostSettings;
using Xunit;

namespace HyperVmware.HostSettings.Tests;

/// <summary>
/// Tests for the host settings service base (with the demo service and a recording service), the view model of the
/// Hyper-V Settings dialog and the live migration offer of the Migrate dialog.
/// </summary>
public sealed class HostSettingsFlowTests
{
    /// <summary>
    /// The demo service keeps a change for each host, and a different host keeps its own settings.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Demo_KeepsChangesPerHost()
    {
        var service = new DemoHostSettingsService(new HostConnection("demo-a-" + Guid.NewGuid()));
        var other = new DemoHostSettingsService(new HostConnection("demo-b-" + Guid.NewGuid()));
        HostHyperVSettings original = await service.GetAsync(cancellationToken: TestContext.Current.CancellationToken);
        HostHyperVSettings updated = HostSettingsRules.WithLiveMigrationEnabled(original) with { VirtualMachinePath = @"E:\VMs\" };

        HostSettingsChange change = await service.ApplyAsync(original, updated, cancellationToken: TestContext.Current.CancellationToken);
        HostHyperVSettings read = await service.GetAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HostSettingsChange.ManagementService | HostSettingsChange.MigrationService, change);
        Assert.True(read.LiveMigration.Enabled);
        Assert.Equal(@"E:\VMs", read.VirtualMachinePath);
        Assert.False((await other.GetAsync(cancellationToken: TestContext.Current.CancellationToken)).LiveMigration.Enabled);
    }

    /// <summary>
    /// The service base writes only the groups that changed, in the order: management service, networks, migration service.
    /// Wrong settings give an error before a write.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ServiceBase_WritesChangedGroupsInOrder()
    {
        var service = new RecordingService();
        HostHyperVSettings original = HostSettingsRulesTests.Sample();

        Assert.Equal(HostSettingsChange.None, await service.ApplyAsync(original, original, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Empty(service.Writes);

        HostHyperVSettings all = original with
        {
            EnhancedSessionModeEnabled = false,
            MaximumStorageMigrations = 3,
            LiveMigration = original.LiveMigration with { Networks = new[] { new MigrationNetwork("10.0.20.0", 24) } },
        };
        await service.ApplyAsync(original, all, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "management", "networks", "migration" }, service.Writes);

        service.Writes.Clear();
        var wrong = await Assert.ThrowsAsync<HyperVServiceException>(() => service.ApplyAsync(original, all with { VirtualHardDiskPath = "relative" }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("full path", wrong.Message, StringComparison.Ordinal);
        Assert.Empty(service.Writes);
    }

    /// <summary>
    /// An unexpected error of a subclass becomes a <see cref="HyperVServiceException"/> that names the operation.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ServiceBase_WrapsUnexpectedErrors()
    {
        var service = new RecordingService { Failure = new InvalidOperationException("access denied") };
        HostHyperVSettings original = HostSettingsRulesTests.Sample();

        var error = await Assert.ThrowsAsync<HyperVServiceException>(() => service.ApplyAsync(original, original with { NumaSpanningEnabled = false }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("The change of the Hyper-V settings failed: access denied", error.Message);
    }

    /// <summary>
    /// The dialog makes the six pages of Hyper-V Settings, shows the start page and builds the settings from the pages.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_LoadsPagesAndBuilds()
    {
        var dialog = new HostSettingsDialogViewModel(NewDemo(), canBrowse: false, HostSettingsPageKind.StorageMigrations);

        Assert.True(await dialog.LoadAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(6, dialog.Pages.Count);
        Assert.Equal(HostSettingsPageKind.StorageMigrations, dialog.SelectedPage!.Kind);
        Assert.All(dialog.Pages, p => Assert.False(p.HasError));
        Assert.Equal(dialog.Original, dialog.Build());
        Assert.Null(dialog.NoteText);
    }

    /// <summary>
    /// OK writes the changes of the pages, reads the settings again and keeps the selected page. A change of NUMA spanning
    /// gives the note to restart the management service.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_AppliesPages()
    {
        DemoHostSettingsService service = NewDemo();
        var dialog = new HostSettingsDialogViewModel(service, canBrowse: false);
        await dialog.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);

        dialog.Page<HostFolderPageViewModel>(HostSettingsPageKind.VirtualHardDisks)!.Path = @"F:\Disks";
        dialog.Page<HostTogglePageViewModel>(HostSettingsPageKind.NumaSpanning)!.IsOn = false;
        LiveMigrationsPageViewModel live = dialog.Page<LiveMigrationsPageViewModel>(HostSettingsPageKind.LiveMigrations)!;
        live.Enabled = true;
        live.UseKerberos = true;
        live.UseSmb = true;
        live.MaximumMigrations = 4;
        dialog.SelectedPage = live;

        Assert.True(await dialog.ApplyAsync(cancellationToken: TestContext.Current.CancellationToken));

        HostHyperVSettings read = await service.GetAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(@"F:\Disks", read.VirtualHardDiskPath);
        Assert.False(read.NumaSpanningEnabled);
        Assert.Equal(
            new LiveMigrationSettings(true, MigrationAuthentication.Kerberos, 4, true, Array.Empty<MigrationNetwork>(), MigrationPerformance.Smb),
            read.LiveMigration);
        Assert.Equal(HostSettingsPageKind.LiveMigrations, dialog.SelectedPage!.Kind);
        Assert.Contains("Restart", dialog.NoteText, StringComparison.Ordinal);
    }

    /// <summary>
    /// A page with a wrong value stops the apply, selects the page and shows the error. The host does not change.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_StopsOnPageError()
    {
        DemoHostSettingsService service = NewDemo();
        var dialog = new HostSettingsDialogViewModel(service, canBrowse: false);
        await dialog.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        LiveMigrationsPageViewModel live = dialog.Page<LiveMigrationsPageViewModel>(HostSettingsPageKind.LiveMigrations)!;
        live.Enabled = true;
        live.UseSelectedNetworks = true;

        Assert.False(await dialog.ApplyAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(live, dialog.SelectedPage);
        Assert.StartsWith("Live Migrations: Add at least one network", dialog.ErrorText, StringComparison.Ordinal);
        Assert.False((await service.GetAsync(cancellationToken: TestContext.Current.CancellationToken)).LiveMigration.Enabled);
    }

    /// <summary>
    /// The network list of the Live Migrations page adds typed subnets, refuses wrong text and duplicates, and moves and removes items.
    /// </summary>
    [Fact]
    public void LiveMigrationsPage_EditsNetworks()
    {
        var page = new LiveMigrationsPageViewModel(HostSettingsRulesTests.Sample());

        page.NewNetwork = "10.0.30.9/24";
        page.AddNetworkCommand.Execute(null);
        Assert.Equal(new[] { "10.0.10.0/24", "10.0.30.0/24" }, page.Networks.Select(n => n.ToString()));
        Assert.Equal(string.Empty, page.NewNetwork);

        page.NewNetwork = "10.0.30.0/24";
        page.AddNetworkCommand.Execute(null);
        Assert.Contains("already", page.NewNetworkError, StringComparison.Ordinal);

        page.NewNetwork = "not a network";
        page.AddNetworkCommand.Execute(null);
        Assert.Contains("subnet", page.NewNetworkError, StringComparison.Ordinal);

        Assert.True(page.MoveUpCommand.CanExecute(null));
        page.MoveUpCommand.Execute(null);
        Assert.Equal("10.0.30.0/24", page.Networks[0].ToString());
        Assert.False(page.MoveUpCommand.CanExecute(null));

        page.RemoveNetworkCommand.Execute(null);
        Assert.Single(page.Networks);
        Assert.False(page.HasError);

        page.RemoveNetworkCommand.Execute(null);
        page.SelectedNetwork = page.Networks[0];
        page.RemoveNetworkCommand.Execute(null);
        Assert.True(page.HasError);

        page.UseAnyNetwork = true;
        Assert.False(page.HasError);
        Assert.False(page.AddNetworkCommand.CanExecute(null));
    }

    /// <summary>
    /// Opened from the Migrate dialog, the dialog shows live migration on with a note, and OK saves it. A reload after the
    /// save shows the host as it is, without the note about the Migrate dialog.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_TurnsOnLiveMigrationForMigrate()
    {
        DemoHostSettingsService service = NewDemo();
        var dialog = new HostSettingsDialogViewModel(service, canBrowse: false, HostSettingsPageKind.LiveMigrations, turnOnLiveMigration: true);
        await dialog.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(dialog.Current!.LiveMigration.Enabled);
        Assert.True(dialog.Page<LiveMigrationsPageViewModel>(HostSettingsPageKind.LiveMigrations)!.Enabled);
        Assert.Contains("Click OK", dialog.NoteText, StringComparison.Ordinal);

        Assert.True(await dialog.ApplyAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.True(dialog.Current!.LiveMigration.Enabled);
        Assert.Null(dialog.NoteText);
    }

    /// <summary>
    /// The live migration state lists the hosts with live migration off, ignores hosts that cannot be read,
    /// and after the user turns it on, reads the hosts again.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task LiveMigrationStatus_OffersAndTurnsOn()
    {
        var setup = new FakeSetup { Enabled = { ["HV01"] = true, ["HV02"] = false, ["HV03"] = false } };
        var status = new LiveMigrationStatus(setup);

        await status.RefreshAsync(new[] { "HV01", "HV02", "OFFLINE" }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "HV02" }, status.OffHosts);
        Assert.True(status.TurnOnCommand.CanExecute(null));
        Assert.StartsWith("Live migration is off on HV02.", status.Text, StringComparison.Ordinal);

        Assert.True(await status.TurnOnAsync());
        Assert.Equal(new[] { "HV02" }, setup.Opened);
        Assert.False(status.HasProblem);

        await status.RefreshAsync(Array.Empty<string>(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(status.OffHosts);
    }

    /// <summary>
    /// When the user cancels Hyper-V Settings for the first host, the state does not open the dialog of the next host.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task LiveMigrationStatus_StopsWhenUserCancels()
    {
        var setup = new FakeSetup { Enabled = { ["HV01"] = false, ["HV02"] = false }, Accept = false };
        var status = new LiveMigrationStatus(setup);
        await status.RefreshAsync(new[] { "HV01", "HV02" }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(await status.TurnOnAsync());

        Assert.Equal(new[] { "HV01" }, setup.Opened);
        Assert.Equal(new[] { "HV01", "HV02" }, status.OffHosts);
    }

    /// <summary>
    /// Makes a demo service for a new host, so that the tests do not share settings.
    /// </summary>
    /// <returns>The service.</returns>
    private static DemoHostSettingsService NewDemo() => new(new HostConnection("demo-" + Guid.NewGuid()));

    /// <summary>
    /// A service that records the groups that the base class writes.
    /// </summary>
    private sealed class RecordingService : HostSettingsServiceBase
    {
        /// <summary>
        /// Makes the service.
        /// </summary>
        public RecordingService()
            : base(new HostConnection("recording"))
        {
        }

        /// <summary>The groups that were written, in order.</summary>
        public List<string> Writes { get; } = new();

        /// <summary>An error to give for each write, or null.</summary>
        public Exception? Failure { get; init; }

        /// <inheritdoc />
        protected override Task<HostHyperVSettings> ReadCoreAsync(CancellationToken cancellationToken) =>
            Task.FromResult(HostSettingsRulesTests.Sample());

        /// <inheritdoc />
        protected override Task WriteManagementCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken) => Record("management");

        /// <inheritdoc />
        protected override Task WriteMigrationCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken) => Record("migration");

        /// <inheritdoc />
        protected override Task WriteNetworksCoreAsync(LiveMigrationSettings original, LiveMigrationSettings updated, CancellationToken cancellationToken) =>
            Record("networks");

        /// <summary>
        /// Records a write, or gives the error.
        /// </summary>
        /// <param name="group">The name of the group.</param>
        /// <returns>A completed task.</returns>
        private Task Record(string group)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Writes.Add(group);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A live migration setup with values in memory. A host that is not in <see cref="Enabled"/> cannot be read.
    /// </summary>
    private sealed class FakeSetup : ILiveMigrationSetup
    {
        /// <summary>The live migration setting of each host.</summary>
        public Dictionary<string, bool> Enabled { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The hosts whose Hyper-V Settings dialog was opened, in order.</summary>
        public List<string> Opened { get; } = new();

        /// <summary>True when the user clicks OK in Hyper-V Settings. False when the user cancels.</summary>
        public bool Accept { get; init; } = true;

        /// <inheritdoc />
        public Task<bool> IsEnabledAsync(string host, CancellationToken cancellationToken = default) =>
            Enabled.TryGetValue(host, out bool on)
                ? Task.FromResult(on)
                : throw new HyperVServiceException($"The host {host} is not connected.");

        /// <inheritdoc />
        public Task<bool> TurnOnAsync(string host)
        {
            Opened.Add(host);
            if (Accept)
            {
                Enabled[host] = true;
            }

            return Task.FromResult(Accept);
        }
    }
}
