using System.IO;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the demo clone service, <see cref="ScaledProgress"/> and the Clone wizard view model.
/// </summary>
public class CloneFlowTests
{
    private const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    /// <summary>
    /// Makes sure that the progress of a clone goes up only and ends at 100.
    /// </summary>
    /// <param name="type">The clone type.</param>
    /// <param name="isOff">True when the source is off.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Theory]
    [InlineData(VmCloneType.Full, true)]
    [InlineData(VmCloneType.Full, false)]
    [InlineData(VmCloneType.Linked, false)]
    public async Task DemoClone_ProgressGoesUpAndEndsAt100(VmCloneType type, bool isOff)
    {
        var service = new DemoVmCloneService(TimeSpan.Zero);
        var values = new List<int>();
        var progress = new SynchronousProgress(p => values.Add(p.Percent));

        await service.CloneAsync(VmId, isOff, new VmCloneOptions("Web02", @"D:\VMs\Web02", type), progress);

        Assert.Equal(0, values[0]);
        Assert.Equal(100, values[^1]);
        Assert.True(values.Zip(values.Skip(1)).All(pair => pair.First <= pair.Second));
    }

    /// <summary>
    /// Makes sure that a linked clone of the current state reports the snapshot that it keeps,
    /// and that a full clone keeps no snapshot.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoClone_ReportsKeptSnapshot()
    {
        var service = new DemoVmCloneService(TimeSpan.Zero);

        VmCloneResult linked = await service.CloneAsync(VmId, false, new VmCloneOptions(" Web02 ", @"D:\VMs\Web02", VmCloneType.Linked));
        VmCloneResult full = await service.CloneAsync(VmId, false, new VmCloneOptions("Web03", @"D:\VMs\Web03", VmCloneType.Full));
        VmCloneResult fromSnapshot = await service.CloneAsync(VmId, false, new VmCloneOptions("Web04", @"D:\VMs\Web04", VmCloneType.Linked, "Microsoft:demo-1"));

        Assert.Equal("Web02", linked.Name);
        Assert.Equal("Linked clone: Web02", linked.SnapshotName);
        Assert.Null(full.SnapshotName);
        Assert.Null(fromSnapshot.SnapshotName);
    }

    /// <summary>
    /// Makes sure that a stopped clone gives <see cref="OperationCanceledException"/>.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoClone_CanStop()
    {
        var service = new DemoVmCloneService(TimeSpan.Zero);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.CloneAsync(VmId, true, new VmCloneOptions("Web02", @"D:\VMs\Web02"), null, cancellation.Token));
    }

    /// <summary>
    /// Makes sure that the scaled progress puts the values of a part in its range.
    /// </summary>
    [Fact]
    public void ScaledProgress_MapsToRange()
    {
        var values = new List<VmTransferProgress>();
        var scaled = new ScaledProgress(new SynchronousProgress(values.Add), 12, 95);

        scaled.Report(new VmTransferProgress(0, "a"));
        scaled.Report(new VmTransferProgress(50, "b"));
        scaled.Report(new VmTransferProgress(100, "c"));
        scaled.Report(new VmTransferProgress(150, "d"));

        Assert.Equal(new[] { 12, 53, 95, 95 }, values.Select(v => v.Percent));
        Assert.Equal("b", values[1].Step);
    }

    /// <summary>
    /// Makes sure that the wizard starts on the first page with a linked clone of the current state,
    /// moves with Back and Next, and shows Finish only on the last page.
    /// </summary>
    [Fact]
    public void Wizard_MovesBetweenPages()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Running);

        Assert.Equal(CloneWizardViewModel.SourcePage, wizard.PageIndex);
        Assert.True(wizard.FromCurrentState);
        Assert.True(wizard.IsLinked);
        Assert.False(wizard.BackCommand.CanExecute(null));
        Assert.False(wizard.StartCommand.CanExecute(null));

        wizard.NextCommand.Execute(null);
        wizard.NextCommand.Execute(null);

        Assert.Equal(CloneWizardViewModel.NamePage, wizard.PageIndex);
        Assert.True(wizard.IsLastPage);
        Assert.False(wizard.NextCommand.CanExecute(null));
        Assert.True(wizard.StartCommand.CanExecute(null));

        wizard.BackCommand.Execute(null);
        Assert.Equal(CloneWizardViewModel.TypePage, wizard.PageIndex);
    }

    /// <summary>
    /// Makes sure that the wizard reads the snapshots in tree order, selects the newest snapshot
    /// when the user selects "An existing snapshot", and sends its ID in the options.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Wizard_LoadsSnapshotsAndSelectsNewest()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Off);

        await wizard.LoadSnapshotsAsync();
        wizard.FromSnapshot = true;

        Assert.True(wizard.HasSnapshots);
        Assert.Equal(new[] { 0, 1, 2, 1 }, wizard.Snapshots.Select(s => s.Depth));
        Assert.Equal("Before app upgrade", wizard.SelectedSnapshot?.Snapshot.Name);
        Assert.Equal("Microsoft:demo-3", wizard.Options.SnapshotId);
        Assert.Equal(CloneSourcePlan.ExistingSnapshot, wizard.Plan);
        Assert.True(wizard.NextCommand.CanExecute(null));

        wizard.FromCurrentState = true;
        Assert.Null(wizard.Options.SnapshotId);
    }

    /// <summary>
    /// Makes sure that the snapshot of the snapshot manager is selected when the list is ready: by ID, or by name for
    /// the sample services, which use different IDs.
    /// </summary>
    /// <param name="id">The ID of the given snapshot.</param>
    /// <param name="name">The name of the given snapshot.</param>
    /// <param name="expectedId">The ID of the selected snapshot.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Theory]
    [InlineData("Microsoft:demo-2", "Other name", "Microsoft:demo-2")]
    [InlineData("Microsoft:unknown", "Test branch", "Microsoft:demo-4")]
    public async Task Wizard_SelectsInitialSnapshot(string id, string name, string expectedId)
    {
        var wizard = new CloneWizardViewModel(
            new DemoVmCloneService(TimeSpan.Zero),
            new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = VmState.Off }))
        {
            InitialSnapshot = new VmSnapshotInfo(id, name, DateTime.Now, null),
        };

        await wizard.LoadSnapshotsAsync();

        Assert.True(wizard.FromSnapshot);
        Assert.Equal(expectedId, wizard.Options.SnapshotId);
    }

    /// <summary>
    /// Makes sure that the user cannot leave the source page with "An existing snapshot" and no snapshot.
    /// </summary>
    [Fact]
    public void Wizard_NeedsSnapshotToLeaveSourcePage()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Off);

        wizard.FromSnapshot = true;

        Assert.Null(wizard.SelectedSnapshot);
        Assert.False(wizard.NextCommand.CanExecute(null));
    }

    /// <summary>
    /// Makes sure that the location follows the name until the user types a location.
    /// </summary>
    [Fact]
    public void Wizard_LocationFollowsNameUntilEdited()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Off);
        string parent = Path.GetDirectoryName(wizard.Location)!;

        Assert.Equal("Clone of Web01", wizard.Name);
        Assert.Equal(Path.Combine(parent, "Clone of Web01"), wizard.Location);

        wizard.Name = "Web02";
        Assert.Equal(Path.Combine(parent, "Web02"), wizard.Location);

        wizard.Location = @"F:\Mine";
        wizard.Name = "Web03";
        Assert.Equal(@"F:\Mine", wizard.Location);
    }

    /// <summary>
    /// Makes sure that the summary tells the user what the clone does with the source.
    /// </summary>
    [Fact]
    public void Wizard_SummaryFollowsChoices()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Running);
        wizard.Name = "Web02";

        Assert.Contains("Linked clone: Web02", wizard.SummaryText);
        Assert.Contains("Do not delete this snapshot", wizard.SummaryText);

        wizard.IsFull = true;
        Assert.False(wizard.IsLinked);
        Assert.Contains("temporary snapshot", wizard.SummaryText);
        Assert.Contains("does not need Web01", wizard.SummaryText);
    }

    /// <summary>
    /// Makes sure that Finish runs the clone, sends the Completed event and tells the user which snapshot to keep.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Wizard_FinishCompletesAndSendsEvent()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Running);
        wizard.PageIndex = CloneWizardViewModel.NamePage;
        wizard.Name = "Web02";
        wizard.Location = @"D:\VMs\Web02";
        bool completed = false;
        wizard.Completed += (_, _) => completed = true;

        await wizard.StartAsync();

        Assert.False(wizard.HasError);
        Assert.True(wizard.IsDone);
        Assert.True(completed);
        Assert.Contains("Linked clone: Web02", wizard.StepText);
        Assert.Equal("Close", wizard.CancelText);
        Assert.False(wizard.BackCommand.CanExecute(null));
    }

    /// <summary>
    /// Makes sure that an incorrect name shows an error and does not complete.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Wizard_ShowsValidationError()
    {
        CloneWizardViewModel wizard = MakeWizard(VmState.Off);
        wizard.PageIndex = CloneWizardViewModel.NamePage;
        wizard.Name = "Web|02";

        await wizard.StartAsync();

        Assert.True(wizard.HasError);
        Assert.False(wizard.IsDone);
    }

    /// <summary>
    /// Makes a wizard for the sample virtual machine "Web01" with the demo service.
    /// </summary>
    /// <param name="state">The power state of the source.</param>
    /// <returns>The wizard view model.</returns>
    private static CloneWizardViewModel MakeWizard(VmState state) =>
        new(new DemoVmCloneService(TimeSpan.Zero), new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = state }));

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
}
