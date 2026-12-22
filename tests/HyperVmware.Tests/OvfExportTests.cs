using HyperVmware.Conversion.Export;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.OvfExport;
using HyperVmware.ViewModels;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="ExportMachineMapper"/> and for <see cref="OvfExportDialogViewModel"/> with the demo exporter.
/// </summary>
public class OvfExportTests
{
    private static readonly HostFileMap Files = new();

    /// <summary>
    /// Makes sure that a generation 2 virtual machine becomes a UEFI machine with SATA drives.
    /// </summary>
    [Fact]
    public void Map_Generation2()
    {
        ExportMachine machine = ExportMachineMapper.Map(TestData.Settings(TestData.Gen2Off), Files);

        Assert.Equal("Gen2 Off", machine.Name);
        Assert.True(machine.Uefi);
        Assert.True(machine.SecureBoot);
        Assert.Equal((4096, 2), (machine.MemoryMB, machine.Processors));
        ForeignDisk disk = Assert.Single(machine.Disks);
        Assert.Equal(("SCSI 0:0", ForeignBus.Sata, 0, 0), (disk.Label, disk.Bus, disk.Controller, disk.Unit));
        Assert.Equal(new DriveSlot(ForeignBus.Sata, 0, 1), Assert.Single(machine.OpticalDrives));
        Assert.Equal(new ExportNetworkAdapter("Default Switch", true), Assert.Single(machine.NetworkAdapters));
        Assert.Equal("windows9_64Guest", machine.SuggestedGuest.Id);
        Assert.Contains(machine.Warnings, w => w.Contains("startup memory of 4096 MB", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that a generation 1 virtual machine keeps its IDE places and that its boot disk is first,
    /// also when the host gives the drives in a different order.
    /// </summary>
    [Fact]
    public void Map_Generation1()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen1Off);
        settings = settings with
        {
            Controllers = settings.Controllers.Prepend(new StorageControllerSettings("scsi", ControllerKind.Scsi, 0)).ToList(),
            Drives = settings.Drives.Prepend(new DriveSettings("data", DriveKind.HardDisk, "scsi", 5, "m", @"D:\VMs\data.avhdx")).ToList(),
        };

        ExportMachine machine = ExportMachineMapper.Map(settings, Files);

        Assert.False(machine.Uefi);
        Assert.False(machine.SecureBoot);
        Assert.Equal(
            new[] { ("IDE 0:0", ForeignBus.Ide, 0, 0), ("SCSI 0:5", ForeignBus.Sata, 0, 0) },
            machine.Disks.Select(d => (d.Label, d.Bus, d.Controller, d.Unit)));
        Assert.Equal(new DriveSlot(ForeignBus.Ide, 1, 0), Assert.Single(machine.OpticalDrives));
        Assert.Contains(machine.Warnings, w => w.Contains("setup.iso", StringComparison.Ordinal));
        Assert.Contains(machine.Warnings, w => w.Contains("without the snapshots", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that the drives and devices that the package cannot have give notes, and that an adapter without a switch is not connected.
    /// </summary>
    [Fact]
    public void Map_NotExportedParts()
    {
        VmHardwareSettings settings = TestData.Settings(TestData.Gen2Encrypted);
        string scsi = settings.Controllers[0].Id;
        settings = settings with
        {
            Drives = settings.Drives
                .Append(new DriveSettings("p", DriveKind.PhysicalDisk, scsi, 3, null, "demo:host-disk-2"))
                .Append(new DriveSettings("s", DriveKind.HardDisk, scsi, 4, "m", @"D:\VMs\shared.vhds"))
                .ToList(),
            NetworkAdapters = settings.NetworkAdapters.Select(a => a with { SwitchName = string.Empty }).ToList(),
            ComPorts = new[] { new ComPortSettings("c", 1, @"\\.\pipe\com1") },
        };

        ExportMachine machine = ExportMachineMapper.Map(settings, Files);

        Assert.Single(machine.Disks);
        Assert.False(Assert.Single(machine.NetworkAdapters).Connected);
        Assert.Contains(machine.Warnings, w => w.Contains("SCSI 0:3", StringComparison.Ordinal) && w.Contains("physical disk", StringComparison.Ordinal));
        Assert.Contains(machine.Warnings, w => w.Contains("shared.vhds", StringComparison.Ordinal));
        Assert.Contains(machine.Warnings, w => w.Contains("BitLocker", StringComparison.Ordinal));
        Assert.Contains(machine.Warnings, w => w.Contains("serial ports", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes sure that the dialog fills its values, changes the extension with the format, and exports.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_Exports()
    {
        OvfExportDialogViewModel vm = Dialog(() => TestData.Settings(TestData.Gen2Off));
        Assert.False(vm.StartCommand.CanExecute(null));

        await vm.ReadAsync();

        Assert.True(vm.HasSource);
        Assert.Contains("UEFI with Secure Boot", vm.SourceSummary);
        Assert.Contains("1 network adapter", vm.SourceSummary);
        Assert.Contains("127.0 GB", Assert.Single(vm.DiskLines));
        Assert.True(vm.IsOva);
        vm.IsOvf = true;
        Assert.EndsWith(@"\Gen2 Off.ovf", vm.TargetPath);
        vm.TargetPath = @"D:\Exports\web";
        vm.IsOva = true;
        Assert.Equal(@"D:\Exports\web.ova", vm.TargetPath);

        await vm.StartAsync();

        Assert.Null(vm.ErrorText);
        Assert.True(vm.IsDone);
        Assert.Contains(@"D:\Exports\web.ova", vm.StepText);
    }

    /// <summary>
    /// Makes sure that a virtual machine that is not off gives an error, also when it starts after the dialog opened.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_NeedsVmThatIsOff()
    {
        OvfExportDialogViewModel running = Dialog(() => TestData.Settings(TestData.Gen2Running));
        await running.ReadAsync();
        Assert.Contains("Shut down", running.ErrorText);
        Assert.False(running.StartCommand.CanExecute(null));

        VmState state = VmState.Off;
        OvfExportDialogViewModel started = Dialog(() => TestData.Settings(TestData.Gen2Off) with { State = state });
        await started.ReadAsync();
        state = VmState.Saved;
        await started.StartAsync();
        Assert.Contains("saved state", started.ErrorText);
        Assert.False(started.IsDone);
    }

    /// <summary>
    /// Makes sure that a target that is not correct shows an error.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Dialog_WrongTargetShowsError()
    {
        OvfExportDialogViewModel vm = Dialog(() => TestData.Settings(TestData.Gen2Off));
        await vm.ReadAsync();
        vm.TargetPath = "web.ova";

        await vm.StartAsync();

        Assert.Contains("full path", vm.ErrorText);
    }

    /// <summary>
    /// Makes a dialog view model with the demo exporter.
    /// </summary>
    /// <param name="settings">Gives the current settings of the virtual machine.</param>
    /// <returns>The view model.</returns>
    private static OvfExportDialogViewModel Dialog(Func<VmHardwareSettings> settings) =>
        new(new DemoOvfExporter(TimeSpan.Zero), _ => Task.Run(() => ExportMachineMapper.Map(settings(), Files)), "Gen2 Off");
}
