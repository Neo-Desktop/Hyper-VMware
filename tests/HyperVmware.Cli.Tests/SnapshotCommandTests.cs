using HyperVmware.Cli.Core;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// Tests for snapshot, listSnapshots, deleteSnapshot and revertToSnapshot.
/// </summary>
public sealed class SnapshotCommandTests
{
    /// <summary>
    /// Makes a virtual machine with this tree: Base, then Updates below it, then a second branch from Base
    /// with a checkpoint that is also named Updates, then Tools below that.
    /// A recovery checkpoint sits between Base and the second branch.
    /// </summary>
    /// <param name="cli">The harness.</param>
    /// <returns>The virtual machine GUID and the checkpoint GUIDs.</returns>
    private static (string Vm, string Base, string Updates1, string Updates2, string Tools) Tree(CliHarness cli)
    {
        string vm = cli.Host.AddVm("Lab", VmState.Off);
        string root = cli.Host.AddSnapshot(vm, "Base");
        string u1 = cli.Host.AddSnapshot(vm, "Updates");
        cli.Host.SetCurrent(vm, root);
        cli.Host.AddSnapshot(vm, "Backup", SnapshotKind.Recovery);
        string u2 = cli.Host.AddSnapshot(vm, "Updates");
        string tools = cli.Host.AddSnapshot(vm, "Tools");
        return (vm, root, u1, u2, tools);
    }

    /// <summary>snapshot takes a checkpoint with the name and writes nothing.</summary>
    [Fact]
    public async Task TakeSnapshot()
    {
        var cli = new CliHarness();
        string vm = cli.Host.AddVm("Lab", VmState.Running);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("snapshot", "Lab", "Before upgrade"));
        Assert.Equal(["Before upgrade"], cli.Host.SnapshotNames(vm));
        Assert.Equal(string.Empty, cli.Out);
    }

    /// <summary>snapshot without a name is a usage error.</summary>
    [Fact]
    public async Task TakeSnapshotNeedsName()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Lab", VmState.Running);

        Assert.Equal(ExitCodes.Usage, await cli.RunAsync("snapshot", "Lab"));
        Assert.Contains("hvrun snapshot VM NAME", cli.Error);
    }

    /// <summary>A name that the host refuses gives the message of the checkpoint service.</summary>
    [Fact]
    public async Task TakeSnapshotReportsServiceError()
    {
        var cli = new CliHarness();
        cli.Host.AddVm("Lab", VmState.Running);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("snapshot", "Lab", new string('x', 101)));
        Assert.StartsWith("Error: ", cli.Error);
    }

    /// <summary>listSnapshots writes the total and the names in tree order, without recovery checkpoints.</summary>
    [Fact]
    public async Task ListSnapshotsFlat()
    {
        var cli = new CliHarness();
        Tree(cli);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("listSnapshots", "Lab"));
        Assert.Equal("Total snapshots: 4\nBase\nUpdates\nUpdates\nTools\n", cli.Out);
    }

    /// <summary>listSnapshots showTree puts one tab for each level below the first checkpoint.</summary>
    [Fact]
    public async Task ListSnapshotsTree()
    {
        var cli = new CliHarness();
        Tree(cli);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("listSnapshots", "Lab", "showtree"));
        Assert.Equal("Total snapshots: 4\nBase\n\tUpdates\n\tUpdates\n\t\tTools\n", cli.Out);
    }

    /// <summary>A name that two checkpoints have is an error that gives their paths and GUIDs.</summary>
    [Fact]
    public async Task AmbiguousNameNeedsPath()
    {
        var cli = new CliHarness();
        var t = Tree(cli);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("revertToSnapshot", "Lab", "updates"));
        Assert.Contains("Base/Updates", cli.Error);
        Assert.Contains(t.Updates1, cli.Error);
        Assert.Contains(t.Updates2, cli.Error);
        Assert.DoesNotContain("Apply", string.Join(' ', cli.Host.Log));
    }

    /// <summary>A path finds a checkpoint below a recovery checkpoint, because the tree hides recovery checkpoints.</summary>
    [Fact]
    public async Task PathFindsCheckpoint()
    {
        var cli = new CliHarness();
        var t = Tree(cli);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("revertToSnapshot", "Lab", "base/updates/TOOLS"));
        Assert.Equal(t.Tools, cli.Host.CurrentOf(t.Vm));
    }

    /// <summary>The GUID finds a checkpoint when the name is ambiguous.</summary>
    [Fact]
    public async Task GuidFindsCheckpoint()
    {
        var cli = new CliHarness();
        var t = Tree(cli);

        Assert.Equal(ExitCodes.Success, await cli.RunAsync("revertToSnapshot", "Lab", t.Updates1.ToLowerInvariant()));
        Assert.Equal(t.Updates1, cli.Host.CurrentOf(t.Vm));
    }

    /// <summary>deleteSnapshot keeps the children by default, and andDeleteChildren deletes them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteSnapshot(bool children)
    {
        var cli = new CliHarness();
        var t = Tree(cli);
        string[] args = children ? ["deleteSnapshot", "Lab", "Tools", "andDeleteChildren"] : ["deleteSnapshot", "Lab", "Tools"];

        Assert.Equal(ExitCodes.Success, await cli.RunAsync(args));
        Assert.Equal([$"Delete {t.Vm} {t.Tools} {children}"], cli.Host.Log);
    }

    /// <summary>A missing checkpoint is an error.</summary>
    [Fact]
    public async Task MissingSnapshot()
    {
        var cli = new CliHarness();
        Tree(cli);

        Assert.Equal(ExitCodes.Failure, await cli.RunAsync("deleteSnapshot", "Lab", "Nope"));
        Assert.Equal("Error: The snapshot \"Nope\" does not exist.\n", cli.Error);
    }
}
