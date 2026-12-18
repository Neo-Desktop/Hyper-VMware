using HyperVmware.Models;
using HyperVmware.Models.Disks;

namespace HyperVmware.Tests.Disks;

/// <summary>
/// Tests for <see cref="VirtualDiskRules"/>: the checks of the disk utilities and the names of converted files.
/// </summary>
public sealed class VirtualDiskRulesTests
{
    /// <summary>
    /// Makes disk data for a test.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="type">The type.</param>
    /// <param name="size">The virtual size in bytes. Zero for 127 GB.</param>
    /// <returns>The disk data.</returns>
    internal static VirtualDiskInfo Disk(VirtualDiskFormat format, VirtualDiskType type, long size = 0) =>
        new($@"D:\VMs\web01{VirtualDiskRules.Extension(format)}", format, type, size == 0 ? 127L << 30 : size, 10L << 30, null);

    /// <summary>The extension gives the format. A snapshot disk has the format of its parent.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="expected">The expected format.</param>
    [Theory]
    [InlineData(@"D:\VMs\a.vhd", VirtualDiskFormat.Vhd)]
    [InlineData(@"D:\VMs\a.VHDX", VirtualDiskFormat.Vhdx)]
    [InlineData(@"D:\VMs\a_1234.avhdx", VirtualDiskFormat.Vhdx)]
    [InlineData(@"D:\VMs\a_1234.avhd", VirtualDiskFormat.Vhd)]
    [InlineData(@"\\server\share\shared.vhds", VirtualDiskFormat.VhdSet)]
    [InlineData(@"D:\VMs\setup.iso", VirtualDiskFormat.Unknown)]
    [InlineData(@"D:\v1.vhdx\disk", VirtualDiskFormat.Unknown)]
    [InlineData("", VirtualDiskFormat.Unknown)]
    public void FormatComesFromTheExtension(string path, VirtualDiskFormat expected) =>
        Assert.Equal(expected, VirtualDiskRules.FormatOf(path));

    /// <summary>The new file goes in the folder of the source, with a type suffix and the extension of the format.</summary>
    /// <param name="source">The source path.</param>
    /// <param name="format">The new format.</param>
    /// <param name="type">The new type.</param>
    /// <param name="expected">The expected path.</param>
    [Theory]
    [InlineData(@"D:\VMs\web01.vhd", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic, @"D:\VMs\web01-dynamic.vhdx")]
    [InlineData(@"D:\VMs\web01-dynamic.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed, @"D:\VMs\web01-fixed.vhdx")]
    [InlineData(@"D:\VMs\web01-FIXED.vhdx", VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic, @"D:\VMs\web01-dynamic.vhd")]
    [InlineData(@"D:\v1.0\disk", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed, @"D:\v1.0\disk-fixed.vhdx")]
    [InlineData("disk.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed, "disk-fixed.vhdx")]
    public void SuggestTargetPathKeepsTheFolder(string source, VirtualDiskFormat format, VirtualDiskType type, string expected) =>
        Assert.Equal(expected, VirtualDiskRules.SuggestTargetPath(source, format, type));

    /// <summary>Only a virtual machine that is off can use the utilities.</summary>
    [Fact]
    public void OnlyOffPermitsTheUtilities()
    {
        Assert.Null(VirtualDiskRules.StateProblem(VmState.Off));
        Assert.NotNull(VirtualDiskRules.StateProblem(VmState.Running));
        Assert.NotNull(VirtualDiskRules.StateProblem(VmState.Saved));
        Assert.NotNull(VirtualDiskRules.StateProblem(VmState.Paused));
    }

    /// <summary>Hyper-V compacts dynamic, differencing and fixed VHDX disks, but not fixed VHD disks, shared disks or mounted disks.</summary>
    [Fact]
    public void CompactRules()
    {
        Assert.Null(VirtualDiskRules.CompactProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)));
        Assert.Null(VirtualDiskRules.CompactProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed)));
        Assert.Null(VirtualDiskRules.CompactProblem(Disk(VirtualDiskFormat.Vhd, VirtualDiskType.Differencing)));
        Assert.NotNull(VirtualDiskRules.CompactProblem(Disk(VirtualDiskFormat.Vhd, VirtualDiskType.Fixed)));
        Assert.NotNull(VirtualDiskRules.CompactProblem(Disk(VirtualDiskFormat.VhdSet, VirtualDiskType.Dynamic)));
        Assert.NotNull(VirtualDiskRules.CompactProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic) with { IsMounted = true }));
    }

    /// <summary>A disk mounts one time. A shared disk does not mount.</summary>
    [Fact]
    public void MountRules()
    {
        Assert.Null(VirtualDiskRules.MountProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)));
        Assert.NotNull(VirtualDiskRules.MountProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic) with { IsMounted = true }));
        Assert.NotNull(VirtualDiskRules.MountProblem(Disk(VirtualDiskFormat.VhdSet, VirtualDiskType.Fixed)));
    }

    /// <summary>A good conversion has no problem. A differencing disk can become a dynamic disk of the same format.</summary>
    [Fact]
    public void ConvertAcceptsGoodRequests()
    {
        VirtualDiskInfo vhd = Disk(VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic);
        Assert.Null(VirtualDiskRules.ConvertProblem(vhd, new(vhd.Path, @"D:\VMs\new.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)));
        Assert.Null(VirtualDiskRules.ConvertProblem(vhd, new(vhd.Path, @"D:\VMs\new.vhd", VirtualDiskFormat.Vhd, VirtualDiskType.Fixed)));

        VirtualDiskInfo child = Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Differencing);
        Assert.Null(VirtualDiskRules.ConvertProblem(child, new(child.Path, @"D:\VMs\merged.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)));
    }

    /// <summary>The checks refuse bad requests with a text for the user.</summary>
    [Fact]
    public void ConvertRefusesBadRequests()
    {
        VirtualDiskInfo disk = Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic);
        string? Problem(string target, VirtualDiskFormat format, VirtualDiskType type, VirtualDiskInfo? source = null) =>
            VirtualDiskRules.ConvertProblem(source ?? disk, new(disk.Path, target, format, type));

        Assert.Contains("already", Problem(@"D:\VMs\b.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic));
        Assert.Contains(".vhd", Problem(@"D:\VMs\b.vhdx", VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic));
        Assert.Contains("different file", Problem(disk.Path, VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed));
        Assert.Contains("Type the path", Problem("  ", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed));
        Assert.NotNull(Problem(@"D:\VMs\b.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Differencing));
        Assert.NotNull(Problem(@"D:\VMs\b.vhds", VirtualDiskFormat.VhdSet, VirtualDiskType.Fixed));
        Assert.NotNull(Problem(@"D:\VMs\b.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed, disk with { IsMounted = true }));
        Assert.NotNull(Problem(@"D:\VMs\b.vhdx", VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed, Disk(VirtualDiskFormat.VhdSet, VirtualDiskType.Fixed)));
    }

    /// <summary>A disk larger than 2040 GB cannot become a VHD file.</summary>
    [Fact]
    public void ConvertRefusesLargeVhd()
    {
        VirtualDiskInfo large = Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic, VirtualDiskRules.MaxVhdBytes + 1);
        Assert.Contains("2040", VirtualDiskRules.ConvertProblem(large, new(large.Path, @"D:\VMs\b.vhd", VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic)));

        VirtualDiskInfo limit = large with { MaxInternalSize = VirtualDiskRules.MaxVhdBytes };
        Assert.Null(VirtualDiskRules.ConvertProblem(limit, new(limit.Path, @"D:\VMs\b.vhd", VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic)));
    }

    /// <summary>The first proposal always differs from the source, so that the Convert button can run.</summary>
    /// <param name="format">The source format.</param>
    /// <param name="type">The source type.</param>
    /// <param name="newFormat">The expected format.</param>
    /// <param name="newType">The expected type.</param>
    [Theory]
    [InlineData(VirtualDiskFormat.Vhd, VirtualDiskType.Dynamic, VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)]
    [InlineData(VirtualDiskFormat.Vhd, VirtualDiskType.Fixed, VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed)]
    [InlineData(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic, VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed)]
    [InlineData(VirtualDiskFormat.Vhdx, VirtualDiskType.Fixed, VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)]
    [InlineData(VirtualDiskFormat.Vhdx, VirtualDiskType.Differencing, VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)]
    public void DefaultConversionChangesTheDisk(VirtualDiskFormat format, VirtualDiskType type, VirtualDiskFormat newFormat, VirtualDiskType newType)
    {
        VirtualDiskInfo disk = Disk(format, type);
        (VirtualDiskFormat f, VirtualDiskType t) = VirtualDiskRules.DefaultConversion(disk);
        Assert.Equal((newFormat, newType), (f, t));
        string target = VirtualDiskRules.SuggestTargetPath(disk.Path, f, t);
        Assert.Null(VirtualDiskRules.ConvertProblem(disk, new(disk.Path, target, f, t)));
    }

    /// <summary>A differencing disk cannot replace the disk of the virtual machine, because the snapshots use it.</summary>
    [Fact]
    public void ReplaceRefusesDifferencingDisks()
    {
        Assert.Null(VirtualDiskRules.ReplaceProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Dynamic)));
        Assert.NotNull(VirtualDiskRules.ReplaceProblem(Disk(VirtualDiskFormat.Vhdx, VirtualDiskType.Differencing)));
    }
}
