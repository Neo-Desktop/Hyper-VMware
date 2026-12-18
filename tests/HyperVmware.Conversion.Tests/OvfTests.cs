using System.Formats.Tar;
using TarEntry = HyperVmware.Conversion.Ovf.TarEntry;
using System.Security.Cryptography;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Ovf;
using HyperVmware.EasyInstall.GuestOs;
using DiskCreateType = DiscUtils.Vmdk.DiskCreateType;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// Tests for <see cref="OvfReader"/>, <see cref="OvaPackage"/>, <see cref="TarArchive"/> and <see cref="OvfManifest"/>.
/// </summary>
public sealed class OvfTests
{
    /// <summary>
    /// Makes an OVF 1.0 descriptor like the one of VMware ovftool: UEFI, 2 processors, 3 GiB memory, a SCSI disk,
    /// a SATA disk, a CD/DVD drive, a USB controller and two network adapters.
    /// </summary>
    /// <param name="disk1">The file name of the first disk.</param>
    /// <param name="disk2">The file name of the second disk.</param>
    /// <param name="compression">The compression attribute of the first disk file, or null.</param>
    /// <returns>The descriptor text.</returns>
    internal static string Descriptor(string disk1 = "app-disk1.vmdk", string disk2 = "app-disk2.vmdk", string? compression = null) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <Envelope vmw:buildId="build-1" xmlns="http://schemas.dmtf.org/ovf/envelope/1" xmlns:ovf="http://schemas.dmtf.org/ovf/envelope/1"
                  xmlns:rasd="http://schemas.dmtf.org/wbem/wscim/1/cim-schema/2/CIM_ResourceAllocationSettingData"
                  xmlns:vssd="http://schemas.dmtf.org/wbem/wscim/1/cim-schema/2/CIM_VirtualSystemSettingData"
                  xmlns:vmw="http://www.vmware.com/schema/ovf">
          <References>
            <File ovf:href="{disk1}" ovf:id="file1" ovf:size="1000"{(compression is null ? string.Empty : $" ovf:compression=\"{compression}\"")}/>
            <File ovf:href="{disk2}" ovf:id="file2" ovf:size="1000"/>
          </References>
          <DiskSection>
            <Info>Virtual disk information</Info>
            <Disk ovf:capacity="16" ovf:capacityAllocationUnits="byte * 2^20" ovf:diskId="vmdisk1" ovf:fileRef="file1" ovf:format="http://www.vmware.com/interfaces/specifications/vmdk.html#streamOptimized"/>
            <Disk ovf:capacity="2" ovf:capacityAllocationUnits="byte * 2^20" ovf:diskId="vmdisk2" ovf:fileRef="file2" ovf:format="http://www.vmware.com/interfaces/specifications/vmdk.html#streamOptimized"/>
          </DiskSection>
          <NetworkSection>
            <Info>The list of logical networks</Info>
            <Network ovf:name="VM Network"/>
            <Network ovf:name="Backup"/>
          </NetworkSection>
          <VirtualSystem ovf:id="app01">
            <Info>A virtual machine</Info>
            <Name>App 01</Name>
            <AnnotationSection><Info>Notes</Info><Annotation>The app server.</Annotation></AnnotationSection>
            <OperatingSystemSection ovf:id="94" vmw:osType="ubuntu64Guest"><Info>OS</Info><Description>Ubuntu Linux (64-bit)</Description></OperatingSystemSection>
            <VirtualHardwareSection>
              <Info>Virtual hardware requirements</Info>
              <System><vssd:ElementName>Virtual Hardware Family</vssd:ElementName><vssd:VirtualSystemType>vmx-19</vssd:VirtualSystemType></System>
              <Item><rasd:AllocationUnits>hertz * 10^6</rasd:AllocationUnits><rasd:ElementName>2 virtual CPU(s)</rasd:ElementName><rasd:InstanceID>1</rasd:InstanceID><rasd:ResourceType>3</rasd:ResourceType><rasd:VirtualQuantity>2</rasd:VirtualQuantity></Item>
              <Item><rasd:AllocationUnits>byte * 2^30</rasd:AllocationUnits><rasd:ElementName>3GB of memory</rasd:ElementName><rasd:InstanceID>2</rasd:InstanceID><rasd:ResourceType>4</rasd:ResourceType><rasd:VirtualQuantity>3</rasd:VirtualQuantity></Item>
              <Item><rasd:Address>0</rasd:Address><rasd:ElementName>SCSI controller 0</rasd:ElementName><rasd:InstanceID>3</rasd:InstanceID><rasd:ResourceSubType>VirtualSCSI</rasd:ResourceSubType><rasd:ResourceType>6</rasd:ResourceType></Item>
              <Item><rasd:Address>0</rasd:Address><rasd:ElementName>SATA controller 0</rasd:ElementName><rasd:InstanceID>4</rasd:InstanceID><rasd:ResourceSubType>vmware.sata.ahci</rasd:ResourceSubType><rasd:ResourceType>20</rasd:ResourceType></Item>
              <Item><rasd:AddressOnParent>0</rasd:AddressOnParent><rasd:ElementName>Hard disk 1</rasd:ElementName><rasd:HostResource>ovf:/disk/vmdisk1</rasd:HostResource><rasd:InstanceID>5</rasd:InstanceID><rasd:Parent>3</rasd:Parent><rasd:ResourceType>17</rasd:ResourceType></Item>
              <Item><rasd:AddressOnParent>2</rasd:AddressOnParent><rasd:ElementName>Hard disk 2</rasd:ElementName><rasd:HostResource>ovf:/disk/vmdisk2</rasd:HostResource><rasd:InstanceID>6</rasd:InstanceID><rasd:Parent>4</rasd:Parent><rasd:ResourceType>17</rasd:ResourceType></Item>
              <Item ovf:required="false"><rasd:AddressOnParent>1</rasd:AddressOnParent><rasd:AutomaticAllocation>false</rasd:AutomaticAllocation><rasd:ElementName>CD/DVD drive 1</rasd:ElementName><rasd:InstanceID>7</rasd:InstanceID><rasd:Parent>4</rasd:Parent><rasd:ResourceType>15</rasd:ResourceType></Item>
              <Item><rasd:AddressOnParent>7</rasd:AddressOnParent><rasd:AutomaticAllocation>true</rasd:AutomaticAllocation><rasd:Connection>VM Network</rasd:Connection><rasd:ElementName>Network adapter 1</rasd:ElementName><rasd:InstanceID>8</rasd:InstanceID><rasd:ResourceSubType>VmxNet3</rasd:ResourceSubType><rasd:ResourceType>10</rasd:ResourceType><rasd:Address>00:50:56:aa:bb:01</rasd:Address></Item>
              <Item><rasd:AddressOnParent>8</rasd:AddressOnParent><rasd:Connection>Backup</rasd:Connection><rasd:ElementName>Network adapter 2</rasd:ElementName><rasd:InstanceID>9</rasd:InstanceID><rasd:ResourceType>10</rasd:ResourceType></Item>
              <Item ovf:required="false"><rasd:ElementName>USB controller</rasd:ElementName><rasd:InstanceID>10</rasd:InstanceID><rasd:ResourceType>23</rasd:ResourceType></Item>
              <vmw:Config ovf:required="false" vmw:key="firmware" vmw:value="efi"/>
              <vmw:Config ovf:required="false" vmw:key="uefi.secureBoot.enabled" vmw:value="true"/>
            </VirtualHardwareSection>
          </VirtualSystem>
        </Envelope>
        """;

    /// <summary>
    /// The reader maps an OVF folder package: the hardware, the disks with their controllers and the adapters.
    /// </summary>
    [Fact]
    public void ReaderMapsDirectoryPackage()
    {
        using var host = new TestHost();
        WriteDirectoryPackage(host, @"D:\ovf\app.ovf");

        ForeignVm vm = ForeignVmReader.Load(@"D:\ovf\app.ovf", host);

        Assert.Equal("App 01", vm.Name);
        Assert.Equal(ForeignSourceKind.Ovf, vm.Kind);
        Assert.True(vm.Uefi);
        Assert.True(vm.SecureBoot);
        Assert.Equal(GuestOsFamily.Ubuntu, vm.GuestOsFamily);
        Assert.Equal(2, vm.Processors);
        Assert.Equal(3072, vm.MemoryMB);
        Assert.Equal("The app server.", vm.Notes);

        Assert.Equal(2, vm.Disks.Count);
        Assert.Equal((ForeignBus.Scsi, 0, 0, 16L << 20), (vm.Disks[0].Bus, vm.Disks[0].Controller, vm.Disks[0].Unit, vm.Disks[0].CapacityBytes));
        Assert.Equal((ForeignBus.Sata, 0, 2), (vm.Disks[1].Bus, vm.Disks[1].Controller, vm.Disks[1].Unit));

        Assert.Equal(new[] { "VM Network", "Backup" }, vm.NetworkNames);
        Assert.Equal("005056AABB01", vm.NetworkAdapters[0].MacAddress);
        Assert.Null(vm.NetworkAdapters[1].MacAddress);
        Assert.Contains(vm.Warnings, w => w.Contains("USB controller", StringComparison.Ordinal));
        Assert.Null(vm.Manifest);
    }

    /// <summary>
    /// The reader reads an OVA package in place, and checks the files against the manifest.
    /// </summary>
    [Fact]
    public void ReaderReadsOvaAndVerifiesManifest()
    {
        using var host = new TestHost();
        WriteOva(host, @"D:\ova\app.ova", withManifest: true);

        ForeignVm vm = ForeignVmReader.Load(@"D:\ova\app.ova", host);

        Assert.Equal(ForeignSourceKind.Ova, vm.Kind);
        Assert.Equal(2, vm.Disks.Count);
        Assert.Equal(16L << 20, vm.Disks[0].CapacityBytes);
        Assert.NotNull(vm.Manifest);
        Assert.Equal(3, vm.Manifest!.Manifest.Entries.Count);

        var reports = new List<double>();
        vm.Manifest.Verify(new SyncProgress<double>(reports.Add), CancellationToken.None);
        Assert.Equal(1.0, reports[^1], 3);
    }

    /// <summary>
    /// A changed file gives an error that names the file.
    /// </summary>
    [Fact]
    public void ManifestFindsDamagedFile()
    {
        using var host = new TestHost();
        WriteDirectoryPackage(host, @"D:\ovf\app.ovf");
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(host.ToLocal(@"D:\ovf\app-disk1.vmdk")))).ToLowerInvariant();
        host.WriteText(@"D:\ovf\app.mf", $"SHA256(app-disk1.vmdk)= {hash}\nSHA1(app.ovf)= 0000000000000000000000000000000000000000\n");

        ForeignVm vm = ForeignVmReader.Load(@"D:\ovf\app.ovf", host);

        var error = Assert.Throws<ConversionException>(() => vm.Manifest!.Verify(null, CancellationToken.None));
        Assert.Contains("app.ovf", error.Message);
    }

    /// <summary>
    /// The manifest parser reads SHA1, SHA256 and SHA512 lines and ignores other lines.
    /// </summary>
    [Fact]
    public void ManifestParsesAlgorithms()
    {
        OvfManifest manifest = OvfManifest.Parse("SHA1(a.ovf)= AB\r\nSHA256(b c.vmdk)=cd\nSHA512(d)= ef\nnot a line\n");

        Assert.Equal(new[] { "a.ovf", "b c.vmdk", "d" }, manifest.Entries.Select(e => e.FileName));
        Assert.Equal(HashAlgorithmName.SHA512, manifest.Entries[2].Algorithm);
        Assert.Equal("ab", manifest.Entries[0].Hash);
        Assert.Throws<ConversionException>(() => OvfManifest.Parse("SHA3(a)= 00"));
    }

    /// <summary>
    /// A compressed disk and a file name outside the package give errors.
    /// </summary>
    /// <param name="disk1">The first disk file name.</param>
    /// <param name="compression">The compression attribute.</param>
    /// <param name="message">A part of the expected message.</param>
    [Theory]
    [InlineData("app-disk1.vmdk", "gzip", "compressed")]
    [InlineData("../secret.vmdk", null, "outside the package")]
    [InlineData(@"C:\secret.vmdk", null, "outside the package")]
    public void ReaderRejectsUnsupportedFiles(string disk1, string? compression, string message)
    {
        using var host = new TestHost();
        WriteDirectoryPackage(host, @"D:\ovf\app.ovf");
        host.WriteText(@"D:\ovf\app.ovf", Descriptor(disk1: disk1, compression: compression));

        Assert.Contains(message, Assert.Throws<ConversionException>(() => ForeignVmReader.Load(@"D:\ovf\app.ovf", host)).Message);
    }

    /// <summary>
    /// The tar reader reads ustar, GNU long names and pax names.
    /// </summary>
    /// <param name="format">The tar format.</param>
    [Theory]
    [InlineData(TarEntryFormat.Ustar)]
    [InlineData(TarEntryFormat.Gnu)]
    [InlineData(TarEntryFormat.Pax)]
    public void TarReaderReadsFormats(TarEntryFormat format)
    {
        string longName = "folder/" + new string('n', 120) + ".vmdk";
        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, format, leaveOpen: true))
        {
            AddEntry(writer, format, "a.ovf", new byte[] { 1, 2, 3 });
            AddEntry(writer, format, format == TarEntryFormat.Ustar ? "folder/short.vmdk" : longName, new byte[700]);
        }

        IReadOnlyList<TarEntry> entries = TarArchive.ReadEntries(archive);

        Assert.Equal(2, entries.Count);
        Assert.Equal("a.ovf", entries[0].Name);
        Assert.Equal(3, entries[0].Size);
        Assert.Equal(format == TarEntryFormat.Ustar ? "folder/short.vmdk" : longName, entries[1].Name);
        Assert.Equal(700, entries[1].Size);
        archive.Position = entries[0].Offset;
        Assert.Equal(1, archive.ReadByte());
    }

    /// <summary>
    /// A file that is not a tar archive gives an error.
    /// </summary>
    [Fact]
    public void TarReaderRejectsOtherFiles()
    {
        using var data = new MemoryStream(Enumerable.Repeat((byte)'x', 1024).ToArray());
        Assert.Throws<InvalidDataException>(() => TarArchive.ReadEntries(data));
    }

    /// <summary>
    /// Large GNU sizes use base-256 numbers.
    /// </summary>
    [Fact]
    public void TarReaderReadsBase256Numbers()
    {
        byte[] field = new byte[12];
        field[0] = 0x80;
        field[7] = 0x02; // 2 << 32 = 8 GiB.
        Assert.Equal(2L << 32, TarArchive.ReadNumber(field));
        Assert.Equal(511, TarArchive.ReadNumber("00000000777\0"u8));
    }

    /// <summary>
    /// The allocation units of OVF become byte counts.
    /// </summary>
    /// <param name="units">The units text.</param>
    /// <param name="bytes">The expected bytes.</param>
    [Theory]
    [InlineData("byte * 2^20", 1L << 20)]
    [InlineData("byte * 2^30", 1L << 30)]
    [InlineData("byte", 1L)]
    [InlineData("MegaBytes", 1L << 20)]
    [InlineData("byte * 1024", 1024L)]
    [InlineData(null, 7L)]
    [InlineData("something", 7L)]
    public void ParseUnits(string? units, long bytes) => Assert.Equal(bytes, OvfReader.ParseUnits(units, 7));

    /// <summary>
    /// Writes an OVF folder package with two stream-optimized disks.
    /// </summary>
    /// <param name="host">The test host.</param>
    /// <param name="ovfPath">The host path of the .ovf file.</param>
    internal static void WriteDirectoryPackage(TestHost host, string ovfPath)
    {
        string folder = ovfPath[..ovfPath.LastIndexOf('\\')];
        host.WriteText(ovfPath, Descriptor());
        File.Copy(Fixtures.StreamOptimized, host.ToLocal(folder + @"\app-disk1.vmdk"));
        host.MakeVmdk(folder + @"\app-disk2.vmdk", 2L << 20, DiskCreateType.MonolithicSparse);
    }

    /// <summary>
    /// Writes an OVA package: the descriptor, two disks and, as an option, a SHA256 manifest.
    /// </summary>
    /// <param name="host">The test host.</param>
    /// <param name="ovaPath">The host path of the .ova file.</param>
    /// <param name="withManifest">True to add a manifest.</param>
    internal static void WriteOva(TestHost host, string ovaPath, bool withManifest)
    {
        using var staging = new TestHost();
        WriteDirectoryPackage(staging, @"D:\s\app.ovf");
        string[] names = { "app.ovf", "app-disk1.vmdk", "app-disk2.vmdk" };
        string local = host.ToLocal(ovaPath);
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        using FileStream output = File.Create(local);
        using var writer = new TarWriter(output, TarEntryFormat.Ustar);
        foreach (string name in names)
        {
            writer.WriteEntry(staging.ToLocal(@"D:\s\" + name), name);
        }

        if (withManifest)
        {
            string manifest = string.Concat(names.Select(n =>
                $"SHA256({n})= {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(staging.ToLocal(@"D:\s\" + n)))).ToLowerInvariant()}\n"));
            AddEntry(writer, TarEntryFormat.Ustar, "app.mf", System.Text.Encoding.ASCII.GetBytes(manifest));
        }
    }

    /// <summary>
    /// Adds a file entry with data to a tar archive.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="format">The tar format.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="data">The data.</param>
    private static void AddEntry(TarWriter writer, TarEntryFormat format, string name, byte[] data)
    {
        System.Formats.Tar.TarEntry entry = format switch
        {
            TarEntryFormat.Gnu => new GnuTarEntry(TarEntryType.RegularFile, name),
            TarEntryFormat.Pax => new PaxTarEntry(TarEntryType.RegularFile, name),
            _ => new UstarTarEntry(TarEntryType.RegularFile, name),
        };
        entry.DataStream = new MemoryStream(data);
        writer.WriteEntry(entry);
    }
}
