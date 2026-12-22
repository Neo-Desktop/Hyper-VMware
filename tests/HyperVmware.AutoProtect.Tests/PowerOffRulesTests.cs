using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;
using Xunit;

namespace HyperVmware.AutoProtect.Tests;

/// <summary>
/// Tests for <see cref="PowerOffRules"/> and the file stores of the power-off settings.
/// </summary>
public sealed class PowerOffRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 14, 30, 0);

    /// <summary>The revert goes past the AutoProtect, automatic and recovery snapshots to the snapshot of the user.</summary>
    [Fact]
    public void RevertTargetIsTheNearestUserSnapshot()
    {
        var list = new VmSnapshotList("vm", new[]
        {
            new VmSnapshot("base", null, "Base", "", Now),
            new VmSnapshot("clean", "base", "Clean", "", Now),
            new VmSnapshot("auto", "clean", "AutoProtect", AutoProtectRules.MakeNotes(new AutoProtectSettings()), Now),
            new VmSnapshot("backup", "auto", "Backup", "", Now, SnapshotKind.Recovery),
            new VmSnapshot("start", "backup", "Automatic Checkpoint", "", Now, IsAutomatic: true),
            new VmSnapshot("branch", "clean", "Other branch", "", Now),
        }, "start");

        Assert.Equal("clean", PowerOffRules.FindRevertTarget(list)?.Id);
    }

    /// <summary>There is no target without a user snapshot, and a loop in the host data ends.</summary>
    [Fact]
    public void RevertTargetCanBeMissing()
    {
        Assert.Null(PowerOffRules.FindRevertTarget(new VmSnapshotList("vm", Array.Empty<VmSnapshot>(), null)));
        var loop = new[]
        {
            new VmSnapshot("a", "b", "A", "", Now, IsAutomatic: true),
            new VmSnapshot("b", "a", "B", "", Now, IsAutomatic: true),
        };
        Assert.Null(PowerOffRules.FindRevertTarget(new VmSnapshotList("vm", loop, "a")));
    }

    /// <summary>The files keep the setting and the memory, and a missing file gives the defaults.</summary>
    [Fact]
    public void FileStoresKeepTheValues()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string vm = Guid.NewGuid().ToString();
            Assert.Equal(PowerOffSettings.Default, new PowerOffStore(root).Load("host", vm));
            Assert.True(new PowerOffStore(root).Save("host", vm, new PowerOffSettings { Action = PowerOffAction.Revert }));
            Assert.Equal(PowerOffAction.Revert, new PowerOffStore(root).Load("host", vm).Action);

            string watch = Path.Combine(root, "watch");
            Assert.True(new PowerOffWatchStore(watch).Save("host", vm, new PowerOffWatch { WasOn = true }));
            Assert.True(new PowerOffWatchStore(watch).Load("host", vm).WasOn);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
