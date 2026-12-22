using HyperVmware.Models;
using HyperVmware.Models.Disks;
using HyperVmware.Models.Settings;
using HyperVmware.Services;
using HyperVmware.Services.Disks;
using HyperVmware.ViewModels.Disks;

namespace HyperVmware.Tests.Disks;

/// <summary>
/// Tests for the disk services (the checks of <see cref="VirtualDiskServiceBase"/> with <see cref="DemoVirtualDiskService"/>)
/// and for <see cref="DiskUtilitiesViewModel"/>.
/// </summary>
public sealed class DiskUtilitiesTests
{
    private const string Vhdx = @"D:\VMs\web01.vhdx";

    /// <summary>
    /// Makes a demo disk service that does not wait.
    /// </summary>
    /// <returns>The service.</returns>
    private static DemoVirtualDiskService Service() => new(TimeSpan.Zero);

    /// <summary>A path that is not a disk file is refused before the host gets it.</summary>
    /// <param name="path">The path.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"D:\ISO\setup.iso")]
    public async Task BadPathsAreRefused(string path)
    {
        DemoVirtualDiskService service = Service();
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.GetInfoAsync(path));
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.CompactAsync(path));
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.MountAsync(path, true));
    }

    /// <summary>Compact makes the file smaller and reports the progress up to 100 percent.</summary>
    [Fact]
    public async Task CompactMakesTheFileSmaller()
    {
        DemoVirtualDiskService service = Service();
        VirtualDiskInfo before = await service.GetInfoAsync(Vhdx);
        var steps = new List<int>();
        VirtualDiskInfo after = await service.CompactAsync(Vhdx, new SyncProgress(p => steps.Add(p.Percent)));

        Assert.True(after.FileSize < before.FileSize);
        Assert.Equal(before.MaxInternalSize, after.MaxInternalSize);
        Assert.Equal(100, steps[^1]);
    }

    /// <summary>Convert makes a new disk with the requested format and type. The source does not change.</summary>
    [Fact]
    public async Task ConvertMakesANewDisk()
    {
        DemoVirtualDiskService service = Service();
        VirtualDiskInfo source = await service.GetInfoAsync(@"D:\VMs\old.vhd");
        VirtualDiskInfo result = await service.ConvertAsync(
            new VirtualDiskConversion(source.Path, @" D:\VMs\new.vhdx ", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed));

        Assert.Equal(@"D:\VMs\new.vhdx", result.Path);
        Assert.Equal(VirtualDiskFormat.Vhdx, result.Format);
        Assert.Equal(VirtualDiskType.Fixed, result.Type);
        Assert.Equal(source.MaxInternalSize, result.FileSize);
        Assert.Equal(source, await service.GetInfoAsync(source.Path));
    }

    /// <summary>Convert does not write over a file that exists, and refuses a request that the rules refuse.</summary>
    [Fact]
    public async Task ConvertRefusesExistingFilesAndBadRequests()
    {
        DemoVirtualDiskService service = Service();
        await service.GetInfoAsync(@"D:\VMs\taken.vhdx");

        var exists = await Assert.ThrowsAsync<HyperVServiceException>(() =>
            service.ConvertAsync(new VirtualDiskConversion(Vhdx, @"D:\VMs\taken.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed)));
        Assert.Contains("exists", exists.Message);

        var same = await Assert.ThrowsAsync<HyperVServiceException>(() =>
            service.ConvertAsync(new VirtualDiskConversion(Vhdx, @"D:\VMs\other.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)));
        Assert.Contains("already", same.Message);
    }

    /// <summary>A stop request ends the conversion and makes no file.</summary>
    [Fact]
    public async Task ConvertStops()
    {
        var service = new DemoVirtualDiskService(TimeSpan.FromSeconds(10));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var request = new VirtualDiskConversion(Vhdx, @"D:\VMs\stopped.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ConvertAsync(request, null, cancellation.Token));
        VirtualDiskInfo info = await service.GetInfoAsync(@"D:\VMs\stopped.vhdx");
        Assert.Equal(VirtualDiskType.Dynamic, info.Type);
    }

    /// <summary>A disk mounts one time, gets a drive letter, and unmounts. A disk that is not mounted cannot unmount.</summary>
    [Fact]
    public async Task MountAndUnmount()
    {
        DemoVirtualDiskService service = Service();
        VirtualDiskMount mount = await service.MountAsync(Vhdx, readOnly: true);
        Assert.True(mount.ReadOnly);
        Assert.Equal(new[] { "H:" }, mount.DriveLetters);
        Assert.True((await service.GetInfoAsync(Vhdx)).IsMounted);

        await Assert.ThrowsAsync<HyperVServiceException>(() => service.MountAsync(Vhdx, readOnly: true));
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.CompactAsync(Vhdx));

        VirtualDiskMount second = await service.MountAsync(@"D:\VMs\data.vhdx", readOnly: false);
        Assert.Equal(new[] { "I:" }, second.DriveLetters);

        await service.UnmountAsync(Vhdx);
        Assert.False((await service.GetInfoAsync(Vhdx)).IsMounted);
        await Assert.ThrowsAsync<HyperVServiceException>(() => service.UnmountAsync(Vhdx));
    }

    /// <summary>The dialog lists the hard disks of the virtual machine, without the DVD drives, and proposes a conversion.</summary>
    [Fact]
    public async Task DialogListsTheHardDisks()
    {
        DiskUtilitiesViewModel vm = ViewModel(TestData.Gen1Off, out _);
        await vm.LoadAsync();

        DiskItemViewModel disk = Assert.Single(vm.Disks);
        Assert.Same(disk, vm.SelectedDisk);
        Assert.Equal("IDE 0:0", disk.Location);
        Assert.Equal("VHD", disk.FormatText);
        Assert.Equal("Not mounted", disk.MountText);
        Assert.True(vm.ConvertToVhdx);
        Assert.True(vm.ConvertToDynamic);
        Assert.EndsWith("-dynamic.vhdx", vm.TargetPath);
        Assert.Null(vm.ConvertProblem);
        Assert.Null(vm.CompactProblem);
        Assert.Null(vm.MountProblem);
        Assert.True(vm.CompactCommand.CanExecute(null));
    }

    /// <summary>When the virtual machine runs, all the operations are refused with the state text.</summary>
    [Fact]
    public async Task RunningVirtualMachineIsRefused()
    {
        DiskUtilitiesViewModel vm = ViewModel(TestData.Gen2Running, out DemoVirtualDiskService disks);
        await vm.LoadAsync();

        Assert.True(vm.HasStateProblem);
        Assert.Equal(vm.StateProblem, vm.CompactProblem);
        Assert.False(vm.CompactCommand.CanExecute(null));
        Assert.False(vm.MountCommand.CanExecute(null));
        Assert.False(vm.ConvertCommand.CanExecute(null));

        await vm.MountAsync();
        Assert.True(vm.HasError);
        Assert.False((await disks.GetInfoAsync(vm.SelectedDisk!.Path)).IsMounted);
    }

    /// <summary>Compact in the dialog shows the space that it gave back.</summary>
    [Fact]
    public async Task DialogCompacts()
    {
        DiskUtilitiesViewModel vm = ViewModel(TestData.Gen2Off, out _);
        await vm.LoadAsync();
        await vm.CompactAsync();

        Assert.False(vm.HasError, vm.ErrorText);
        Assert.StartsWith("Compacted", vm.StepText);
        Assert.False(vm.IsBusy);
    }

    /// <summary>Map and Disconnect change the mount state of the selected disk.</summary>
    [Fact]
    public async Task DialogMapsAndDisconnects()
    {
        DiskUtilitiesViewModel vm = ViewModel(TestData.Gen2Off, out _);
        await vm.LoadAsync();

        await vm.MountAsync();
        Assert.False(vm.HasError, vm.ErrorText);
        Assert.Equal("Mounted on the host as H:", vm.SelectedDisk!.MountText);
        Assert.True(vm.UnmountCommand.CanExecute(null));
        Assert.False(vm.MountCommand.CanExecute(null));
        Assert.NotNull(vm.CompactProblem);

        await vm.UnmountAsync();
        Assert.False(vm.HasError, vm.ErrorText);
        Assert.False(vm.SelectedDisk.IsMounted);
    }

    /// <summary>Convert without replacement makes the file and keeps the disk of the virtual machine.</summary>
    [Fact]
    public async Task DialogConvertsToACopy()
    {
        DiskUtilitiesViewModel vm = ViewModel(TestData.Gen2Off, out DemoVirtualDiskService disks);
        await vm.LoadAsync();
        string oldPath = vm.SelectedDisk!.Path;
        string target = vm.TargetPath;

        await vm.ConvertAsync();

        Assert.False(vm.HasError, vm.ErrorText);
        Assert.Equal(VirtualDiskType.Fixed, (await disks.GetInfoAsync(target)).Type);
        VmHardwareSettings after = await Settings.GetSettingsAsync(TestData.Gen2Off.Id);
        Assert.Contains(after.Drives, d => d.MediaPath == oldPath);
    }

    /// <summary>Convert with replacement makes the virtual machine use the new file.</summary>
    [Fact]
    public async Task DialogConvertsAndReplaces()
    {
        DiskUtilitiesViewModel vm = ViewModel(TestData.Gen1Off, out _);
        await vm.LoadAsync();
        string target = vm.TargetPath;
        Assert.True(vm.CanUseConvertedDisk);
        vm.UseConvertedDisk = true;

        await vm.ConvertAsync();

        Assert.False(vm.HasError, vm.ErrorText);
        Assert.Equal(target, vm.SelectedDisk!.Path);
        Assert.Equal("VHDX", vm.SelectedDisk.FormatText);
        VmHardwareSettings after = await Settings.GetSettingsAsync(TestData.Gen1Off.Id);
        Assert.Contains(after.Drives, d => d.Kind == DriveKind.HardDisk && d.MediaPath == target);
    }

    /// <summary>The settings service of the last view model that <see cref="ViewModel"/> made.</summary>
    private Services.Settings.IVmSettingsService Settings { get; set; } = TestData.Service();

    /// <summary>
    /// Makes the dialog view model for a sample virtual machine, with new demo services.
    /// </summary>
    /// <param name="vm">The sample virtual machine.</param>
    /// <param name="disks">Gets the disk service.</param>
    /// <returns>The view model.</returns>
    private DiskUtilitiesViewModel ViewModel(VirtualMachine vm, out DemoVirtualDiskService disks)
    {
        disks = Service();
        Settings = TestData.Service();
        return new DiskUtilitiesViewModel(disks, new DiskEditTests.FakePrompt(true), new DiskOwner(Settings, vm.Id, vm.Name, vm.State));
    }

    /// <summary>
    /// A progress receiver that runs the action on the thread that reports, so that the test sees each report at once.
    /// </summary>
    /// <param name="action">The action for each report.</param>
    private sealed class SyncProgress(Action<VmTransferProgress> action) : IProgress<VmTransferProgress>
    {
        /// <inheritdoc />
        public void Report(VmTransferProgress value) => action(value);
    }
}
