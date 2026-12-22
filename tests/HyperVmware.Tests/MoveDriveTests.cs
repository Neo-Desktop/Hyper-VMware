using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for a drive that moves to another controller or location.
/// </summary>
public sealed class MoveDriveTests
{
    /// <summary>
    /// A disk of a virtual machine that is off can move to a new controller. The plan has the move, and the demo host keeps it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task DiskMovesToANewController()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings settings = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        var editor = new VmSettingsEditor(settings);
        var controller = (ScsiControllerPageViewModel)editor.Add(AddableDevice.ScsiController);
        HardDiskPageViewModel disk = editor.HardwarePages.OfType<HardDiskPageViewModel>().Single();
        Assert.True(disk.CanEditNode);
        Assert.True(controller.CanRemove);

        disk.Node = disk.NodeChoices.First(n => n.Controller.Id == controller.Controller.Id && n.Location == 5);
        Assert.False(controller.CanRemove);

        VmHardwareSettings edited = editor.Build();
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, edited);
        (DriveSettings old, DriveSettings now) = Assert.Single(plan.MovedDrives);
        Assert.Equal((0, 5), (old.Location, now.Location));
        Assert.Empty(plan.RemovedDrives);
        Assert.Empty(plan.AddedDrives);

        await service.ApplyAsync(settings, edited);
        VmHardwareSettings stored = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        DriveSettings moved = stored.Drives.Single(d => d.Kind == DriveKind.HardDisk);
        Assert.Equal(stored.Controllers[1].Id, moved.ControllerId);
        Assert.Equal(settings.Drives[0].MediaPath, moved.MediaPath);
    }

    /// <summary>
    /// A changed disk file at the same location is not a move.
    /// </summary>
    [Fact]
    public void NewFileIsNotAMove()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var drives = settings.Drives.Select(d => d.Kind == DriveKind.HardDisk ? d with { MediaPath = @"D:\other.vhdx" } : d).ToList();
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(settings, settings with { Drives = drives });
        Assert.Single(plan.ChangedDrives);
        Assert.Empty(plan.MovedDrives);
    }

    /// <summary>
    /// A drive does not move while the virtual machine runs, and a disk with snapshots does not move.
    /// </summary>
    [Fact]
    public void RunningOrSnapshotDiskDoesNotMove()
    {
        DrivePageViewModel running = new VmSettingsEditor(TestData.Settings(TestData.Gen2Running)).HardwarePages.OfType<HardDiskPageViewModel>().Single();
        Assert.False(running.CanEditNode);
        Assert.Single(running.NodeChoices);
        Assert.Contains("Power off", running.NodeNote, StringComparison.Ordinal);

        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var drives = settings.Drives.Select(d => d.Kind == DriveKind.HardDisk ? d with { MediaPath = @"D:\disk_1234.avhdx" } : d).ToList();
        DrivePageViewModel disk = new VmSettingsEditor(settings with { Drives = drives }).HardwarePages.OfType<HardDiskPageViewModel>().Single();
        Assert.False(disk.CanEditNode);
        Assert.Contains("snapshots", disk.NodeNote, StringComparison.Ordinal);
    }

    /// <summary>
    /// The DVD drive of a generation 1 virtual machine moves only between IDE locations.
    /// </summary>
    [Fact]
    public void Generation1DvdStaysOnIde()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        editor.Add(AddableDevice.ScsiController);
        DvdDrivePageViewModel dvd = editor.HardwarePages.OfType<DvdDrivePageViewModel>().Single();
        Assert.True(dvd.NodeChoices.Count > 1);
        Assert.All(dvd.NodeChoices, n => Assert.Equal(ControllerKind.Ide, n.Controller.Kind));
    }
}
