using HyperVmware.Manage;
using Xunit;

namespace HyperVmware.Manage.Tests;

/// <summary>
/// Tests for the search of the virtual machines that need a disk (<see cref="VirtualDiskUse"/>).
/// </summary>
public sealed class VirtualDiskUseTests
{
    private const string Base = @"D:\VMs\base.vhdx";
    private static readonly DiskUser Source = new("1", "Source");
    private static readonly DiskUser Clone = new("2", "Clone");

    /// <summary>The direct users and the users of child disks are separate. The comparison ignores case and separators.</summary>
    [Fact]
    public void FindsDirectAndParentUse()
    {
        VmDiskReference[] references =
        {
            new(Source, @"d:/vms/BASE.vhdx"),
            new(Source, @"D:\VMs\snap.avhdx"),
            new(Clone, @"D:\VMs\clone.vhdx"),
            new(new DiskUser("3", "Other"), @"D:\VMs\other.vhdx"),
        };
        var parents = new Dictionary<string, string> { [@"D:\VMs\clone.vhdx"] = @"D:\VMs\snap.avhdx", [@"D:\VMs\snap.avhdx"] = Base };

        VirtualDiskUse use = VirtualDiskUse.Find(Base, references, parents.GetValueOrDefault);
        Assert.Equal(new[] { Source }, use.Direct);
        Assert.Equal(new[] { Clone, Source }, use.AsParent);

        VirtualDiskUse snapshot = VirtualDiskUse.Find(@"D:\VMs\snap.avhdx", references, parents.GetValueOrDefault);
        Assert.Equal(new[] { Clone }, snapshot.AsParent);
    }

    /// <summary>On a host with many linked clones of a long chain, each parent is read one time and all the clones are found.</summary>
    [Fact]
    public void ReadsEachParentOnce()
    {
        const int Clones = 1000;
        const int Chain = 20;
        var parents = new Dictionary<string, string> { [@"D:\s1.avhdx"] = Base };
        for (int i = 2; i <= Chain; i++)
        {
            parents[$@"D:\s{i}.avhdx"] = $@"D:\s{i - 1}.avhdx";
        }

        var references = new List<VmDiskReference>();
        for (int i = 0; i < Clones; i++)
        {
            parents[$@"D:\c{i}.vhdx"] = $@"D:\s{Chain}.avhdx";
            references.Add(new VmDiskReference(new DiskUser($"{i}", $"Clone {i}"), $@"D:\c{i}.vhdx"));
        }

        int reads = 0;
        VirtualDiskUse use = VirtualDiskUse.Find(Base, references, path =>
        {
            reads++;
            return parents.GetValueOrDefault(path);
        });

        Assert.Equal(Clones, use.AsParent.Count);
        Assert.Equal(Clones + Chain, reads);
    }

    /// <summary>A loop in the parents and an empty path stop the walk.</summary>
    [Fact]
    public void LoopsStop()
    {
        var parents = new Dictionary<string, string> { [@"D:\a.vhdx"] = @"D:\b.vhdx", [@"D:\b.vhdx"] = @"D:\a.vhdx" };
        VirtualDiskUse use = VirtualDiskUse.Find(
            Base, new[] { new VmDiskReference(Source, @"D:\a.vhdx"), new VmDiskReference(Clone, " ") }, parents.GetValueOrDefault);
        Assert.Empty(use.Direct);
        Assert.Empty(use.AsParent);
    }

    /// <summary>The name list shows three names at most.</summary>
    [Fact]
    public void NamesAreShort()
    {
        DiskUser[] users = Enumerable.Range(1, 5).Select(i => new DiskUser($"{i}", $"VM{i}")).ToArray();
        Assert.Equal("VM1, VM2, VM3 and 2 more", VirtualDiskUse.Names(users));
        Assert.Equal("VM1", VirtualDiskUse.Names(users[..1]));
    }
}
