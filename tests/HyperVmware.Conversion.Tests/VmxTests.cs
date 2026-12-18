using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Vmware;
using HyperVmware.EasyInstall.GuestOs;
using DiskCreateType = DiscUtils.Vmdk.DiskCreateType;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// Tests for <see cref="VmxDocument"/>, <see cref="VmxReader"/>, <see cref="VmdkReader"/> and <see cref="VmwareGuestOs"/>.
/// </summary>
public sealed class VmxTests
{
    /// <summary>A Workstation configuration with UEFI, two disks, a CD/DVD drive, two adapters and devices that are not copied.</summary>
    private const string WorkstationVmx = """
        .encoding = "UTF-8"
        config.version = "8"
        virtualHW.version = "21"
        displayName = "Web |22Prod|22 01"
        firmware = "efi"
        uefi.secureBoot.enabled = "TRUE"
        guestOS = "windows2019srv-64"
        memsize = "4096"
        numvcpus = "4"
        annotation = "Line 1|0ALine 2"
        scsi0.present = "TRUE"
        scsi0.virtualDev = "lsisas1068"
        scsi0:0.present = "TRUE"
        scsi0:0.fileName = "Web01.vmdk"
        sata0.present = "TRUE"
        sata0:1.present = "TRUE"
        sata0:1.fileName = "data\Web01-data.vmdk"
        sata0:0.present = "TRUE"
        sata0:0.deviceType = "cdrom-image"
        sata0:0.fileName = "C:\ISO\server.iso"
        ethernet0.present = "TRUE"
        ethernet0.connectionType = "nat"
        ethernet0.addressType = "generated"
        ethernet0.generatedAddress = "00:0c:29:aa:bb:cc"
        ethernet1.present = "TRUE"
        ethernet1.networkName = "VM Network"
        ethernet1.addressType = "static"
        ethernet1.address = "00:50:56:01:02:03"
        ethernet2.present = "FALSE"
        usb.present = "TRUE"
        sound.present = "TRUE"
        vhv.enable = "TRUE"
        bios.hddOrder = "sata0:1"
        # A comment line.
        """;

    /// <summary>
    /// The parser reads quoted values, VMware escapes, comments, Booleans and duplicate keys.
    /// </summary>
    [Fact]
    public void ParseReadsValuesAndEscapes()
    {
        VmxDocument vmx = VmxDocument.Parse("a = \"1\"\n# x = \"2\"\nB = \"TRUE\"\na = \"3\"\nname = \"x|7Cy|22\"\nbad line\n");

        Assert.Equal("3", vmx.Get("A"));
        Assert.Null(vmx.Get("x"));
        Assert.True(vmx.GetBool("b"));
        Assert.Equal("x|y\"", vmx.Get("name"));
        Assert.Equal(7, vmx.GetLong("missing", 7));
    }

    /// <summary>
    /// A file with a different encoding is read as Latin-1.
    /// </summary>
    [Fact]
    public void ParseUsesLatin1ForOtherEncodings()
    {
        byte[] data = System.Text.Encoding.Latin1.GetBytes(".encoding = \"windows-1252\"\ndisplayName = \"Caf\u00e9\"\n");
        Assert.Equal("Caf\u00e9", VmxDocument.Parse(data).Get("displayName"));
    }

    /// <summary>
    /// The reader maps the firmware, the guest, the memory, the processors, the disks, the adapters and the boot disk.
    /// </summary>
    [Fact]
    public void ReaderMapsHardware()
    {
        using var host = new TestHost();
        host.WriteText(@"D:\VMware\Web01\Web01.vmx", WorkstationVmx);
        host.MakeVmdk(@"D:\VMware\Web01\Web01.vmdk", 64L << 20, DiskCreateType.MonolithicSparse);
        host.MakeVmdk(@"D:\VMware\Web01\data\Web01-data.vmdk", 32L << 20, DiskCreateType.TwoGbMaxExtentSparse);

        ForeignVm vm = ForeignVmReader.Load(@"D:\VMware\Web01\Web01.vmx", host);

        Assert.Equal("Web Prod 01", vm.Name);
        Assert.Equal(ForeignSourceKind.Vmx, vm.Kind);
        Assert.True(vm.Uefi);
        Assert.Equal(2, vm.Generation);
        Assert.True(vm.SecureBoot);
        Assert.Equal(GuestOsFamily.Windows, vm.GuestOsFamily);
        Assert.Equal(4096, vm.MemoryMB);
        Assert.Equal(4, vm.Processors);
        Assert.Equal("Line 1\nLine 2", vm.Notes);

        Assert.Equal(2, vm.Disks.Count);
        ForeignDisk system = vm.Disks.Single(d => d.Label == "scsi0:0");
        Assert.Equal(ForeignBus.Scsi, system.Bus);
        Assert.Equal(64L << 20, system.CapacityBytes);
        ForeignDisk data = vm.Disks.Single(d => d.Label == "sata0:1");
        Assert.Equal(ForeignBus.Sata, data.Bus);
        Assert.Equal(1, data.Unit);

        // bios.hddOrder makes the SATA disk the boot disk.
        Assert.Equal("sata0:1", vm.DisksInBootOrder()[0].Label);

        Assert.Equal(2, vm.NetworkAdapters.Count);
        Assert.Equal(new ForeignNetworkAdapter("ethernet0", "NAT", "000C29AABBCC"), vm.NetworkAdapters[0]);
        Assert.Equal(new ForeignNetworkAdapter("ethernet1", "VM Network", "005056010203"), vm.NetworkAdapters[1]);

        Assert.Contains(vm.Warnings, w => w.Contains("server.iso", StringComparison.Ordinal));
        Assert.Contains(vm.Warnings, w => w.Contains("USB controller, sound card", StringComparison.Ordinal));
        Assert.Contains(vm.Warnings, w => w.Contains("ExposeVirtualizationExtensions", StringComparison.Ordinal));
    }

    /// <summary>
    /// Without bios.hddOrder, the boot disk is the first disk in the order IDE, SATA, SCSI, NVMe.
    /// </summary>
    [Fact]
    public void BootOrderFollowsBusOrder()
    {
        using var host = new TestHost();
        host.WriteText(@"D:\v\a.vmx", "nvme0.present = \"TRUE\"\nnvme0:0.fileName = \"n.vmdk\"\nscsi0.present = \"TRUE\"\nscsi0:1.fileName = \"s1.vmdk\"\nscsi0:0.fileName = \"s0.vmdk\"\n");
        foreach (string name in new[] { "n", "s1", "s0" })
        {
            host.MakeVmdk($@"D:\v\{name}.vmdk", 1L << 20, DiskCreateType.MonolithicSparse);
        }

        ForeignVm vm = ForeignVmReader.Load(@"D:\v\a.vmx", host);

        Assert.Equal(new[] { "scsi0:0", "scsi0:1", "nvme0:0" }, vm.DisksInBootOrder().Select(d => d.Label));
        Assert.Equal("a", vm.Name);
        Assert.False(vm.Uefi);
        Assert.Equal(1, vm.Generation);
    }

    /// <summary>
    /// An ESXi disk path is changed to the file name in the folder of the .vmx file, with a warning.
    /// A snapshot disk gives a warning.
    /// </summary>
    [Fact]
    public void EsxiPathAndSnapshotGiveWarnings()
    {
        using var host = new TestHost();
        host.WriteText(@"D:\esx\db.vmx", "scsi0.present = \"TRUE\"\nscsi0:0.present = \"TRUE\"\nscsi0:0.fileName = \"/vmfs/volumes/ds1/db/db-000001.vmdk\"\n");
        host.MakeVmdk(@"D:\esx\db-000001.vmdk", 1L << 20, DiskCreateType.MonolithicSparse);

        ForeignVm vm = ForeignVmReader.Load(@"D:\esx\db.vmx", host);

        Assert.Single(vm.Disks);
        Assert.Contains(vm.Warnings, w => w.Contains("ESXi path", StringComparison.Ordinal));
        Assert.Contains(vm.Warnings, w => w.Contains("snapshots", StringComparison.Ordinal));
    }

    /// <summary>
    /// An encrypted virtual machine and a missing disk give clear errors.
    /// </summary>
    [Fact]
    public void EncryptedOrMissingDiskFails()
    {
        using var host = new TestHost();
        host.WriteText(@"D:\v\enc.vmx", "encryption.keySafe = \"vmware:key/list/...\"\n");
        host.WriteText(@"D:\v\miss.vmx", "scsi0:0.fileName = \"gone.vmdk\"\n");

        Assert.Contains("encrypted", Assert.Throws<ConversionException>(() => ForeignVmReader.Load(@"D:\v\enc.vmx", host)).Message);
        Assert.Contains("gone.vmdk", Assert.Throws<ConversionException>(() => ForeignVmReader.Load(@"D:\v\miss.vmx", host)).Message);
    }

    /// <summary>
    /// The loader rejects relative paths, missing files and unknown extensions.
    /// </summary>
    [Fact]
    public void LoadChecksThePath()
    {
        using var host = new TestHost();
        host.WriteText(@"D:\v\a.txt", "x");

        Assert.Throws<ConversionException>(() => ForeignVmReader.Load("a.vmx", host));
        Assert.Contains("not on the host", Assert.Throws<ConversionException>(() => ForeignVmReader.Load(@"D:\v\none.vmx", host)).Message);
        Assert.Throws<ConversionException>(() => ForeignVmReader.Load(@"D:\v\a.txt", host));
        Assert.True(ForeignVmReader.IsSupported(@"D:\x\Y.OVA"));
        Assert.False(ForeignVmReader.IsSupported(@"D:\x\y.vhdx"));
    }

    /// <summary>
    /// A disk without a configuration becomes a generation 1 virtual machine with default hardware. The adapter type of the
    /// descriptor sets the bus.
    /// </summary>
    [Fact]
    public void VmdkReaderUsesDefaults()
    {
        using var host = new TestHost();
        host.MakeVmdk(@"D:\d\legacy.vmdk", 8L << 20, DiskCreateType.MonolithicSparse, adapter: DiscUtils.Vmdk.DiskAdapterType.Ide);

        ForeignVm vm = ForeignVmReader.Load(@"D:\d\legacy.vmdk", host);

        Assert.Equal("legacy", vm.Name);
        Assert.Equal(ForeignSourceKind.Vmdk, vm.Kind);
        Assert.Equal(1, vm.Generation);
        Assert.Equal(ForeignBus.Ide, Assert.Single(vm.Disks).Bus);
        Assert.Equal(VmdkReader.DefaultMemoryMB, vm.MemoryMB);
        Assert.Single(vm.NetworkAdapters);
    }

    /// <summary>
    /// The data file of a flat disk is not accepted, because the descriptor file is necessary.
    /// </summary>
    [Fact]
    public void VmdkReaderRejectsExtentFile()
    {
        using var host = new TestHost();
        host.MakeVmdk(@"D:\d\flat.vmdk", 1L << 20, DiskCreateType.MonolithicFlat);

        Assert.Contains("descriptor", Assert.Throws<ConversionException>(() => ForeignVmReader.Load(@"D:\d\flat-flat.vmdk", host)).Message);
    }

    /// <summary>
    /// The guest identifiers of VMX and OVF files map to the groups.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="family">The expected group.</param>
    [Theory]
    [InlineData("windows2019srv-64", GuestOsFamily.Windows)]
    [InlineData("windows9_64Guest", GuestOsFamily.Windows)]
    [InlineData("ubuntu-64", GuestOsFamily.Ubuntu)]
    [InlineData("rhel9_64Guest", GuestOsFamily.RedHat)]
    [InlineData("debian12-64", GuestOsFamily.Debian)]
    [InlineData("other5xlinux-64", GuestOsFamily.OtherLinux)]
    [InlineData("sles15-64", GuestOsFamily.OtherLinux)]
    [InlineData("freebsd13-64", GuestOsFamily.Other)]
    [InlineData("", GuestOsFamily.Other)]
    public void GuestOsMapsToFamily(string id, GuestOsFamily family) => Assert.Equal(family, VmwareGuestOs.Family(id));

    /// <summary>
    /// Names get the characters that Windows does not accept in folder names removed.
    /// </summary>
    [Fact]
    public void CleanNameRemovesInvalidCharacters()
    {
        Assert.Equal("ab c", ForeignVmReader.CleanName("a/b: c.", "x"));
        Assert.Equal("x", ForeignVmReader.CleanName("  \"?\" ", "x"));
        Assert.Equal(100, ForeignVmReader.CleanName(new string('n', 150), "x").Length);
    }
}
