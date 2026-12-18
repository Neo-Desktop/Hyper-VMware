using HyperVmware.Services;
using HyperVmware.Services.Provisioning;
using HyperVmware.ViewModels;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for <see cref="ForeignImportDialogViewModel"/> with the demo importer.
/// </summary>
public class ForeignImportDialogTests
{
    /// <summary>
    /// Makes sure that Read fills the settings from the source and the host defaults, and that a change of the path clears them.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ReadFillsSettings()
    {
        var vm = new ForeignImportDialogViewModel(new DemoForeignVmImporter(TimeSpan.Zero)) { SourcePath = @"D:\VMware\Web\Web.vmx" };

        await vm.ReadAsync();

        Assert.True(vm.HasSource);
        Assert.Null(vm.ErrorText);
        Assert.Equal("Web Server 2022", vm.Name);
        Assert.Equal(2, vm.Generation);
        Assert.Equal(4096, vm.MemoryMB);
        Assert.Equal(new[] { "nvme0:0", "nvme0:1" }, vm.DiskLabels);
        Assert.Equal("nvme0:0", vm.BootDisk);
        Assert.Contains("60.0 GB", vm.DiskLines[0]);
        Assert.True(vm.HasWarnings);
        Assert.Equal(new[] { "NAT", "VMnet2" }, vm.Networks.Select(n => n.NetworkName));
        Assert.All(vm.Networks, n => Assert.Equal("Default Switch", n.SelectedSwitch));
        Assert.Contains("UEFI with Secure Boot", vm.SourceSummary);

        vm.Networks[1].SelectedSwitch = NetworkMappingViewModel.NotConnected;
        Assert.Null(vm.Settings.SwitchMap["VMnet2"]);
        Assert.Equal("Default Switch", vm.Settings.SwitchMap["NAT"]);

        vm.SourcePath = @"D:\VMware\Other\Other.vmx";
        Assert.False(vm.HasSource);
        Assert.False(vm.StartCommand.CanExecute(null));
    }

    /// <summary>
    /// Makes sure that the import runs to the end and gives the result text.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ImportCompletes()
    {
        var vm = new ForeignImportDialogViewModel(new DemoForeignVmImporter(TimeSpan.Zero)) { SourcePath = @"D:\VMware\Web\Web.vmx" };
        await vm.ReadAsync();
        vm.Name = "Imported Web " + Guid.NewGuid().ToString("N")[..6];
        bool completed = false;
        vm.Completed += (_, _) => completed = true;

        await vm.StartAsync();

        Assert.True(completed);
        Assert.True(vm.IsDone);
        Assert.Null(vm.ErrorText);
        Assert.StartsWith("Imported \"Imported Web", vm.StepText, StringComparison.Ordinal);
    }

    /// <summary>
    /// Makes sure that a plan error shows in the dialog and does not close it.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task InvalidNameShowsError()
    {
        var vm = new ForeignImportDialogViewModel(new DemoForeignVmImporter(TimeSpan.Zero)) { SourcePath = @"D:\VMware\Web\Web.vmx" };
        await vm.ReadAsync();
        vm.Name = "bad:name";

        await vm.StartAsync();

        Assert.False(vm.IsDone);
        Assert.Contains("name", vm.ErrorText, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Makes sure that a source that cannot be read shows an error.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ReadErrorShows()
    {
        var vm = new ForeignImportDialogViewModel(new DemoForeignVmImporter(TimeSpan.Zero)) { SourcePath = "relative.vmx" };

        await vm.ReadAsync();

        Assert.False(vm.HasSource);
        Assert.NotNull(vm.ErrorText);
    }

    /// <summary>
    /// Makes sure that the sizes show in GB or MB.
    /// </summary>
    [Fact]
    public void FormatSize()
    {
        Assert.Equal("1.5 GB", ForeignImportDialogViewModel.FormatSize(3L << 29));
        Assert.Equal("512 MB", ForeignImportDialogViewModel.FormatSize(512L << 20));
    }
}
