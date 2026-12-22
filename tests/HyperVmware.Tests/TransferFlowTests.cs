using System.IO;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the demo transfer service and the Export and Import dialog view models.
/// </summary>
public class TransferFlowTests
{
    private const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    /// <summary>
    /// Makes sure that the progress of an export goes up only and ends at 100.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoExport_ProgressGoesUpAndEndsAt100()
    {
        var service = new DemoVmTransferService(TimeSpan.Zero);
        var values = new List<int>();
        var progress = new SynchronousProgress(p => values.Add(p.Percent));

        await service.ExportAsync(VmId, new VmExportOptions(@"D:\Exports"), progress);

        Assert.Equal(0, values[0]);
        Assert.Equal(100, values[^1]);
        Assert.True(values.Zip(values.Skip(1)).All(pair => pair.First <= pair.Second));
    }

    /// <summary>
    /// Makes sure that a stopped import gives <see cref="OperationCanceledException"/>.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoImport_CanStop()
    {
        var service = new DemoVmTransferService(TimeSpan.Zero);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.ImportAsync(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.RegisterInPlace), null, cancellation.Token));
    }

    /// <summary>
    /// Makes sure that the demo import gives the new name, or the name of the export folder.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task DemoImport_GivesName()
    {
        var service = new DemoVmTransferService(TimeSpan.Zero);

        Assert.Equal("Web01", await service.ImportAsync(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.RegisterInPlace)));
        Assert.Equal("Web02", await service.ImportAsync(new VmImportOptions(@"D:\Exports\Web01", VmImportMode.Copy, @"E:\VMs\Web02", " Web02 ")));
    }

    /// <summary>
    /// Makes sure that the Import dialog shows an error for incorrect settings and does not complete.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ImportDialog_ShowsValidationError()
    {
        var viewModel = new ImportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero)) { SourcePath = "relative\\path" };

        await viewModel.StartAsync();

        Assert.True(viewModel.HasError);
        Assert.False(viewModel.IsDone);
        Assert.False(viewModel.IsBusy);
    }

    /// <summary>
    /// Makes sure that the Import dialog asks for a switch when the host does not have it, and that the second import uses the selection.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ImportDialog_AsksForAMissingSwitch()
    {
        var viewModel = new ImportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero, "Lab Network"))
        {
            SourcePath = @"D:\Exports\Web01",
            Mode = VmImportMode.RegisterInPlace,
        };

        await viewModel.StartAsync();
        Assert.False(viewModel.IsDone);
        Assert.True(viewModel.HasError);
        MissingSwitchViewModel row = Assert.Single(viewModel.MissingSwitches);
        Assert.Equal("Lab Network", row.Text);
        Assert.Equal("Not connected", row.Selected.Text);

        row.Selected = row.Choices.First(c => c.Value == "Default Switch");
        Assert.Equal("Default Switch", viewModel.Options.SwitchSelection![row.Id]);
        await viewModel.StartAsync();
        Assert.True(viewModel.IsDone);

        // A different export has different switches.
        viewModel.SourcePath = @"D:\Exports\Web02";
        Assert.False(viewModel.HasMissingSwitches);
        Assert.Null(viewModel.Options.SwitchSelection);
    }

    /// <summary>
    /// Makes sure that the Import dialog completes and sends the Completed event.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ImportDialog_CompletesAndSendsEvent()
    {
        var viewModel = new ImportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero))
        {
            SourcePath = @"D:\Exports\Web01",
            DestinationFolder = @"E:\VMs\Web01",
        };
        bool completed = false;
        viewModel.Completed += (_, _) => completed = true;

        await viewModel.StartAsync();

        Assert.False(viewModel.HasError);
        Assert.True(viewModel.IsDone);
        Assert.True(completed);
        Assert.Equal("Close", viewModel.CancelText);
    }

    /// <summary>
    /// Makes sure that the destination follows the source until the user types a destination.
    /// </summary>
    [Fact]
    public void ImportDialog_DestinationFollowsSourceUntilEdited()
    {
        var viewModel = new ImportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero));
        string root = viewModel.DestinationFolder;

        viewModel.SourcePath = @"D:\Exports\Web01";
        Assert.Equal(Path.Combine(root, "Web01"), viewModel.DestinationFolder);

        viewModel.DestinationFolder = @"F:\Mine";
        viewModel.SourcePath = @"D:\Exports\Web02";
        Assert.Equal(@"F:\Mine", viewModel.DestinationFolder);
    }

    /// <summary>
    /// Makes sure that "Register in place" does not send a destination folder.
    /// </summary>
    [Fact]
    public void ImportDialog_RegisterInPlaceHasNoDestination()
    {
        var viewModel = new ImportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero))
        {
            SourcePath = @"D:\Exports\Web01",
            IsRegisterInPlace = true,
        };

        Assert.Equal(VmImportMode.RegisterInPlace, viewModel.Options.Mode);
        Assert.Null(viewModel.Options.DestinationFolder);
        Assert.False(viewModel.NeedsDestination);
    }

    /// <summary>
    /// Makes sure that the Export dialog shows the result folder and maps the settings.
    /// </summary>
    [Fact]
    public void ExportDialog_ResultFolderAndOptions()
    {
        var vm = new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = VmState.Running });
        var viewModel = new ExportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero), vm)
        {
            DestinationFolder = @"D:\Exports\",
            IncludeSnapshots = false,
            CaptureCrashConsistent = true,
        };

        Assert.Equal(@"D:\Exports\Web01", viewModel.ResultFolder);
        Assert.True(viewModel.IsRunning);
        Assert.Equal(SnapshotExportMode.NoSnapshots, viewModel.Options.Snapshots);
        Assert.Equal(LiveStateCapture.CrashConsistent, viewModel.Options.LiveState);
        Assert.False(viewModel.CaptureSavedState);

        viewModel.CreateSubfolder = false;
        Assert.Equal(@"D:\Exports", viewModel.ResultFolder);
    }

    /// <summary>
    /// Makes sure that the Export dialog for one snapshot exports only that snapshot, with no live state choices,
    /// and that the demo export completes.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ExportDialog_OneSnapshot()
    {
        var vm = new VmItemViewModel(new VirtualMachine { Id = VmId, Name = "Web01", State = VmState.Running });
        var snapshot = new VmSnapshotInfo("Microsoft:5D3B0E5E-0000-4000-8000-000000000001", "Clean install", DateTime.Now, null);
        var viewModel = new ExportDialogViewModel(new DemoVmTransferService(TimeSpan.Zero), vm, snapshot) { DestinationFolder = @"D:\Exports" };

        Assert.False(viewModel.IsWholeVm);
        Assert.False(viewModel.IsRunning);
        Assert.Contains("Clean install", viewModel.Title);
        Assert.Equal(SnapshotExportMode.OneSnapshot, viewModel.Options.Snapshots);
        Assert.Equal(snapshot.Id, viewModel.Options.SnapshotId);

        await viewModel.StartAsync();

        Assert.False(viewModel.HasError);
        Assert.True(viewModel.IsDone);
    }

    /// <summary>
    /// An <see cref="IProgress{T}"/> that calls its action at once, on the same thread.
    /// <see cref="Progress{T}"/> uses the thread pool in tests, so the order is not known.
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
