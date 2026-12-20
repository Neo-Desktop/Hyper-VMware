using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for <see cref="GuestOsDetector"/> with the labels and the root folders of real installer discs.
/// </summary>
public class DetectionTests
{
    /// <summary>
    /// Checks the detection from the volume label and the root entries.
    /// </summary>
    /// <param name="label">The volume label.</param>
    /// <param name="root">The root entries, separated by commas.</param>
    /// <param name="expectedId">The expected profile identifier.</param>
    [Theory]
    [InlineData("Ubuntu-Server 24.04.1 LTS amd64", "boot,casper,EFI", "ubuntu")]
    [InlineData("Ubuntu 24.04.1 LTS amd64", "casper", "ubuntu")]
    [InlineData("Rocky-9-4-x86_64-dvd", "BaseOS,images,.treeinfo", "redhat")]
    [InlineData("RHEL-9-4-0-BaseOS-x86_64", "images", "redhat")]
    [InlineData("Fedora-S-dvd-x86_64-41", "images", "redhat")]
    [InlineData("AlmaLinux-9-5-x86_64-dvd", "", "redhat")]
    [InlineData("CentOS-Stream-9-BaseOS-x86_64", "", "redhat")]
    [InlineData("Fedora-WS-Live-41-1-4", "LiveOS,boot", "other-linux")]
    [InlineData("Debian 12.8.0 amd64 n", "isolinux,install.amd", "debian")]
    [InlineData("CCCOMA_X64FRE_EN-US_DV9", "README.TXT", "windows11")]
    [InlineData("SSS_X64FREV_EN-US_DV9", "README.TXT", "windows-server-2025")]
    [InlineData("archlinux-2024-12-01-x86_64", "arch,boot", "other-linux")]
    [InlineData("MYDISC", "", "other")]
    [InlineData("NTWKS40A", "I386,ALPHA,MIPS,PPC,DRVLIB,SUPPORT", "windows-nt4")]
    [InlineData("NTSRV40A", "I386,ALPHA,CLIENTS", "windows-nt4")]
    [InlineData("W2PFPP_EN", "I386,CDROM_NT.5,CDROM_IP.5,SETUP.EXE", "windows-2000")]
    [InlineData("WXPFPP_EN", "I386,WIN51,WIN51IP,SETUP.EXE", "windows-xp")]
    [InlineData("ARMEVOL_EN", "I386,WIN51,WIN51IS", "windows-xp")]
    [InlineData("WIN98 SE", "WIN98,TOOLS,SETUP.EXE", "windows-9x")]
    [InlineData("W95UPG", "WIN95,ADMIN", "windows-9x")]
    [InlineData("WINME", "WIN9X,ADD-ONS", "windows-9x")]
    public void DetectsByLabelAndRoot(string label, string root, string expectedId)
    {
        var volume = new IsoVolumeInfo(label, root.Split(',', StringSplitOptions.RemoveEmptyEntries));
        GuestOsDetection detection = GuestOsDetector.Detect(volume);
        Assert.Equal(expectedId, detection.Profile.Id);
        Assert.Equal(label.Length > 0 ? label : detection.Profile.DisplayName, detection.VersionText);
    }

    /// <summary>
    /// Checks that the image names of install.wim give the exact Windows version and the editions with their indexes.
    /// </summary>
    /// <param name="imageName">The name of the first image.</param>
    /// <param name="expectedId">The expected profile identifier.</param>
    [Theory]
    [InlineData("Windows 10 Pro", "windows10")]
    [InlineData("Windows 11 Pro", "windows11")]
    [InlineData("Windows Server 2019 SERVERSTANDARD", "windows-server-2019")]
    [InlineData("Windows Server 2022 SERVERDATACENTER", "windows-server-2022")]
    [InlineData("Windows Server 2025 SERVERSTANDARD", "windows-server-2025")]
    public void DetectsWindowsFromImages(string imageName, string expectedId)
    {
        var images = new[] { new WimImage(1, imageName, string.Empty), new WimImage(2, imageName + " N", "Display N") };
        var volume = new IsoVolumeInfo("CCCOMA_X64FRE_EN-US_DV9", new[] { "sources", "boot", "efi", "bootmgr" }, images);

        GuestOsDetection detection = GuestOsDetector.Detect(volume);

        Assert.Equal(expectedId, detection.Profile.Id);
        Assert.Equal(imageName, detection.VersionText);
        Assert.Equal(new[] { imageName, "Display N" }, detection.Editions.Select(e => e.Name));
        Assert.Equal(new int?[] { 1, 2 }, detection.Editions.Select(e => e.ImageIndex));
    }

    /// <summary>
    /// Checks that a Windows disc without a readable image list uses the generic editions of the profile.
    /// </summary>
    [Fact]
    public void WindowsWithoutImagesUsesProfileEditions()
    {
        GuestOsDetection detection = GuestOsDetector.Detect(new IsoVolumeInfo("CCCOMA_X64FRE_EN-US_DV9", Array.Empty<string>()));
        Assert.Same(GuestOsCatalog.Windows11.Editions, detection.Editions);
        Assert.All(detection.Editions, e => Assert.Matches("^([A-Z0-9]{5}-){4}[A-Z0-9]{5}$", e.GenericKey!));
    }

    /// <summary>
    /// Checks that each profile has a unique identifier and that the lookup ignores case.
    /// </summary>
    [Fact]
    public void CatalogIdentifiersAreUnique()
    {
        Assert.Equal(GuestOsCatalog.All.Count, GuestOsCatalog.All.Select(p => p.Id).Distinct().Count());
        Assert.Same(GuestOsCatalog.Ubuntu, GuestOsCatalog.Find("UBUNTU"));
        Assert.Null(GuestOsCatalog.Find("nothing"));
    }
}
