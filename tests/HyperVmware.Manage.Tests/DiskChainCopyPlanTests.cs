using HyperVmware.Manage;
using Xunit;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests for the copy of the disks of a virtual machine with snapshots (<see cref="DiskChainCopyPlan"/>).
/// </summary>
public sealed class DiskChainCopyPlanTests
{
    private const string Base = @"D:\Export\Virtual Hard Disks\web.vhdx";
    private const string First = @"D:\Export\Virtual Hard Disks\web_1.avhdx";
    private const string Second = @"D:\Export\Virtual Hard Disks\web_2.avhdx";

    /// <summary>The parents come first, each file is in the plan one time, and each copy gets the copy of its parent.</summary>
    [Fact]
    public void CopiesEachChainFileOnceParentsFirst()
    {
        var parents = new Dictionary<string, string?> { [Second] = First, [First] = Base, [Base] = null };
        var reads = new List<string>();
        DiskChainCopyPlan plan = DiskChainCopyPlan.Create(
            new[] { Second, Base, First, Second.ToUpperInvariant() },
            path =>
            {
                reads.Add(path);
                return parents[path];
            },
            @"E:\VMs\Web\Virtual Hard Disks\");

        Assert.Equal(
            new[]
            {
                new DiskChainCopy(Base, @"E:\VMs\Web\Virtual Hard Disks\web.vhdx", null),
                new DiskChainCopy(First, @"E:\VMs\Web\Virtual Hard Disks\web_1.avhdx", @"E:\VMs\Web\Virtual Hard Disks\web.vhdx"),
                new DiskChainCopy(Second, @"E:\VMs\Web\Virtual Hard Disks\web_2.avhdx", @"E:\VMs\Web\Virtual Hard Disks\web_1.avhdx"),
            },
            plan.Copies);
        Assert.Equal(3, reads.Count);
        Assert.Equal(@"E:\VMs\Web\Virtual Hard Disks\web_1.avhdx", plan.TargetOf(First.ToLowerInvariant()));
    }

    /// <summary>Two branches of the snapshot tree share the copy of their parent.</summary>
    [Fact]
    public void BranchesShareTheParent()
    {
        var parents = new Dictionary<string, string?> { [First] = Base, [Second] = Base, [Base] = null };
        DiskChainCopyPlan plan = DiskChainCopyPlan.Create(new[] { First, Second }, path => parents[path], @"E:\New");

        Assert.Equal(new[] { Base, First, Second }, plan.Copies.Select(c => c.Source));
        Assert.All(plan.Copies.Skip(1), copy => Assert.Equal(@"E:\New\web.vhdx", copy.TargetParent));
    }

    /// <summary>Two disks with the same name in different folders get different names.</summary>
    [Fact]
    public void SameNamesGetNumbers()
    {
        DiskChainCopyPlan plan = DiskChainCopyPlan.Create(new[] { @"D:\A\disk.vhdx", @"D:\B\Disk.vhdx" }, _ => null, @"E:\New");
        Assert.Equal(new[] { @"E:\New\disk.vhdx", @"E:\New\Disk (2).vhdx" }, plan.Copies.Select(c => c.Target));
    }

    /// <summary>A loop in the parents is an error, not an endless walk.</summary>
    [Fact]
    public void LoopIsAnError()
    {
        var parents = new Dictionary<string, string?> { [First] = Second, [Second] = First };
        Assert.Throws<InvalidOperationException>(() => DiskChainCopyPlan.Create(new[] { First }, path => parents[path], @"E:\New"));
    }

    /// <summary>A disk that the host cannot read stops the plan, because its snapshots would not work.</summary>
    [Fact]
    public void ReadErrorStopsThePlan() =>
        Assert.Throws<IOException>(() => DiskChainCopyPlan.Create(new[] { First }, _ => throw new IOException(), @"E:\New"));
}
