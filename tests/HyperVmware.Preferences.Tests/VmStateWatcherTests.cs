using HyperVmware.Models;

namespace HyperVmware.Preferences.Tests;

/// <summary>
/// Tests for <see cref="VmStateWatcher"/>.
/// </summary>
public sealed class VmStateWatcherTests
{
    /// <summary>The first call gives no changes.</summary>
    [Fact]
    public void FirstCallIsBaseline()
    {
        var watcher = new VmStateWatcher();
        Assert.Empty(watcher.Update(new[] { ("a", "A", VmState.Running) }));
    }

    /// <summary>A change from off to on through "starting" gives one change, after the stable state.</summary>
    [Fact]
    public void TransitionalStatesAreSkipped()
    {
        var watcher = new VmStateWatcher();
        watcher.Update(new[] { ("a", "Alpha", VmState.Off) });

        Assert.Empty(watcher.Update(new[] { ("a", "Alpha", VmState.Starting) }));
        VmStateChange change = Assert.Single(watcher.Update(new[] { ("a", "Alpha", VmState.Running) }));

        Assert.Equal(VmState.Off, change.Old);
        Assert.Equal(VmState.Running, change.New);
        Assert.Equal("Alpha is now on.", change.Text);
        Assert.Empty(watcher.Update(new[] { ("a", "Alpha", VmState.Running) }));
    }

    /// <summary>New virtual machines give no change, and IDs compare without case.</summary>
    [Fact]
    public void NewMachinesAndIdCase()
    {
        var watcher = new VmStateWatcher();
        watcher.Update(new[] { ("ID-1", "One", VmState.Running) });

        IReadOnlyList<VmStateChange> changes = watcher.Update(new[]
        {
            ("id-1", "One", VmState.Saved),
            ("id-2", "Two", VmState.Running),
        });

        VmStateChange change = Assert.Single(changes);
        Assert.Equal("One is now suspended.", change.Text);
    }

    /// <summary>A removed virtual machine is forgotten: when it comes back, it gives no change.</summary>
    [Fact]
    public void RemovedMachinesAreForgotten()
    {
        var watcher = new VmStateWatcher();
        watcher.Update(new[] { ("a", "A", VmState.Off) });
        watcher.Update(Array.Empty<(string, string, VmState)>());

        Assert.Empty(watcher.Update(new[] { ("a", "A", VmState.Running) }));
    }
}
