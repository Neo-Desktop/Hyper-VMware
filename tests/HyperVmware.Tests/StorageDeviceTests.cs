using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels.Settings;
using Xunit;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the devices of the Add menu that are not virtual disk files or synthetic adapters: the legacy network adapter,
/// the key storage drive, physical (pass-through) disks, shared disks and VHD Set files.
/// </summary>
public sealed class StorageDeviceTests
{
    /// <summary>
    /// Only a generation 1 virtual machine that is off can get a legacy network adapter. The new adapter is a legacy adapter in the plan.
    /// </summary>
    [Fact]
    public void LegacyAdapterIsOnlyForGeneration1()
    {
        Assert.False(new VmSettingsEditor(TestData.Settings(TestData.Gen2Off)).CanAdd(AddableDevice.LegacyNetworkAdapter));
        Assert.False(new VmSettingsEditor(TestData.Settings(TestData.Gen2Running)).CanAdd(AddableDevice.LegacyNetworkAdapter));

        VmHardwareSettings settings = TestData.Settings(TestData.Gen1Off);
        var editor = new VmSettingsEditor(settings);
        Assert.True(editor.CanAdd(AddableDevice.LegacyNetworkAdapter));

        var page = (NetworkAdapterPageViewModel)editor.Add(AddableDevice.LegacyNetworkAdapter);
        Assert.True(page.IsLegacy);
        Assert.Equal("Legacy Network Adapter", page.Title);
        Assert.Null(page.Error);

        NetworkAdapterSettings added = Assert.Single(VmSettingsChangePlan.Create(settings, editor.Build()).AddedAdapters);
        Assert.True(added.Legacy);
    }

    /// <summary>
    /// A virtual machine can have at most four legacy network adapters.
    /// </summary>
    [Fact]
    public void LegacyAdaptersHaveALimit()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        for (int i = 0; i < VmSettingsEditor.MaxLegacyNetworkAdapters; i++)
        {
            editor.Add(AddableDevice.LegacyNetworkAdapter);
        }

        Assert.False(editor.CanAdd(AddableDevice.LegacyNetworkAdapter));
        Assert.True(editor.CanAdd(AddableDevice.NetworkAdapter));
    }

    /// <summary>
    /// The key storage drive goes to a free IDE location of a generation 1 virtual machine. A virtual machine has only one.
    /// </summary>
    [Fact]
    public void KeyStorageDriveGoesToIde()
    {
        Assert.False(new VmSettingsEditor(TestData.Settings(TestData.Gen2Off)).CanAdd(AddableDevice.KeyStorageDrive));

        VmHardwareSettings settings = TestData.Settings(TestData.Gen1Off);
        var editor = new VmSettingsEditor(settings);
        Assert.True(editor.CanAdd(AddableDevice.KeyStorageDrive));

        var page = (KeyStorageDrivePageViewModel)editor.Add(AddableDevice.KeyStorageDrive);
        Assert.Equal(ControllerKind.Ide, page.Node.Controller.Kind);
        Assert.All(page.NodeChoices, n => Assert.Equal(ControllerKind.Ide, n.Controller.Kind));
        Assert.Null(page.Error);
        Assert.False(editor.CanAdd(AddableDevice.KeyStorageDrive));

        DriveSettings added = Assert.Single(VmSettingsChangePlan.Create(settings, editor.Build()).AddedDrives);
        Assert.Equal(DriveKind.KeyStorage, added.Kind);
        Assert.Equal(string.Empty, added.MediaPath);
    }

    /// <summary>
    /// The key storage drive cannot be added when the host does not support it.
    /// </summary>
    [Fact]
    public void KeyStorageDriveNeedsHostSupport()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen1Off) with { KeyStorageSupported = false };
        Assert.False(new VmSettingsEditor(settings).CanAdd(AddableDevice.KeyStorageDrive));
    }

    /// <summary>
    /// Each physical disk page gets a different host disk. When all the host disks are used, the user cannot add more.
    /// When a page is removed, its disk is free again.
    /// </summary>
    [Fact]
    public void PhysicalDisksUseDifferentHostDisks()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        Assert.Equal(2, settings.AvailablePhysicalDisks.Count);
        var editor = new VmSettingsEditor(settings);

        var first = (PhysicalDiskPageViewModel)editor.Add(AddableDevice.PhysicalDisk);
        var second = (PhysicalDiskPageViewModel)editor.Add(AddableDevice.PhysicalDisk);
        Assert.NotEqual(first.MediaPath, second.MediaPath);
        Assert.False(editor.CanAdd(AddableDevice.PhysicalDisk));
        Assert.Single(first.DiskChoices);
        Assert.Null(first.Error);

        Assert.True(editor.Remove(second));
        Assert.Equal(2, first.DiskChoices.Count);
        first.SelectedDisk = settings.AvailablePhysicalDisks[1];
        Assert.Equal(settings.AvailablePhysicalDisks[1].Path, first.MediaPath);

        DriveSettings added = Assert.Single(VmSettingsChangePlan.Create(settings, editor.Build()).AddedDrives);
        Assert.Equal(DriveKind.PhysicalDisk, added.Kind);
        Assert.Equal(settings.AvailablePhysicalDisks[1].Path, added.MediaPath);
    }

    /// <summary>
    /// The demo host keeps a physical disk without a media object, as Hyper-V does.
    /// </summary>
    [Fact]
    public async Task PhysicalDiskHasNoMediaAfterApply()
    {
        DemoVmSettingsService service = TestData.Service();
        VmHardwareSettings settings = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        var editor = new VmSettingsEditor(settings);
        editor.Add(AddableDevice.PhysicalDisk);
        await service.ApplyAsync(settings, editor.Build());

        VmHardwareSettings after = await service.GetSettingsAsync(TestData.Gen2Off.Id);
        DriveSettings disk = after.Drives.Single(d => d.Kind == DriveKind.PhysicalDisk);
        Assert.Null(disk.MediaId);
        Assert.False(DeviceIds.IsNew(disk.Id));
    }

    /// <summary>
    /// A disk on a SCSI controller can be shared. The change is a drive change.
    /// </summary>
    [Fact]
    public void ScsiDiskCanBeShared()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Off);
        var editor = new VmSettingsEditor(settings);
        HardDiskPageViewModel disk = editor.HardwarePages.OfType<HardDiskPageViewModel>().First();
        Assert.True(disk.IsOnScsi);
        Assert.True(disk.CanEditSharing);

        disk.SharedDisk = true;
        Assert.Null(disk.Error);
        (DriveSettings old, DriveSettings now) = Assert.Single(VmSettingsChangePlan.Create(settings, editor.Build()).ChangedDrives);
        Assert.False(old.SharedDisk);
        Assert.True(now.SharedDisk);
    }

    /// <summary>
    /// A disk on an IDE controller cannot be shared.
    /// </summary>
    [Fact]
    public void IdeDiskCannotBeShared()
    {
        var editor = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        HardDiskPageViewModel disk = editor.HardwarePages.OfType<HardDiskPageViewModel>().First();
        Assert.False(disk.IsOnScsi);
        disk.SharedDisk = true;
        Assert.Contains("SCSI", disk.Error);
    }

    /// <summary>
    /// A new VHD Set file is correct on a SCSI controller, and the size limit is the VHDX limit.
    /// On an IDE controller, a VHD Set file is an error.
    /// </summary>
    [Fact]
    public void NewVhdSetNeedsScsi()
    {
        var gen2 = new VmSettingsEditor(TestData.Settings(TestData.Gen2Off));
        var scsiDisk = (HardDiskPageViewModel)gen2.Add(AddableDevice.NewHardDisk);
        scsiDisk.MediaPath = @"C:\Shared\Cluster.vhds";
        scsiDisk.SharedDisk = true;
        scsiDisk.NewSizeGB = 4096;
        Assert.Null(scsiDisk.Error);

        var gen1 = new VmSettingsEditor(TestData.Settings(TestData.Gen1Off));
        var ideDisk = (HardDiskPageViewModel)gen1.Add(AddableDevice.NewHardDisk);
        Assert.Equal(ControllerKind.Ide, ideDisk.Node.Controller.Kind);
        ideDisk.MediaPath = @"C:\Shared\Cluster.vhds";
        Assert.Contains("SCSI", ideDisk.Error);
    }
}
