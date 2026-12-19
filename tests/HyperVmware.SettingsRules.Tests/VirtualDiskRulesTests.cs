using HyperVmware.SettingsRules;
using Xunit;

namespace HyperVmware.SettingsRules.Tests;

/// <summary>
/// Tests the virtual disk format and shared disk rules of <see cref="VirtualDiskRules"/>.
/// </summary>
public class VirtualDiskRulesTests
{
    /// <summary>
    /// The file name extension gives the format. The letter case and spaces at the end do not change the result.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="expected">The expected format.</param>
    [Theory]
    [InlineData(@"C:\Disks\a.vhdx", VirtualDiskFormat.Vhdx)]
    [InlineData(@"C:\Disks\a.VHD", VirtualDiskFormat.Vhd)]
    [InlineData(@"C:\Disks\a.vhds  ", VirtualDiskFormat.VhdSet)]
    [InlineData(@"C:\Disks\a.iso", VirtualDiskFormat.Unknown)]
    [InlineData(@"C:\Disks\vhdx", VirtualDiskFormat.Unknown)]
    [InlineData(@"C:\Disks\a_6F1C.avhdx", VirtualDiskFormat.Vhdx)]
    [InlineData(@"C:\Disks\a_6F1C.AVHD", VirtualDiskFormat.Vhd)]
    [InlineData(@"C:\v1.vhdx\disk", VirtualDiskFormat.Unknown)]
    [InlineData("", VirtualDiskFormat.Unknown)]
    [InlineData(null, VirtualDiskFormat.Unknown)]
    public void FormatComesFromTheExtension(string? path, VirtualDiskFormat expected) =>
        Assert.Equal(expected, VirtualDiskRules.FormatOf(path));

    /// <summary>
    /// The format values are the values of Msvm_VirtualHardDiskSettingData.Format.
    /// </summary>
    [Fact]
    public void FormatValuesAgreeWithWmi()
    {
        Assert.Equal(2, (int)VirtualDiskFormat.Vhd);
        Assert.Equal(3, (int)VirtualDiskFormat.Vhdx);
        Assert.Equal(4, (int)VirtualDiskFormat.VhdSet);
    }

    /// <summary>
    /// A VHD file is limited to 2040 GB. VHDX and VHD Set files are limited to 64 TB.
    /// </summary>
    [Fact]
    public void MaximumSizeDependsOnTheFormat()
    {
        Assert.Equal(2040, VirtualDiskRules.MaximumGB(VirtualDiskFormat.Vhd));
        Assert.Equal(65536, VirtualDiskRules.MaximumGB(VirtualDiskFormat.Vhdx));
        Assert.Equal(65536, VirtualDiskRules.MaximumGB(VirtualDiskFormat.VhdSet));
    }

    /// <summary>
    /// Shared disks and VHD Set files need a SCSI controller. A shared disk cannot use a VHD file.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="shared">True for a shared disk.</param>
    /// <param name="onScsi">True when the drive is on a SCSI controller.</param>
    /// <param name="valid">True when the values are correct.</param>
    [Theory]
    [InlineData(@"C:\a.vhdx", false, false, true)]
    [InlineData(@"C:\a.vhdx", true, true, true)]
    [InlineData(@"C:\a.vhds", true, true, true)]
    [InlineData(@"C:\a.vhds", false, true, true)]
    [InlineData(@"C:\a.vhdx", true, false, false)]
    [InlineData(@"C:\a.vhds", false, false, false)]
    [InlineData(@"C:\a.vhd", true, true, false)]
    [InlineData(@"C:\a.img", false, true, false)]
    [InlineData("", true, true, true)]
    public void SharedDisksAreValidated(string path, bool shared, bool onScsi, bool valid) =>
        Assert.Equal(valid, VirtualDiskRules.ValidateDisk(path, shared, onScsi) is null);

    /// <summary>
    /// A checkpoint disk is accepted. A new path needs a virtual disk extension, but the path that the drive
    /// already uses is accepted with any extension, because a virtual machine imported in place can have such a disk.
    /// </summary>
    /// <param name="path">The file path on the page.</param>
    /// <param name="currentPath">The path that the drive uses now.</param>
    /// <param name="valid">True when the values are correct.</param>
    [Theory]
    [InlineData(@"D:\VMs\w2k_6F1C.avhdx", null, true)]
    [InlineData(@"D:\VMs\w2k.avhd", null, true)]
    [InlineData(@"D:\VMs\Windows 2000 Professional", @"D:\VMs\Windows 2000 Professional", true)]
    [InlineData(@"D:\VMs\disk.img", @"d:\vms\DISK.img ", true)]
    [InlineData(@"D:\VMs\disk.img", @"D:\VMs\other.img", false)]
    [InlineData(@"D:\VMs\disk.img", null, false)]
    [InlineData(@"D:\VMs\disk", "", false)]
    public void TheCurrentPathAndCheckpointDisksAreAccepted(string path, string? currentPath, bool valid) =>
        Assert.Equal(valid, VirtualDiskRules.ValidateDisk(path, false, false, currentPath) is null);

    /// <summary>
    /// The .avhdx and .avhd extensions mark a checkpoint disk. Other extensions do not.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="expected">True for a checkpoint disk.</param>
    [Theory]
    [InlineData(@"D:\VMs\a_6F1C.avhdx", true)]
    [InlineData(@"D:\VMs\a.AVHD ", true)]
    [InlineData(@"D:\VMs\a.vhdx", false)]
    [InlineData(null, false)]
    public void CheckpointDisksAreFound(string? path, bool expected) =>
        Assert.Equal(expected, VirtualDiskRules.IsCheckpointDisk(path));
}
