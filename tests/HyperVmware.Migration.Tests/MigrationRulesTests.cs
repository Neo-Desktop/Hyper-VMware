using HyperVmware.Models;
using HyperVmware.Services;
using Xunit;

namespace HyperVmware.Migration.Tests;

/// <summary>
/// Tests of <see cref="VmMigrationRules"/> and <see cref="HostPaths"/>.
/// </summary>
public sealed class MigrationRulesTests
{
    /// <summary>
    /// The power state sets the migration mode. A state change in progress permits no migration.
    /// </summary>
    [Theory]
    [InlineData(VmState.Running, VmMigrationMode.Live)]
    [InlineData(VmState.Paused, VmMigrationMode.Live)]
    [InlineData(VmState.Saved, VmMigrationMode.SavedState)]
    [InlineData(VmState.Off, VmMigrationMode.Offline)]
    [InlineData(VmState.Starting, null)]
    [InlineData(VmState.Saving, null)]
    [InlineData(VmState.Unknown, null)]
    public void ModeFor_FollowsState(VmState state, VmMigrationMode? expected)
    {
        Assert.Equal(expected, VmMigrationRules.ModeFor(state));
        Assert.False(string.IsNullOrWhiteSpace(VmMigrationRules.ModeText(expected)));
    }

    /// <summary>
    /// Correct settings give no problem.
    /// </summary>
    [Theory]
    [InlineData(VmMigrationScope.Host, "hv02", null)]
    [InlineData(VmMigrationScope.HostAndStorage, "hv02", @"D:\VMs\Web")]
    [InlineData(VmMigrationScope.Storage, null, @"\\nas\vms\Web")]
    public void Check_AcceptsCorrectSettings(VmMigrationScope scope, string? host, string? folder)
    {
        Assert.Null(VmMigrationRules.Check(VmState.Running, "hv01", new VmMigrationOptions(scope, host, folder)));
    }

    /// <summary>
    /// Each missing or wrong value gives a clear problem.
    /// </summary>
    [Fact]
    public void Check_RejectsWrongSettings()
    {
        Assert.Contains("Wait", VmMigrationRules.Check(VmState.Starting, "hv01", new VmMigrationOptions(VmMigrationScope.Host, "hv02")));
        Assert.Contains("destination host", VmMigrationRules.Check(VmState.Off, "hv01", new VmMigrationOptions(VmMigrationScope.Host, " ")));
        Assert.Contains("is the host", VmMigrationRules.Check(VmState.Off, "HV01 ", new VmMigrationOptions(VmMigrationScope.Host, "hv01")));
        Assert.Contains("is the host", VmMigrationRules.Check(VmState.Off, Environment.MachineName, new VmMigrationOptions(VmMigrationScope.Host, "localhost")));
        Assert.Contains("Type the destination folder", VmMigrationRules.Check(VmState.Off, "hv01", new VmMigrationOptions(VmMigrationScope.HostAndStorage, "hv02")));
        Assert.Contains("full path", VmMigrationRules.Check(VmState.Off, "hv01", new VmMigrationOptions(VmMigrationScope.Storage, null, @"VMs\Web")));
        Assert.Contains("Select what", VmMigrationRules.Check(VmState.Off, "hv01", new VmMigrationOptions((VmMigrationScope)1)));
    }

    /// <summary>
    /// A move of the storage only does not need a destination host, and a move of the host only does not need a folder.
    /// </summary>
    [Fact]
    public void Options_TellWhatMoves()
    {
        var storage = new VmMigrationOptions(VmMigrationScope.Storage);
        var host = new VmMigrationOptions(VmMigrationScope.Host);
        var both = new VmMigrationOptions(VmMigrationScope.HostAndStorage);

        Assert.Equal((false, true), (storage.MovesHost, storage.MovesStorage));
        Assert.Equal((true, false), (host.MovesHost, host.MovesStorage));
        Assert.Equal((true, true), (both.MovesHost, both.MovesStorage));

        // The values are the values of Msvm_VirtualSystemMigrationSettingData.MigrationType.
        Assert.Equal(32768, (int)VmMigrationScope.Host);
        Assert.Equal(32769, (int)VmMigrationScope.Storage);
        Assert.Equal(32771, (int)VmMigrationScope.HostAndStorage);
    }

    /// <summary>
    /// The disks go into the "Virtual Hard Disks" subfolder, and two disks with the same name get different names.
    /// </summary>
    [Fact]
    public void PlanDiskPaths_PutsDisksInSubfolderWithUniqueNames()
    {
        IReadOnlyList<string> paths = VmMigrationRules.PlanDiskPaths(
            @"D:\VMs\Web\",
            new[] { @"C:\A\os.vhdx", @"C:\B\data.vhdx", @"C:\C\DATA.vhdx", "noext", @"E:\data (2).vhdx" });

        Assert.Equal(
            new[]
            {
                @"D:\VMs\Web\Virtual Hard Disks\os.vhdx",
                @"D:\VMs\Web\Virtual Hard Disks\data.vhdx",
                @"D:\VMs\Web\Virtual Hard Disks\DATA (2).vhdx",
                @"D:\VMs\Web\Virtual Hard Disks\noext",
                @"D:\VMs\Web\Virtual Hard Disks\data (2) (2).vhdx",
            },
            paths);
    }

    /// <summary>
    /// A disk folder at a drive root and a disk path without a file name give correct paths.
    /// </summary>
    [Fact]
    public void PlanDiskPaths_HandlesRootAndEmptyNames()
    {
        Assert.Equal(new[] { @"D:\Virtual Hard Disks\disk1.vhdx" }, VmMigrationRules.PlanDiskPaths("D:", new[] { @"C:\A\" }));
    }

    /// <summary>
    /// The host path helpers know full paths and keep the separator of a drive root.
    /// </summary>
    [Theory]
    [InlineData(@"D:\VMs", true)]
    [InlineData("D:/VMs", true)]
    [InlineData(@"\\nas\share", true)]
    [InlineData(@"\\", false)]
    [InlineData("D:", false)]
    [InlineData(@"VMs\Web", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HostPaths_IsFull(string? path, bool expected)
    {
        Assert.Equal(expected, HostPaths.IsFull(path));
    }

    /// <summary>
    /// The host path helpers trim, join and split Windows paths on each operating system.
    /// </summary>
    [Fact]
    public void HostPaths_TrimCombineFileName()
    {
        Assert.Equal(@"D:\", HostPaths.Trim(@" D:\\ "));
        Assert.Equal(@"D:\VMs", HostPaths.Trim(@"D:\VMs\/"));
        Assert.Equal(@"D:\a.vhdx", HostPaths.Combine("D:", "a.vhdx"));
        Assert.Equal(@"D:\VMs\a.vhdx", HostPaths.Combine(@"D:\VMs\", "a.vhdx"));
        Assert.Equal("a.vhdx", HostPaths.FileName(@"C:\x/y\a.vhdx"));
        Assert.Equal("a.vhdx", HostPaths.FileName("a.vhdx"));
    }

    /// <summary>
    /// The result text names the virtual machine and the destination.
    /// </summary>
    [Fact]
    public void ResultText_NamesDestination()
    {
        Assert.Equal("Moved \"Web\" to hv02.", VmMigrationRules.ResultText("Web", new VmMigrationOptions(VmMigrationScope.Host, " hv02 ")));
        Assert.Equal("Moved \"Web\" and its files to hv02.", VmMigrationRules.ResultText("Web", new VmMigrationOptions(VmMigrationScope.HostAndStorage, "hv02", @"D:\W")));
        Assert.Equal(@"Moved the files of ""Web"" to D:\W.", VmMigrationRules.ResultText("Web", new VmMigrationOptions(VmMigrationScope.Storage, null, @"D:\W\")));
    }
}
