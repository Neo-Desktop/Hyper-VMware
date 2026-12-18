using DiscUtils.Streams;
using HyperVmware.Conversion.Disks;
using DiskCreateType = DiscUtils.Vmdk.DiskCreateType;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// Tests for <see cref="VhdxDiskConverter"/> and <see cref="StreamWindow"/>.
/// </summary>
public sealed class ConverterTests
{
    /// <summary>
    /// Each VMDK type converts to a VHDX disk with the same content.
    /// </summary>
    /// <param name="type">The VMDK type.</param>
    [Theory]
    [InlineData(DiskCreateType.MonolithicSparse)]
    [InlineData(DiskCreateType.TwoGbMaxExtentSparse)]
    [InlineData(DiskCreateType.MonolithicFlat)]
    [InlineData(DiskCreateType.TwoGbMaxExtentFlat)]
    public void ConvertKeepsContent(DiskCreateType type)
    {
        using var host = new TestHost();
        var writes = new[] { (0L, TestHost.Pattern(4096, 1)), ((5L << 20) + 512, TestHost.Pattern(70000, 9)), ((24L << 20) - 512, TestHost.Pattern(512, 3)) };
        host.MakeVmdk(@"D:\v\d.vmdk", 24L << 20, type, writes);

        byte[] expected;
        using (DiskImage source = new VmdkFileSource(@"D:\v\d.vmdk", host.ToLocal).Open())
        {
            expected = TestHost.ReadAll(source.Content);
            using FileStream target = File.Create(host.ToLocal(@"D:\v\d.vhdx"));
            DiskConversionResult result = new VhdxDiskConverter { BlockSize = VhdxDiskConverter.LinuxBlockSize }.Convert(source, target, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(24L << 20, result.CapacityBytes);
            Assert.True(result.WrittenBytes <= result.ReadBytes);
        }

        using DiscUtils.Vhdx.Disk vhdx = host.OpenVhdx(@"D:\v\d.vhdx");
        Assert.Equal(24L << 20, vhdx.Capacity);
        Assert.Equal(expected, TestHost.ReadAll(vhdx));
    }

    /// <summary>
    /// A stream-optimized disk from a different tool (qemu-img) converts to the expected content. Zero chunks are not written,
    /// so the VHDX file stays small.
    /// </summary>
    [Fact]
    public void ConvertStreamOptimizedSkipsZeros()
    {
        using var host = new TestHost();
        string target = host.ToLocal(@"D:\v\s.vhdx");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        DiskConversionResult result;
        using (DiskImage source = new VmdkStreamSource("s.vmdk", () => File.OpenRead(Fixtures.StreamOptimized)).Open())
        using (FileStream output = File.Create(target))
        {
            result = new VhdxDiskConverter { BlockSize = VhdxDiskConverter.LinuxBlockSize }.Convert(source, output, cancellationToken: TestContext.Current.CancellationToken);
        }

        // Two 64 KiB grains have data. The rest of the disk has no data.
        Assert.Equal(2L * 65536, result.WrittenBytes);
        Assert.True(new FileInfo(target).Length < 8L << 20);
        using DiscUtils.Vhdx.Disk vhdx = host.OpenVhdx(@"D:\v\s.vhdx");
        Assert.Equal(Fixtures.StreamOptimizedContent(), TestHost.ReadAll(vhdx));
    }

    /// <summary>
    /// A snapshot chain from a different tool (qemu-img: a parent disk and a child disk) converts to one disk with the current state.
    /// </summary>
    [Fact]
    public void ConvertMergesSnapshotChain()
    {
        using var host = new TestHost();
        Directory.CreateDirectory(host.ToLocal(@"D:\v"));
        foreach (string name in new[] { "base.vmdk", "base-000001.vmdk" })
        {
            File.Copy(Path.Combine(Fixtures.SnapshotFolder, name), host.ToLocal(@"D:\v\" + name));
        }

        using DiskImage source = new VmdkFileSource(@"D:\v\base-000001.vmdk", host.ToLocal).Open();
        using var target = new MemoryStream();
        new VhdxDiskConverter { BlockSize = VhdxDiskConverter.LinuxBlockSize }.Convert(source, target, cancellationToken: TestContext.Current.CancellationToken);
        target.Position = 0;
        using var vhdx = new DiscUtils.Vhdx.Disk(target, Ownership.None);
        Assert.Equal(Fixtures.SnapshotContent(), TestHost.ReadAll(vhdx));
    }

    /// <summary>
    /// The conversion reports progress up to 1 and stops when the token is cancelled.
    /// </summary>
    [Fact]
    public void ConvertReportsProgressAndCancels()
    {
        using var host = new TestHost();
        host.MakeVmdk(@"D:\v\p.vmdk", 16L << 20, DiskCreateType.MonolithicFlat);
        using DiskImage source = new VmdkFileSource(@"D:\v\p.vmdk", host.ToLocal).Open();

        var reports = new List<double>();
        new VhdxDiskConverter { ChunkSize = 1 << 20 }.Convert(source, new MemoryStream(), new SyncProgress<double>(reports.Add), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1.0, reports[^1]);
        Assert.True(reports.Count > 2);
        Assert.Equal(reports.Order(), reports);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => new VhdxDiskConverter().Convert(source, new MemoryStream(), null, cancellation.Token));
    }

    /// <summary>
    /// The window gives only its part of the parent stream.
    /// </summary>
    [Fact]
    public void StreamWindowReadsPart()
    {
        var parent = new MemoryStream(Enumerable.Range(0, 100).Select(i => (byte)i).ToArray());
        using var window = new StreamWindow(parent, 10, 20, ownsParent: true);

        byte[] buffer = new byte[50];
        Assert.Equal(20, window.Read(buffer, 0, 50));
        Assert.Equal(10, buffer[0]);
        Assert.Equal(29, buffer[19]);
        Assert.Equal(0, window.Read(buffer, 0, 50));
        window.Seek(-5, SeekOrigin.End);
        Assert.Equal(25, window.ReadByte());
        Assert.Throws<NotSupportedException>(() => window.Write(buffer, 0, 1));
    }

    /// <summary>
    /// Linux guests get the small block size that Microsoft recommends.
    /// </summary>
    [Fact]
    public void BlockSizeDependsOnGuest()
    {
        Assert.Equal(VhdxDiskConverter.LinuxBlockSize, VhdxDiskConverter.BlockSizeFor(EasyInstall.GuestOs.GuestOsFamily.Ubuntu));
        Assert.Equal(VhdxDiskConverter.DefaultBlockSize, VhdxDiskConverter.BlockSizeFor(EasyInstall.GuestOs.GuestOsFamily.Windows));
    }
}
