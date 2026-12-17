using HyperVmware.Models;
using HyperVmware.Services;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the settings checks, the source plan and the snapshot tree order of <see cref="VmCloneServiceBase"/>.
/// </summary>
public class VmCloneServiceBaseTests
{
    private const string VmId = "6F1D3C1E-2B7A-4E43-9B53-0B8A7C1E5A11";

    /// <summary>
    /// Makes sure that correct settings give no error.
    /// </summary>
    [Fact]
    public void ValidateClone_AcceptsCorrectSettings()
    {
        VmCloneServiceBase.ValidateClone(VmId, new VmCloneOptions("Web02", @"D:\VMs\Web02"));
        VmCloneServiceBase.ValidateClone(VmId, new VmCloneOptions("Web02", @"\\nas\vms\Web02", VmCloneType.Linked, "Microsoft:1"));
    }

    /// <summary>
    /// Makes sure that each incorrect value gives an error.
    /// </summary>
    /// <param name="vmId">The source ID.</param>
    /// <param name="name">The clone name.</param>
    /// <param name="folder">The clone location.</param>
    [Theory]
    [InlineData("not-a-guid", "Web02", @"D:\VMs\Web02")]
    [InlineData(VmId, "", @"D:\VMs\Web02")]
    [InlineData(VmId, "   ", @"D:\VMs\Web02")]
    [InlineData(VmId, "Web:02", @"D:\VMs\Web02")]
    [InlineData(VmId, "Web02.", @"D:\VMs\Web02")]
    [InlineData(VmId, "Web02", "VMs\\Web02")]
    [InlineData(VmId, "Web02", "")]
    public void ValidateClone_RejectsIncorrectValues(string vmId, string name, string folder)
    {
        Assert.Throws<HyperVServiceException>(() => VmCloneServiceBase.ValidateClone(vmId, new VmCloneOptions(name, folder)));
    }

    /// <summary>
    /// Makes sure that a name longer than the Hyper-V limit gives an error.
    /// </summary>
    [Fact]
    public void ValidateClone_RejectsLongName()
    {
        string name = new('a', VmCloneServiceBase.MaxNameLength + 1);
        Assert.Throws<HyperVServiceException>(() => VmCloneServiceBase.ValidateClone(VmId, new VmCloneOptions(name, @"D:\VMs\a")));
    }

    /// <summary>
    /// Makes sure that the source plan gives a stable parent disk for each case.
    /// </summary>
    /// <param name="type">The clone type.</param>
    /// <param name="snapshotId">The snapshot, or null for the current state.</param>
    /// <param name="isOff">True when the source is off.</param>
    /// <param name="expected">The expected plan.</param>
    [Theory]
    [InlineData(VmCloneType.Full, null, true, CloneSourcePlan.CurrentDisks)]
    [InlineData(VmCloneType.Full, null, false, CloneSourcePlan.TemporarySnapshot)]
    [InlineData(VmCloneType.Linked, null, true, CloneSourcePlan.NewSnapshotKept)]
    [InlineData(VmCloneType.Linked, null, false, CloneSourcePlan.NewSnapshotKept)]
    [InlineData(VmCloneType.Linked, "Microsoft:1", false, CloneSourcePlan.ExistingSnapshot)]
    [InlineData(VmCloneType.Full, "Microsoft:1", false, CloneSourcePlan.ExistingSnapshot)]
    public void PlanSource_SelectsStableSource(VmCloneType type, string? snapshotId, bool isOff, CloneSourcePlan expected)
    {
        Assert.Equal(expected, VmCloneServiceBase.PlanSource(new VmCloneOptions("c", @"D:\c", type, snapshotId), isOff));
    }

    /// <summary>
    /// Makes sure that only the plans that make a snapshot give a snapshot name.
    /// </summary>
    [Fact]
    public void SnapshotNameFor_NamesOnlyMadeSnapshots()
    {
        Assert.Equal("Linked clone: Web02", VmCloneServiceBase.SnapshotNameFor(CloneSourcePlan.NewSnapshotKept, " Web02 "));
        Assert.Equal("Temporary for clone: Web02", VmCloneServiceBase.SnapshotNameFor(CloneSourcePlan.TemporarySnapshot, "Web02"));
        Assert.Null(VmCloneServiceBase.SnapshotNameFor(CloneSourcePlan.ExistingSnapshot, "Web02"));
        Assert.Null(VmCloneServiceBase.SnapshotNameFor(CloneSourcePlan.CurrentDisks, "Web02"));
    }

    /// <summary>
    /// Makes sure that the tree order puts each parent before its children, oldest first, with the correct depth.
    /// A snapshot with a missing parent is a root.
    /// </summary>
    [Fact]
    public void TreeOrder_GivesParentsFirstWithDepth()
    {
        var day = new DateTime(2026, 1, 1);
        var snapshots = new[]
        {
            new VmSnapshotInfo("c", "Child B", day.AddDays(3), "a"),
            new VmSnapshotInfo("a", "Root", day, null),
            new VmSnapshotInfo("b", "Child A", day.AddDays(1), "a"),
            new VmSnapshotInfo("d", "Grandchild", day.AddDays(2), "b"),
            new VmSnapshotInfo("e", "Orphan", day.AddDays(4), "missing"),
        };

        var order = VmCloneServiceBase.TreeOrder(snapshots);

        Assert.Equal(new[] { "a", "b", "d", "c", "e" }, order.Select(o => o.Snapshot.Id));
        Assert.Equal(new[] { 0, 1, 2, 1, 0 }, order.Select(o => o.Depth));
    }

    /// <summary>
    /// Makes sure that a loop in the parent links does not stop the tree order.
    /// </summary>
    [Fact]
    public void TreeOrder_StopsOnLoop()
    {
        var snapshots = new[]
        {
            new VmSnapshotInfo("root", "Root", DateTime.MinValue, null),
            new VmSnapshotInfo("x", "X", DateTime.MinValue, "y"),
            new VmSnapshotInfo("y", "Y", DateTime.MinValue, "x"),
        };

        Assert.Single(VmCloneServiceBase.TreeOrder(snapshots));
    }
}
