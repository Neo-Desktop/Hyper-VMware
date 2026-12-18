using HyperVmware.Manage;
using Xunit;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests the disk choice of Delete from Disk in <see cref="VmDiskCleanupPlan"/>.
/// </summary>
public class VmDiskCleanupPlanTests
{
    /// <summary>
    /// Gives a parent function from a table of child and parent paths, and counts the calls.
    /// </summary>
    /// <param name="calls">The count of calls for each path.</param>
    /// <param name="pairs">The child and parent paths.</param>
    /// <returns>The parent function.</returns>
    private static Func<string, string?> Parents(Dictionary<string, int> calls, params (string Child, string Parent)[] pairs)
    {
        var table = pairs.ToDictionary(p => p.Child, p => p.Parent, StringComparer.OrdinalIgnoreCase);
        return path =>
        {
            calls[path] = calls.GetValueOrDefault(path) + 1;
            return table.GetValueOrDefault(path);
        };
    }

    /// <summary>
    /// The disks of a virtual machine that no other virtual machine uses are deleted.
    /// </summary>
    [Fact]
    public void UnusedDisksAreDeleted()
    {
        VmDiskCleanupPlan plan = VmDiskCleanupPlan.Create(
            new[] { @"D:\VMs\A\a.vhdx", @"D:\VMs\A\a_1234.avhdx" },
            new[] { @"D:\VMs\B\b.vhdx" },
            Parents(new()));

        Assert.Equal(new[] { @"D:\VMs\A\a.vhdx", @"D:\VMs\A\a_1234.avhdx" }, plan.Delete);
        Assert.Empty(plan.Keep);
    }

    /// <summary>
    /// The snapshot disk that a linked clone uses as its parent is kept, and so is the base disk under it.
    /// The current disk of the source is deleted.
    /// </summary>
    [Fact]
    public void ParentsOfLinkedCloneAreKept()
    {
        var calls = new Dictionary<string, int>();
        VmDiskCleanupPlan plan = VmDiskCleanupPlan.Create(
            new[] { @"D:\VMs\Src\src.vhdx", @"D:\VMs\Src\src_snap.avhdx", @"D:\VMs\Src\src_now.avhdx" },
            new[] { @"D:\VMs\Clone\clone.avhdx" },
            Parents(
                calls,
                (@"D:\VMs\Clone\clone.avhdx", @"D:\VMs\Src\src_snap.avhdx"),
                (@"D:\VMs\Src\src_snap.avhdx", @"D:\VMs\Src\src.vhdx")));

        Assert.Equal(new[] { @"D:\VMs\Src\src_now.avhdx" }, plan.Delete);
        Assert.Equal(new[] { @"D:\VMs\Src\src.vhdx", @"D:\VMs\Src\src_snap.avhdx" }, plan.Keep);
    }

    /// <summary>
    /// A disk that another virtual machine has directly, for example a shared disk, is kept.
    /// Path case and slash direction do not change the result.
    /// </summary>
    [Fact]
    public void SharedDiskIsKeptWithoutCase()
    {
        VmDiskCleanupPlan plan = VmDiskCleanupPlan.Create(
            new[] { @"D:\Shared\data.vhds", @"D:\VMs\A\a.vhdx" },
            new[] { "d:/shared/DATA.vhds" },
            Parents(new()));

        Assert.Equal(new[] { @"D:\VMs\A\a.vhdx" }, plan.Delete);
        Assert.Equal(new[] { @"D:\Shared\data.vhds" }, plan.Keep);
    }

    /// <summary>
    /// The parent of a disk of the deleted virtual machine is not deleted when the virtual machine does not have it,
    /// for example a template disk that is not in a virtual machine.
    /// </summary>
    [Fact]
    public void OwnParentsThatAreNotOwnedAreNotDeleted()
    {
        VmDiskCleanupPlan plan = VmDiskCleanupPlan.Create(
            new[] { @"D:\VMs\A\a.avhdx" },
            Array.Empty<string>(),
            Parents(new(), (@"D:\VMs\A\a.avhdx", @"D:\Templates\golden.vhdx")));

        Assert.Equal(new[] { @"D:\VMs\A\a.avhdx" }, plan.Delete);
        Assert.DoesNotContain(@"D:\Templates\golden.vhdx", plan.Delete);
    }

    /// <summary>
    /// Each disk goes to the parent function one time at most, also when many disks share a chain, and a loop stops the walk.
    /// </summary>
    [Fact]
    public void EachParentIsReadOnceAndLoopsStop()
    {
        var calls = new Dictionary<string, int>();
        VmDiskCleanupPlan.Create(
            new[] { @"D:\VMs\A\a.vhdx" },
            new[] { @"D:\c1.avhdx", @"D:\c2.avhdx", @"D:\c3.avhdx" },
            Parents(
                calls,
                (@"D:\c1.avhdx", @"D:\base.vhdx"),
                (@"D:\c2.avhdx", @"D:\base.vhdx"),
                (@"D:\c3.avhdx", @"D:\loop.avhdx"),
                (@"D:\loop.avhdx", @"D:\c3.avhdx")));

        Assert.All(calls.Values, count => Assert.Equal(1, count));
        Assert.Equal(1, calls[@"D:\base.vhdx"]);
    }

    /// <summary>
    /// Duplicate and empty own paths are removed, and with no own disks the parent function is not called.
    /// </summary>
    [Fact]
    public void DuplicatesAndEmptyInput()
    {
        var calls = new Dictionary<string, int>();
        VmDiskCleanupPlan empty = VmDiskCleanupPlan.Create(new[] { "", "  " }, new[] { @"D:\x.vhdx" }, Parents(calls));
        Assert.Empty(empty.Delete);
        Assert.Empty(calls);

        VmDiskCleanupPlan plan = VmDiskCleanupPlan.Create(
            new[] { @"D:\a.vhdx", @"d:\A.VHDX" },
            Array.Empty<string>(),
            Parents(calls));
        Assert.Single(plan.Delete);
    }
}
