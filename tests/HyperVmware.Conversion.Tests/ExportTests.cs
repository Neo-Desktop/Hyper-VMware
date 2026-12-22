using System.Xml.Linq;
using DiscUtils.Streams;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Export;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Ovf;
using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// Tests for the OVF export: <see cref="OvfExporter"/>, <see cref="OvfDescriptor"/>, <see cref="StreamOptimizedVmdkWriter"/>
/// and <see cref="HyperVDiskSource"/>. The import reader of the library reads the packages again.
/// </summary>
public sealed class ExportTests
{
    /// <summary>The size of the first test disk. It needs two grain tables.</summary>
    private const long Capacity = 40L << 20;

    /// <summary>
    /// The data of the first test disk: at the start, across a grain limit, in the second grain table and at the end.
    /// </summary>
    private static readonly (long Offset, byte[] Data)[] Writes =
    {
        (0, TestHost.Pattern(4096, 1)),
        (StreamOptimizedVmdkWriter.GrainSize - 1024, TestHost.Pattern(2048, 2)),
        (33L << 20, TestHost.Pattern(200_000, 3)),
        (Capacity - 512, TestHost.Pattern(512, 4)),
    };

    /// <summary>
    /// A package that the export writes gives the same hardware and disk data when the import reads it. The manifest is correct.
    /// </summary>
    /// <param name="target">The target path.</param>
    /// <param name="kind">The expected format.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Theory]
    [InlineData(@"D:\out\Web Server.ova", ForeignSourceKind.Ova)]
    [InlineData(@"D:\out\Web Server.ovf", ForeignSourceKind.Ovf)]
    public async Task ExportedPackageReadsBack(string target, ForeignSourceKind kind)
    {
        using var host = new TestHost();
        OvfExportPlan plan = new(await MachineAsync(host), target, VmwareGuestType.Suggest("Ubuntu", GuestOsFamily.Other));
        var reports = new List<ConversionProgress>();

        await new OvfExporter(host).ExportAsync(plan, new SyncProgress<ConversionProgress>(reports.Add), TestContext.Current.CancellationToken);
        ForeignVm vm = ForeignVmReader.Load(target, host);

        Assert.Equal(kind, vm.Kind);
        Assert.Equal("Web & Server", vm.Name); // The reader removes the characters that a folder name cannot have.
        Assert.Equal("Line 1\nLine 2", vm.Notes.ReplaceLineEndings("\n"));
        Assert.True(vm.Uefi);
        Assert.True(vm.SecureBoot);
        Assert.Equal(GuestOsFamily.Ubuntu, vm.GuestOsFamily);
        Assert.Equal((2052, 6), (vm.MemoryMB, vm.Processors));
        Assert.Equal(new[] { "LAN", "VM Network" }, vm.NetworkNames);
        Assert.Contains(vm.Warnings, w => w.Contains("Nested", StringComparison.Ordinal));
        Assert.Equal(
            new[] { (ForeignBus.Sata, 0, 0, Capacity), (ForeignBus.Sata, 0, 2, 8L << 20) },
            vm.Disks.Select(d => (d.Bus, d.Controller, d.Unit, d.CapacityBytes)));
        vm.Manifest!.Verify(null, CancellationToken.None);
        Assert.Equal(3, vm.Manifest.Manifest.Entries.Count);

        using DiskImage first = vm.Disks[0].Source.Open();
        Assert.Equal(Expected(Capacity, Writes), TestHost.ReadAll(first.Content));
        using DiskImage second = vm.Disks[1].Source.Open();
        Assert.All(TestHost.ReadAll(second.Content), b => Assert.Equal(0, b));

        Assert.All(plan.TargetFiles, f => Assert.True(host.FileExists(f)));
        Assert.Equal(reports.Select(r => r.Percent).Order(), reports.Select(r => r.Percent));
        Assert.Equal(99, reports[^1].Percent);
    }

    /// <summary>
    /// A disk with snapshots gives its current state: the child data over the parent data.
    /// </summary>
    /// <param name="vhdx">True for the VHDX format. False for VHD.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SnapshotChainGivesCurrentState(bool vhdx)
    {
        using var host = new TestHost();
        string child = MakeChain(host, vhdx);

        using DiskImage disk = new HyperVDiskSource(child, host.ToLocal).Open();

        byte[] expected = Expected(disk.Capacity, (0, TestHost.Pattern(4096, 1)), (1024, TestHost.Pattern(512, 9)));
        Assert.Equal(expected, TestHost.ReadAll(disk.Content));
    }

    /// <summary>
    /// A parent that is not the disk of the snapshot, and a missing parent, give errors. The export does not write wrong data.
    /// </summary>
    /// <param name="vhdx">True for the VHDX format. False for VHD.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WrongOrMissingParentGivesError(bool vhdx)
    {
        using var host = new TestHost();
        string child = MakeChain(host, vhdx);
        string parent = vhdx ? @"D:\vm\base.vhdx" : @"D:\vm\base.vhd";

        host.Delete(parent);
        Assert.Contains("is not on the host", Assert.Throws<ConversionException>(() => new HyperVDiskSource(child, host.ToLocal).Open()).Message);

        MakeDisk(host, parent, 8L << 20);
        Assert.Contains("changed after the snapshot", Assert.Throws<ConversionException>(() => new HyperVDiskSource(child, host.ToLocal).Open()).Message);
    }

    /// <summary>
    /// A target that exists gives an error, and the export does not change it.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task ExistingFileIsNotReplaced()
    {
        using var host = new TestHost();
        host.WriteText(@"D:\out\web-disk2.vmdk", "keep");
        OvfExportPlan plan = new(await MachineAsync(host), @"D:\out\web.ovf", VmwareGuestType.Other64);

        var error = await Assert.ThrowsAsync<ConversionException>(() => new OvfExporter(host).ExportAsync(plan, null, TestContext.Current.CancellationToken));

        Assert.Contains("already on the host", error.Message);
        Assert.Equal("keep", File.ReadAllText(host.ToLocal(@"D:\out\web-disk2.vmdk")));
        Assert.False(host.FileExists(@"D:\out\web-disk1.vmdk"));
    }

    /// <summary>
    /// When a disk fails or the user stops the export, no file of the package stays.
    /// </summary>
    /// <param name="target">The target path.</param>
    /// <param name="stop">True to stop the export. False to use a missing disk.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Theory]
    [InlineData(@"D:\out\web.ova", false)]
    [InlineData(@"D:\out\web.ovf", false)]
    [InlineData(@"D:\out\web.ova", true)]
    [InlineData(@"D:\out\web.ovf", true)]
    public async Task FailedExportDeletesFiles(string target, bool stop)
    {
        using var host = new TestHost();
        ExportMachine machine = await MachineAsync(host);
        using var cancellation = new CancellationTokenSource();
        if (!stop)
        {
            host.Delete(@"D:\vm\data.vhd");
        }

        // The second disk starts at a report above 0 %, when the first disk is complete.
        var progress = new SyncProgress<ConversionProgress>(p =>
        {
            if (stop && p.Step.Contains("disk 2", StringComparison.Ordinal))
            {
                cancellation.Cancel();
            }
        });
        Task export = new OvfExporter(host).ExportAsync(new OvfExportPlan(machine, target, VmwareGuestType.Other64), progress, cancellation.Token);

        if (stop)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => export);
        }
        else
        {
            await Assert.ThrowsAsync<ConversionException>(() => export);
        }

        Assert.Empty(Directory.GetFiles(host.ToLocal(@"D:\out")));
    }

    /// <summary>
    /// The disk sizes of VHD files can end in the middle of a grain. The VMDK disk gets full grains, with zeros at the end.
    /// </summary>
    [Fact]
    public void PartialGrainIsFilledWithZeros()
    {
        byte[] data = TestHost.Pattern(StreamOptimizedVmdkWriter.GrainSize + 512, 5);
        using var source = new DiskImage(SparseStream.FromStream(new MemoryStream(data), Ownership.Dispose), data.Length);
        using var target = new MemoryStream();

        DiskConversionResult result = new StreamOptimizedVmdkWriter().Convert(source, "a.vmdk", target, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(target.Length, result.WrittenBytes);
        using DiskImage disk = new VmdkStreamSource("a.vmdk", () => new MemoryStream(target.ToArray())).Open();
        Assert.Equal(2 * StreamOptimizedVmdkWriter.GrainSize, disk.Capacity);
        Assert.Equal(Expected(disk.Capacity, (0, data)), TestHost.ReadAll(disk.Content));
    }

    /// <summary>
    /// The descriptor of a BIOS virtual machine has IDE drives at their places, an optional CD/DVD drive,
    /// and the network adapter of the guest type.
    /// </summary>
    [Fact]
    public void DescriptorOfBiosMachine()
    {
        var layout = new VmwareDriveLayout();
        DriveSlot boot = layout.Place(true, 0, 0);
        DriveSlot dvd = layout.Place(true, 1, 0);
        var machine = new ExportMachine
        {
            Name = "XP\u0001",
            Disks = new[] { new ForeignDisk("IDE 0:0", new HyperVDiskSource(@"D:\a.vhd", p => p), 1000, boot.Bus, boot.Controller, boot.Unit) },
            OpticalDrives = new[] { dvd },
            NetworkAdapters = new[] { new ExportNetworkAdapter("LAN", false) },
        };
        VmwareGuestType guest = VmwareGuestType.Suggest("Old Windows XP", GuestOsFamily.Other);

        byte[] xml = OvfDescriptor.Create(new OvfExportPlan(machine, @"D:\out\xp.ovf", guest), new[] { new ExportedDisk(10, 20) });
        XElement root = XDocument.Load(new MemoryStream(xml)).Root!;

        XElement[] items = root.Descendants().Where(e => e.Name.LocalName == "Item").ToArray();
        Assert.Equal(new[] { "3", "4", "5", "5", "17", "15", "10" }, items.Select(i => Value(i, "ResourceType")));
        Assert.Equal((Value(items[2], "InstanceID"), Value(items[3], "InstanceID")), (Value(items[4], "Parent"), Value(items[5], "Parent")));
        Assert.Equal(("PCNet32", "false"), (Value(items[6], "ResourceSubType"), Value(items[6], "AutomaticAllocation")));
        Assert.All(items, i => Assert.Equal(
            i.Elements().Where(e => e.Name.LocalName != "CoresPerSocket").Select(e => e.Name.LocalName).Order(StringComparer.Ordinal),
            i.Elements().Where(e => e.Name.LocalName != "CoresPerSocket").Select(e => e.Name.LocalName)));
        Assert.Equal("XP", Value(root.Elements().Last(), "Name"));
        Assert.Contains("bios", root.ToString());
        Assert.DoesNotContain("efiSecureBootEnabled", root.ToString());
    }

    /// <summary>
    /// SCSI drives go to SATA controllers with 30 places each. More than 120 drives give an error.
    /// </summary>
    [Fact]
    public void ScsiDrivesFillSataControllers()
    {
        var layout = new VmwareDriveLayout();
        DriveSlot[] slots = Enumerable.Range(0, 120).Select(i => layout.Place(false, i / 64, i % 64)).ToArray();

        Assert.Equal(new DriveSlot(ForeignBus.Sata, 0, 29), slots[29]);
        Assert.Equal(new DriveSlot(ForeignBus.Sata, 1, 0), slots[30]);
        Assert.Equal(120, slots.Distinct().Count());
        Assert.Throws<ConversionException>(() => layout.Place(false, 1, 60));
    }

    /// <summary>
    /// All processors are in one socket when possible.
    /// </summary>
    /// <param name="processors">The number of processors.</param>
    /// <param name="cores">The expected cores in each socket.</param>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(6, 6)]
    [InlineData(64, 64)]
    [InlineData(96, 48)]
    [InlineData(240, 60)]
    public void CoresPerSocket(int processors, int cores) => Assert.Equal(cores, OvfDescriptor.CoresPerSocket(processors));

    /// <summary>
    /// The name of the virtual machine suggests the guest type. Without a known name, the Secure Boot group decides.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="family">The Secure Boot group.</param>
    /// <param name="expected">The expected VMware identifier.</param>
    [Theory]
    [InlineData("Web Server 2022", GuestOsFamily.Other, "windows2019srvNext_64Guest")]
    [InlineData("Windows Server 2008 R2", GuestOsFamily.Other, "windows7Server64Guest")]
    [InlineData("dev-win11", GuestOsFamily.Windows, "windows11_64Guest")]
    [InlineData("Ubuntu 24.04", GuestOsFamily.OtherLinux, "ubuntu64Guest")]
    [InlineData("MS-DOS 6.22", GuestOsFamily.Other, "dosGuest")]
    [InlineData("Payroll", GuestOsFamily.Windows, "windows9_64Guest")]
    [InlineData("Payroll", GuestOsFamily.OtherLinux, "otherLinux64Guest")]
    [InlineData("Payroll", GuestOsFamily.Other, "otherGuest64")]
    public void GuestTypeSuggestion(string name, GuestOsFamily family, string expected) =>
        Assert.Equal(expected, VmwareGuestType.Suggest(name, family).Id);

    /// <summary>
    /// The package file names have only characters that are correct in a URI and a tar header.
    /// </summary>
    /// <param name="target">The target path.</param>
    /// <param name="descriptor">The expected descriptor name.</param>
    /// <param name="disk">The expected disk name.</param>
    [Theory]
    [InlineData(@"D:\x\Web Server.ovf", "Web Server.ovf", "Web-Server-disk1.vmdk")]
    [InlineData(@"D:\x\Web Server.ova", "Web-Server.ovf", "Web-Server-disk1.vmdk")]
    [InlineData(@"D:\x\Büro.v2.OVA", "B-ro.v2.ovf", "B-ro.v2-disk1.vmdk")]
    [InlineData(@"D:\x\サーバー.ova", "vm.ovf", "vm-disk1.vmdk")]
    public void PackageNames(string target, string descriptor, string disk)
    {
        var machine = new ExportMachine
        {
            Name = "a",
            Disks = new[] { new ForeignDisk("0", new HyperVDiskSource(@"D:\a.vhdx", p => p), 1, ForeignBus.Sata, 0, 0) },
        };
        OvfExportPlan plan = new(machine, target, VmwareGuestType.Other64);

        plan.Validate();
        Assert.Equal((descriptor, disk), (plan.DescriptorName, plan.DiskNames[0]));
    }

    /// <summary>
    /// A path that is not correct gives an error.
    /// </summary>
    /// <param name="target">The target path.</param>
    [Theory]
    [InlineData("web.ova")]
    [InlineData(@"D:\x\web.zip")]
    [InlineData(@"D:\x\we|b.ova")]
    [InlineData(@"D:\x\.ova")]
    public void WrongTargetGivesError(string target) =>
        Assert.Throws<ConversionException>(() => new OvfExportPlan(new ExportMachine { Name = "a" }, target, VmwareGuestType.Other64).Validate());

    /// <summary>
    /// The tar reader reads the headers of the writer, also for files of 8 GiB and more.
    /// </summary>
    /// <param name="size">The file size.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData((8L << 30) - 1)]
    [InlineData(8L << 30)]
    [InlineData(3L << 40)]
    public void TarHeaderReadsBack(long size)
    {
        byte[] header = TarArchive.CreateHeader("a-disk1.vmdk", size, DateTimeOffset.UnixEpoch);

        // A file stream can go to a position after its end, as the reader does here. A memory stream cannot.
        using var host = new TestHost();
        using Stream archive = host.CreateNew(@"D:\a.ova");
        archive.Write(header);
        TarEntry entry = Assert.Single(TarArchive.ReadEntries(archive));

        Assert.Equal(("a-disk1.vmdk", size), (entry.Name, entry.Size));
    }

    /// <summary>
    /// A relative parent path is in the folder of the child.
    /// </summary>
    [Fact]
    public void RelativeParentPath() => Assert.Equal(@"D:\vm\base\a.vhdx", HyperVDiskSource.Resolve(@"D:\vm\snap", @"..\.\base\a.vhdx"));

    /// <summary>
    /// Makes a UEFI virtual machine with a dynamic VHDX disk and an empty VHD disk.
    /// </summary>
    /// <param name="host">The test host.</param>
    /// <returns>The virtual machine.</returns>
    private static Task<ExportMachine> MachineAsync(TestHost host)
    {
        MakeDisk(host, @"D:\vm\boot.vhdx", Capacity, Writes);
        MakeDisk(host, @"D:\vm\data.vhd", 8L << 20);
        return new OvfExporter(host).CheckDisksAsync(new ExportMachine
        {
            Name = "Web & <Server>",
            Notes = "Line 1\nLine 2",
            Uefi = true,
            SecureBoot = true,
            NestedVirtualization = true,
            MemoryMB = 2050,
            Processors = 6,
            Disks = new[]
            {
                new ForeignDisk("SCSI 0:0", new HyperVDiskSource(@"D:\vm\boot.vhdx", host.ToLocal), 0, ForeignBus.Sata, 0, 0),
                new ForeignDisk("SCSI 0:2", new HyperVDiskSource(@"D:\vm\data.vhd", host.ToLocal), 0, ForeignBus.Sata, 0, 2),
            },
            OpticalDrives = new[] { new DriveSlot(ForeignBus.Sata, 0, 1) },
            NetworkAdapters = new[] { new ExportNetworkAdapter("LAN", true), new ExportNetworkAdapter("VM Network", false), new ExportNetworkAdapter("LAN", true) },
        });
    }

    /// <summary>
    /// Makes a dynamic VHDX or VHD disk.
    /// </summary>
    /// <param name="host">The test host.</param>
    /// <param name="path">The host path.</param>
    /// <param name="capacity">The size.</param>
    /// <param name="writes">The data.</param>
    private static void MakeDisk(TestHost host, string path, long capacity, params (long Offset, byte[] Data)[] writes)
    {
        using Stream file = host.CreateNew(path);
        using DiscUtils.VirtualDisk disk = path.EndsWith("vhdx", StringComparison.Ordinal)
            ? DiscUtils.Vhdx.Disk.InitializeDynamic(file, Ownership.None, capacity, null, 1L << 20)
            : DiscUtils.Vhd.Disk.InitializeDynamic(file, Ownership.None, capacity);
        TestHost.Write(disk, writes);
    }

    /// <summary>
    /// Makes a parent disk with 4 KiB of data and a snapshot disk that changes 512 bytes at 1024.
    /// </summary>
    /// <param name="host">The test host.</param>
    /// <param name="vhdx">True for the VHDX format. False for VHD.</param>
    /// <returns>The host path of the snapshot disk.</returns>
    private static string MakeChain(TestHost host, bool vhdx)
    {
        string extension = vhdx ? "vhdx" : "vhd";
        string parent = $@"D:\vm\base.{extension}";
        string child = $@"D:\vm\base_1.a{extension}";
        MakeDisk(host, parent, 8L << 20, (0, TestHost.Pattern(4096, 1)));

        using Stream parentFile = host.OpenRead(parent);
        using Stream childFile = host.CreateNew(child);
        using DiscUtils.VirtualDisk disk = vhdx
            ? DiscUtils.Vhdx.Disk.InitializeDifferencing(
                childFile, Ownership.None, new DiscUtils.Vhdx.DiskImageFile(parentFile, Ownership.None), Ownership.Dispose, parent, @".\base.vhdx", DateTime.UtcNow)
            : DiscUtils.Vhd.Disk.InitializeDifferencing(
                childFile, Ownership.None, new DiscUtils.Vhd.DiskImageFile(parentFile, Ownership.None), Ownership.Dispose, parent, @".\base.vhd", DateTime.UtcNow);
        TestHost.Write(disk, new[] { (1024L, TestHost.Pattern(512, 9)) });
        return child;
    }

    /// <summary>
    /// Makes the expected content of a disk.
    /// </summary>
    /// <param name="capacity">The size.</param>
    /// <param name="writes">The data.</param>
    /// <returns>The content.</returns>
    private static byte[] Expected(long capacity, params (long Offset, byte[] Data)[] writes)
    {
        byte[] result = new byte[capacity];
        foreach ((long offset, byte[] data) in writes)
        {
            data.CopyTo(result, offset);
        }

        return result;
    }

    /// <summary>
    /// Gives the text of a child element.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="name">The local name.</param>
    /// <returns>The text, or null.</returns>
    private static string? Value(XElement parent, string name) => parent.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
}
