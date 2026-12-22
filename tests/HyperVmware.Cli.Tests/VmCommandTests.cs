using HyperVmware.Cli.Core;
using HyperVmware.Manage;
using HyperVmware.Models;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for the clone and deleteVM commands.
/// </summary>
public sealed class VmCommandTests
{
    /// <summary>clone uses the folder name as the default name and the current state as the source.</summary>
    [Fact]
    public async Task CloneUsesFolderNameByDefault()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Web", VmState.Off);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("clone", "Web", @"D:\VMs\Web02\", "full"));
        Assert.Equal([$"Clone {id} CurrentDisks"], cli.Host.Log);
        Assert.Equal("Web02", cli.Host.LastClone!.Name);
        Assert.Equal(VmCloneType.Full, cli.Host.LastClone.Type);
    }

    /// <summary>clone accepts the options in each order, and finds the snapshot by its path.</summary>
    [Fact]
    public async Task CloneFromSnapshotWithName()
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Web", VmState.Running);
        cli.Host.AddSnapshot(id, "Base");
        string snapshot = cli.Host.AddSnapshot(id, "Updates");
        cli.Host.CloneWarning = "The temporary snapshot stays.";

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("clone", "Web", @"D:\VMs\X", "LINKED", "-cloneName=Web 03", "-snapshot=Base/Updates"));
        Assert.Equal([$"Clone {id} ExistingSnapshot"], cli.Host.Log);
        Assert.Equal(new VmCloneOptions("Web 03", @"D:\VMs\X", VmCloneType.Linked, "Microsoft:" + snapshot), cli.Host.LastClone);
        Assert.Equal("Warning: The temporary snapshot stays.\n", cli.Error);
    }

    /// <summary>A clone with an incorrect type or option is a usage error. A folder that is not full is a failure.</summary>
    [Fact]
    public async Task CloneRejectsIncorrectParameters()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Off);

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("clone", "Web", @"D:\X"));
        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("clone", "Web", @"D:\X", "half"));
        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("clone", "Web", @"D:\X", "full", "-name=Y"));
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("clone", "Web", "X", "full"));
        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("clone", "Web", @"D:\X", "full", "-snapshot=None"));
        Assert.Empty(cli.Host.Log);
    }

    /// <summary>deleteVM deletes a virtual machine that is off or suspended, and tells which disks stay.</summary>
    [Theory]
    [InlineData(VmState.Off)]
    [InlineData(VmState.Saved)]
    public async Task DeleteVmReportsKeptDisks(VmState state)
    {
        var cli = new CliHarness();
        string id = cli.Host.AddVm("Web", state);
        cli.Host.DeleteResult = new VmDeleteResult([], [@"D:\base.vhdx"], []);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("deleteVM", "Web"));
        Assert.Equal([$"DeleteVm {id}"], cli.Host.Log);
        Assert.Contains(@"D:\base.vhdx was kept", cli.Error);
    }

    /// <summary>deleteVM does not delete a virtual machine that is on.</summary>
    [Theory]
    [InlineData(VmState.Running)]
    [InlineData(VmState.Paused)]
    public async Task DeleteVmRefusesRunningVm(VmState state)
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", state);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("deleteVM", "Web"));
        Assert.Empty(cli.Host.Log);
        Assert.Contains("poweredOff or suspended", cli.Error);
    }

    /// <summary>deleteVM fails when a disk stays by mistake.</summary>
    [Fact]
    public async Task DeleteVmFailsWhenDiskStays()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Web", VmState.Off);
        cli.Host.DeleteResult = new VmDeleteResult([], [], [@"D:\web.vhdx"]);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("deleteVM", "Web"));
        Assert.Contains(@"D:\web.vhdx", cli.Error);
    }
}
