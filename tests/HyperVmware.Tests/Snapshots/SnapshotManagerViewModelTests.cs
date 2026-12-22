using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;
using HyperVmware.ViewModels.Snapshots;

namespace HyperVmware.Tests.Snapshots;

/// <summary>
/// Tests for <see cref="SnapshotManagerViewModel"/> with the demo service and fixed answers.
/// </summary>
public class SnapshotManagerViewModelTests
{
    private const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    private readonly DemoSnapshotService _service = new(TimeSpan.Zero, seed: false);
    private readonly FakePrompts _prompts = new();

    /// <summary>
    /// Makes the view model and reads the tree.
    /// </summary>
    /// <returns>The view model.</returns>
    private async Task<SnapshotManagerViewModel> CreateAsync()
    {
        var vm = new SnapshotManagerViewModel(_service, VmId, "Web01", _prompts);
        await vm.LoadAsync();
        return vm;
    }

    /// <summary>
    /// Makes sure that a new view model shows the root and "You Are Here", and selects "You Are Here".
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Load_ShowsRootAndCurrentState()
    {
        SnapshotManagerViewModel vm = await CreateAsync();

        Assert.Equal(2, vm.Nodes.Count);
        Assert.Single(vm.Edges);
        Assert.True(vm.SelectedNode!.IsCurrentState);
        Assert.Equal("No snapshots", vm.CountText);
        Assert.Equal("Web01", vm.Nodes[0].Name);
    }

    /// <summary>
    /// Makes sure that Take uses the default name "Snapshot N", selects the new checkpoint and tells the listeners.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Take_AddsSnapshotAndSelectsIt()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        int changes = 0;
        vm.Changed += (_, _) => changes++;

        await vm.TakeAsync();
        await vm.TakeAsync();

        Assert.Equal(new[] { "Snapshot 1", "Snapshot 2" }, vm.Nodes.Where(n => n.IsSnapshot).Select(n => n.Name));
        Assert.Equal("Snapshot 2", vm.SelectedSnapshot!.Name);
        Assert.True(vm.SelectedSnapshot.IsCurrent);
        Assert.Equal(2, changes);
        Assert.Equal("2 snapshots", vm.CountText);
    }

    /// <summary>
    /// Makes sure that a cancelled prompt does nothing.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task CancelledPrompts_DoNothing()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        _prompts.NewSnapshotAnswer = null;
        _prompts.ConfirmAnswer = false;

        await vm.TakeAsync();
        vm.SelectedNode = vm.Nodes.First(n => n.IsSnapshot);
        await vm.DeleteAsync(includeChildren: false);

        Assert.Single(vm.Nodes, n => n.IsSnapshot);
    }

    /// <summary>
    /// Makes sure that Go To moves "You Are Here" and Revert goes back to the current checkpoint.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task GoTo_MovesCurrentState()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        await vm.TakeAsync();

        vm.SelectedNode = vm.Nodes.First(n => n.Name == "Snapshot 1");
        await vm.GoToAsync();

        Assert.Equal("Snapshot 1", vm.CurrentSnapshot!.Name);
        Assert.Equal(1, vm.Nodes.Single(n => n.IsCurrentState).Node.Row);

        await vm.RevertAsync();
        Assert.Equal("Go to Snapshot", _prompts.ConfirmTitles[0]);
        Assert.Equal("Revert to Snapshot", _prompts.ConfirmTitles[1]);
    }

    /// <summary>
    /// Makes sure that Branch adds a checkpoint on a new row below the selected checkpoint.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Branch_AddsNewRow()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        await vm.TakeAsync();

        vm.SelectedNode = vm.Nodes.First(n => n.Name == "Snapshot 1");
        _prompts.NewSnapshotAnswer = new SnapshotDetails("Experiment", "Try the beta.");
        await vm.BranchAsync();

        SnapshotNodeViewModel branch = vm.Nodes.Single(n => n.Name == "Experiment");
        Assert.True(branch.IsCurrent);
        Assert.Equal(1, branch.Node.Row);
        Assert.Same(branch, vm.SelectedNode);
        Assert.Equal(vm.Nodes.Count - 1, vm.Edges.Count);
    }

    /// <summary>
    /// Makes sure that Delete and Delete with Children remove the right checkpoints.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Delete_RemovesSnapshots()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        await vm.TakeAsync();
        await vm.TakeAsync();

        vm.SelectedNode = vm.Nodes.First(n => n.Name == "Snapshot 2");
        await vm.DeleteAsync(includeChildren: false);
        Assert.Equal(new[] { "Snapshot 1", "Snapshot 3" }, vm.Nodes.Where(n => n.IsSnapshot).Select(n => n.Name));
        Assert.True(vm.SelectedNode!.IsCurrentState);

        vm.SelectedNode = vm.Nodes.First(n => n.Name == "Snapshot 1");
        await vm.DeleteAsync(includeChildren: true);
        Assert.DoesNotContain(vm.Nodes, n => n.IsSnapshot);
        Assert.Contains("1 snapshot(s) below it", _prompts.ConfirmMessages[^1]);
    }

    /// <summary>
    /// Makes sure that template mode stops the delete operations, shows the reason, and does not ask a question.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Template_CannotDeleteSnapshots()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        vm.IsTemplate = true;
        vm.SelectedNode = vm.Nodes.First(n => n.IsSnapshot);

        Assert.False(vm.DeleteCommand.CanExecute(null));
        Assert.False(vm.DeleteTreeCommand.CanExecute(null));
        Assert.Contains("is a template", vm.TemplateNotice);

        await vm.DeleteAsync(includeChildren: false);

        Assert.Single(vm.Nodes, n => n.IsSnapshot);
        Assert.Empty(_prompts.ConfirmTitles);
        Assert.Equal(vm.TemplateNotice, vm.ErrorText);

        vm.IsTemplate = false;
        Assert.Null(vm.TemplateNotice);
        Assert.True(vm.DeleteCommand.CanExecute(null));
    }

    /// <summary>
    /// Makes sure that Clone, Export and Settings give the selected checkpoint with its InstanceID, and that they need a checkpoint.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task CloneAndExport_GiveSelectedSnapshot()
    {
        var transfers = new FakeTransfers();
        var vm = new SnapshotManagerViewModel(_service, VmId, "Web01", _prompts, transfers);
        await vm.LoadAsync();
        await vm.TakeAsync();
        await vm.TakeAsync();

        Assert.True(vm.CanTransferSnapshots);
        vm.SelectedNode = vm.Nodes.First(n => n.IsCurrentState);
        Assert.False(vm.CloneCommand.CanExecute(null));

        SnapshotNodeViewModel first = vm.Nodes.First(n => n.Name == "Snapshot 1");
        SnapshotNodeViewModel second = vm.Nodes.First(n => n.Name == "Snapshot 2");
        vm.SelectedNode = second;
        vm.CloneCommand.Execute(null);
        vm.ExportCommand.Execute(null);
        vm.SettingsCommand.Execute(null);

        Assert.Equal(3, transfers.Calls.Count);
        Assert.Equal(("Settings", "Snapshot 2"), (transfers.Calls[2].Operation, transfers.Calls[2].Snapshot.Name));
        Assert.Equal(("Clone", "Snapshot 2"), (transfers.Calls[0].Operation, transfers.Calls[0].Snapshot.Name));
        Assert.Equal("Export", transfers.Calls[1].Operation);
        Assert.Equal("Microsoft:" + second.Id, transfers.Calls[0].Snapshot.Id);
        Assert.Equal("Microsoft:" + first.Id, transfers.Calls[0].Snapshot.ParentId);
    }

    /// <summary>
    /// Makes sure that the window without the transfer operations does not show Clone and Export.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task NoTransfers_HidesCloneAndExport()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();

        Assert.False(vm.CanTransferSnapshots);
        Assert.False(vm.CloneCommand.CanExecute(null));
        Assert.False(vm.ExportCommand.CanExecute(null));
    }

    /// <summary>
    /// Makes sure that the details area saves a new name and description.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task SaveDetails_Renames()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();

        Assert.False(vm.IsDetailsChanged);
        vm.EditName = "Golden image";
        vm.EditNotes = "Before the update.";
        Assert.True(vm.IsDetailsChanged);
        await vm.SaveDetailsAsync();

        Assert.Equal("Golden image", vm.SelectedSnapshot!.Name);
        Assert.Equal("Before the update.", vm.SelectedSnapshot.Notes);
        Assert.False(vm.IsDetailsChanged);
    }

    /// <summary>
    /// Makes sure that a service error shows in <see cref="SnapshotManagerViewModel.ErrorText"/> and the tree stays usable.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ServiceError_ShowsErrorText()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        vm.EditName = new string('x', SnapshotServiceBase.MaxNameLength + 1);

        await vm.SaveDetailsAsync();

        Assert.True(vm.HasError);
        Assert.False(vm.IsBusy);
        Assert.Single(vm.Nodes, n => n.IsSnapshot);
    }

    /// <summary>
    /// Makes sure that the selected checkpoint shows its picture.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Select_LoadsThumbnail()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();

        vm.SelectedNode = vm.Nodes.First(n => n.IsCurrentState);
        Assert.Null(vm.Thumbnail);
        vm.SelectedNode = vm.Nodes.First(n => n.IsSnapshot);
        await Task.Delay(50);

        Assert.NotNull(vm.Thumbnail);
        Assert.Equal(SnapshotManagerViewModel.ThumbnailWidth, vm.Thumbnail!.Width);
    }

    /// <summary>
    /// Makes sure that the lines go from the parent icon to the child icon.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Edges_UseElbowForLowerRows()
    {
        SnapshotManagerViewModel vm = await CreateAsync();
        await vm.TakeAsync();
        await vm.TakeAsync();
        vm.SelectedNode = vm.Nodes.First(n => n.Name == "Snapshot 1");
        await vm.GoToAsync();

        Assert.Contains(vm.Edges, e => e.PathData.Contains(" V ", StringComparison.Ordinal) && e.IsToCurrentState);
        Assert.Contains(vm.Edges, e => !e.PathData.Contains(" V ", StringComparison.Ordinal));
        Assert.True(vm.CanvasHeight > SnapshotNodeViewModel.CellHeight * 2);
    }

    /// <summary>
    /// Gives fixed answers and records the questions.
    /// </summary>
    private sealed class FakePrompts : ISnapshotPrompts
    {
        /// <summary>The answer to the name question. Null means the user cancels. The default uses the suggested name.</summary>
        public SnapshotDetails? NewSnapshotAnswer { get; set; } = new(string.Empty, string.Empty);

        /// <summary>The answer to each confirm question.</summary>
        public bool ConfirmAnswer { get; set; } = true;

        /// <summary>The titles of the confirm questions.</summary>
        public List<string> ConfirmTitles { get; } = new();

        /// <summary>The texts of the confirm questions.</summary>
        public List<string> ConfirmMessages { get; } = new();

        /// <inheritdoc />
        public SnapshotDetails? AskNewSnapshot(string title, string message, string defaultName) =>
            NewSnapshotAnswer is { Name.Length: 0 } answer ? answer with { Name = defaultName } : NewSnapshotAnswer;

        /// <inheritdoc />
        public bool Confirm(string title, string message)
        {
            ConfirmTitles.Add(title);
            ConfirmMessages.Add(message);
            return ConfirmAnswer;
        }
    }

    /// <summary>
    /// Records the Clone and Export calls of the snapshot manager.
    /// </summary>
    private sealed class FakeTransfers : ISnapshotTransfers
    {
        /// <summary>The calls, in order: the operation name and the checkpoint.</summary>
        public List<(string Operation, VmSnapshotInfo Snapshot)> Calls { get; } = new();

        /// <inheritdoc />
        public void ShowSettings(VmSnapshotInfo snapshot) => Calls.Add(("Settings", snapshot));

        /// <inheritdoc />
        public void Clone(VmSnapshotInfo snapshot) => Calls.Add(("Clone", snapshot));

        /// <inheritdoc />
        public void Export(VmSnapshotInfo snapshot) => Calls.Add(("Export", snapshot));
    }
}
