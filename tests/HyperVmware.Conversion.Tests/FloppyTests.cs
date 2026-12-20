using System.IO.Compression;
using HyperVmware.Conversion.Floppy;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Tests;

/// <summary>
/// Tests for the floppy disk image formats and the conversion to a Hyper-V virtual floppy disk.
/// </summary>
public sealed class FloppyTests
{
    /// <summary>
    /// Makes a disk where each sector starts with its cylinder, head and sector number (sector numbers start at 1),
    /// so that a test can find each sector after the conversion.
    /// </summary>
    /// <param name="geometry">The layout.</param>
    /// <param name="bootSector">True to write a FAT boot sector parameter block with the layout into sector 1.</param>
    /// <returns>The bytes in cylinder, head, sector order.</returns>
    internal static byte[] MakeDisk(FloppyGeometry geometry, bool bootSector = false)
    {
        byte[] data = new byte[geometry.Bytes];
        for (int c = 0; c < geometry.Cylinders; c++)
        {
            for (int h = 0; h < geometry.Heads; h++)
            {
                for (int s = 1; s <= geometry.SectorsPerTrack; s++)
                {
                    int offset = (((c * geometry.Heads) + h) * geometry.SectorsPerTrack + s - 1) * FloppyGeometry.SectorBytes;
                    data[offset] = (byte)c;
                    data[offset + 1] = (byte)h;
                    data[offset + 2] = (byte)s;
                    data[offset + 3] = 0xA5;
                }
            }
        }

        if (bootSector)
        {
            WriteParameterBlock(data, geometry);
        }

        return data;
    }

    /// <summary>
    /// Writes the layout into the BIOS parameter block of the first sector.
    /// </summary>
    /// <param name="data">The disk.</param>
    /// <param name="geometry">The layout.</param>
    private static void WriteParameterBlock(byte[] data, FloppyGeometry geometry)
    {
        BitConverter.TryWriteBytes(data.AsSpan(11), (ushort)512);
        BitConverter.TryWriteBytes(data.AsSpan(19), (ushort)geometry.TotalSectors);
        BitConverter.TryWriteBytes(data.AsSpan(24), (ushort)geometry.SectorsPerTrack);
        BitConverter.TryWriteBytes(data.AsSpan(26), (ushort)geometry.Heads);
    }

    /// <summary>
    /// Finds the cylinder, head and sector number that a sector of <see cref="MakeDisk"/> has at an address.
    /// </summary>
    /// <param name="vfd">The converted disk.</param>
    /// <param name="layout">The layout to use for the address.</param>
    /// <param name="c">The cylinder.</param>
    /// <param name="h">The head.</param>
    /// <param name="s">The sector, from 1.</param>
    /// <returns>The mark at the address.</returns>
    private static (int C, int H, int S) MarkAt(byte[] vfd, FloppyGeometry layout, int c, int h, int s)
    {
        int offset = (((c * layout.Heads) + h) * layout.SectorsPerTrack + s - 1) * FloppyGeometry.SectorBytes;
        Assert.Equal(0xA5, vfd[offset + 3]);
        return (vfd[offset], vfd[offset + 1], vfd[offset + 2]);
    }

    /// <summary>
    /// Reads an image from bytes.
    /// </summary>
    /// <param name="bytes">The file.</param>
    /// <param name="name">The file name.</param>
    /// <returns>The image.</returns>
    private static FloppyImage Read(byte[] bytes, string name = "disk.img")
    {
        using var stream = new MemoryStream(bytes);
        return FloppyImageFormat.ReadImage(stream, name);
    }

    /// <summary>
    /// Each standard size reads as a raw image with the layout of that size.
    /// </summary>
    /// <param name="kib">The size in KiB.</param>
    [Theory]
    [InlineData(160)]
    [InlineData(180)]
    [InlineData(320)]
    [InlineData(360)]
    [InlineData(720)]
    [InlineData(1200)]
    [InlineData(1440)]
    [InlineData(1680)]
    [InlineData(2880)]
    public void RawSizesHaveStandardLayout(int kib)
    {
        FloppyGeometry geometry = FloppyGeometry.FromSize(kib * 1024L)!.Value;
        FloppyImage image = Read(MakeDisk(geometry));
        Assert.Equal(geometry, image.Geometry);
        Assert.Equal(FloppyImageFormat.Raw.Name, image.Format);
    }

    /// <summary>
    /// A raw image with a size that is not standard is refused, unless its boot sector tells a larger disk.
    /// A short image with a boot sector gets zero sectors at the end.
    /// </summary>
    [Fact]
    public void ShortImageUsesBootSector()
    {
        Assert.Throws<ConversionException>(() => Read(new byte[100_000]));

        byte[] full = MakeDisk(FloppyGeometry.Hd1200, bootSector: true);
        FloppyImage image = Read(full[..600_000]);
        Assert.Equal(FloppyGeometry.Hd1200, image.Geometry);
        Assert.Equal(FloppyGeometry.Hd1200.Bytes, image.Data.Length);
        Assert.Equal(0, image.Data[^509]);
    }

    /// <summary>
    /// A boot sector that does not agree with the file size does not change the layout of a standard size.
    /// </summary>
    [Fact]
    public void WrongBootSectorIsIgnored()
    {
        byte[] data = MakeDisk(FloppyGeometry.Hd1440);
        WriteParameterBlock(data, FloppyGeometry.Dd720);
        Assert.Equal(FloppyGeometry.Hd1440, Read(data).Geometry);
    }

    /// <summary>
    /// The 720 KB and 1.44 MB disks stay as they are. A 360 KB disk keeps the sector order in a 720 KB disk.
    /// </summary>
    /// <param name="kib">The size in KiB.</param>
    /// <param name="targetKib">The size of the .vfd file in KiB.</param>
    [Theory]
    [InlineData(720, 720)]
    [InlineData(1440, 1440)]
    [InlineData(360, 720)]
    public void SameLayoutCopiesSectors(int kib, int targetKib)
    {
        byte[] source = MakeDisk(FloppyGeometry.FromSize(kib * 1024L)!.Value);
        byte[] vfd = VirtualFloppyDisk.Convert(Read(source));
        Assert.Equal(targetKib * 1024, vfd.Length);
        Assert.True(vfd.AsSpan(0, source.Length).SequenceEqual(source));
        Assert.All(vfd.Skip(source.Length), b => Assert.Equal(0, b));
    }

    /// <summary>
    /// A disk with a different layout keeps the cylinder, head and sector of each sector in the Hyper-V disk.
    /// </summary>
    /// <param name="kib">The size in KiB.</param>
    /// <param name="targetKib">The size of the .vfd file in KiB.</param>
    [Theory]
    [InlineData(160, 720)]
    [InlineData(180, 720)]
    [InlineData(320, 720)]
    [InlineData(1200, 1440)]
    public void OtherLayoutKeepsAddresses(int kib, int targetKib)
    {
        FloppyGeometry source = FloppyGeometry.FromSize(kib * 1024L)!.Value;
        FloppyGeometry target = FloppyGeometry.FromSize(targetKib * 1024L)!.Value;
        byte[] vfd = VirtualFloppyDisk.Convert(Read(MakeDisk(source)));
        Assert.Equal(target.Bytes, vfd.Length);
        for (int c = 0; c < source.Cylinders; c++)
        {
            for (int h = 0; h < source.Heads; h++)
            {
                Assert.Equal((c, h, 1), MarkAt(vfd, target, c, h, 1));
                Assert.Equal((c, h, source.SectorsPerTrack), MarkAt(vfd, target, c, h, source.SectorsPerTrack));
            }
        }
    }

    /// <summary>
    /// The disks that are too large for the Hyper-V floppy drive are refused with their size in the message.
    /// </summary>
    /// <param name="kib">The size in KiB.</param>
    [Theory]
    [InlineData(1680)]
    [InlineData(2880)]
    public void LargeDisksAreRefused(int kib)
    {
        var ex = Assert.Throws<ConversionException>(() => VirtualFloppyDisk.Convert(Read(MakeDisk(FloppyGeometry.FromSize(kib * 1024L)!.Value))));
        Assert.Contains("720 KB and 1.44 MB", ex.Message);
    }

    /// <summary>
    /// A WinImage compressed image (.imz) and a gzip file give the image that they contain.
    /// </summary>
    [Fact]
    public void CompressedImagesUnpack()
    {
        byte[] disk = MakeDisk(FloppyGeometry.Hd1440);

        using var zipBytes = new MemoryStream();
        using (var zip = new ZipArchive(zipBytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("readme.txt").Open().Dispose();
            using Stream entry = zip.CreateEntry("DISK1.IMA").Open();
            entry.Write(disk);
        }

        FloppyImage fromZip = Read(zipBytes.ToArray(), "disk.imz");
        Assert.Equal("Raw sector images in WinImage compressed images", fromZip.Format);
        Assert.True(fromZip.Data.AsSpan().SequenceEqual(disk));

        using var gzBytes = new MemoryStream();
        using (var gzip = new GZipStream(gzBytes, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(disk);
        }

        Assert.True(Read(gzBytes.ToArray(), "disk.img.gz").Data.AsSpan().SequenceEqual(disk));
    }

    /// <summary>
    /// A compressed file with more data than the largest floppy disk is refused before it uses much memory.
    /// </summary>
    [Fact]
    public void LargeCompressedFileIsRefused()
    {
        using var gzBytes = new MemoryStream();
        using (var gzip = new GZipStream(gzBytes, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(new byte[FloppyImageFormat.MaxImageBytes + 1]);
        }

        Assert.Contains("too large", Assert.Throws<ConversionException>(() => Read(gzBytes.ToArray(), "big.gz")).Message);
    }

    /// <summary>
    /// An ImageDisk file with full, filled and missing sectors, in a sector order that is not 1, 2, 3, reads as the disk.
    /// </summary>
    [Fact]
    public void ImageDiskReadsTracks()
    {
        FloppyGeometry geometry = FloppyGeometry.Ds360;
        byte[] disk = MakeDisk(geometry);
        using var file = new MemoryStream();
        file.Write("IMD 1.18: 01/01/2026 12:00:00\r\nTest disk\r\n"u8);
        file.WriteByte(0x1A);
        int[] interleave = { 1, 6, 2, 7, 3, 8, 4, 9, 5 };
        for (int c = 0; c < geometry.Cylinders; c++)
        {
            for (int h = 0; h < geometry.Heads; h++)
            {
                file.Write(new byte[] { 5, (byte)c, (byte)h, (byte)geometry.SectorsPerTrack, 2 });
                file.Write(interleave.Select(n => (byte)n).ToArray());
                foreach (int s in interleave)
                {
                    int offset = (((c * geometry.Heads) + h) * geometry.SectorsPerTrack + s - 1) * FloppyGeometry.SectorBytes;
                    if (c == 39 && h == 1 && s == 9)
                    {
                        file.WriteByte(0);
                        Array.Clear(disk, offset, FloppyGeometry.SectorBytes);
                    }
                    else if (c == 2 && s == 5)
                    {
                        file.Write(new byte[] { 2, 0xF6 });
                        disk.AsSpan(offset, FloppyGeometry.SectorBytes).Fill(0xF6);
                    }
                    else
                    {
                        file.WriteByte(1);
                        file.Write(disk, offset, FloppyGeometry.SectorBytes);
                    }
                }
            }
        }

        FloppyImage image = Read(file.ToArray(), "disk.imd");
        Assert.Equal("ImageDisk images", image.Format);
        Assert.Equal(geometry, image.Geometry);
        Assert.True(image.Data.AsSpan().SequenceEqual(disk));
    }

    /// <summary>
    /// A damaged ImageDisk file and one with sectors that are not 512 bytes give a message, not a crash.
    /// </summary>
    [Fact]
    public void BadImageDiskIsRefused()
    {
        Assert.Throws<ConversionException>(() => Read("IMD no end"u8.ToArray(), "a.imd"));
        Assert.Throws<ConversionException>(() => Read([.. "IMD x"u8, 0x1A, 5, 0, 0, 9, 2, 1, 2], "b.imd"));
        var ex = Assert.Throws<ConversionException>(() => Read([.. "IMD x"u8, 0x1A, 5, 0, 0, 1, 3, 1, 0], "c.imd"));
        Assert.Contains("1024 bytes", ex.Message);
    }

    /// <summary>
    /// Prepare converts an image into a .vfd file next to it, uses the file again when it has the same contents,
    /// and keeps a .vfd file as it is.
    /// </summary>
    [Fact]
    public void PrepareWritesVfdNextToImage()
    {
        using var host = new TestHost();
        byte[] disk = MakeDisk(FloppyGeometry.Ds360);
        Directory.CreateDirectory(host.ToLocal(@"D:\Floppy"));
        File.WriteAllBytes(host.ToLocal(@"D:\Floppy\dos.flp"), disk);
        var converter = new VirtualFloppyDisk(host);

        Assert.Equal(@"D:\Floppy\a.vfd", converter.Prepare(@" D:\Floppy\a.vfd "));
        Assert.Equal(@"D:\Floppy\dos.flp.vfd", converter.Prepare(@"D:\Floppy\dos.flp"));
        string local = host.ToLocal(@"D:\Floppy\dos.flp.vfd");
        Assert.Equal(FloppyGeometry.Dd720.Bytes, new FileInfo(local).Length);
        Assert.False(File.Exists(local + ".tmp"));

        DateTime written = File.GetLastWriteTimeUtc(local);
        File.SetLastWriteTimeUtc(local, written.AddDays(-1));
        Assert.Equal(@"D:\Floppy\dos.flp.vfd", converter.Prepare(@"D:\Floppy\dos.flp"));
        Assert.Equal(written.AddDays(-1), File.GetLastWriteTimeUtc(local));

        var ex = Assert.Throws<ConversionException>(() => converter.Prepare(@"D:\Floppy\missing.img"));
        Assert.Contains("missing.img", ex.Message);
    }

    /// <summary>
    /// The file dialog filter lists each extension, and the extension check ignores case.
    /// </summary>
    [Fact]
    public void ExtensionsAndFilter()
    {
        foreach (string extension in new[] { ".img", ".ima", ".flp", ".dsk", ".vfd", ".imd", ".imz", ".zip", ".gz" })
        {
            Assert.Contains("*" + extension, FloppyImageFormat.DialogFilter);
            Assert.True(FloppyImageFormat.HasImageExtension(@"D:\x\DISK" + extension.ToUpperInvariant()));
        }

        Assert.False(FloppyImageFormat.HasImageExtension(@"D:\x\setup.iso"));
        Assert.Equal(1 + FloppyImageFormat.All.Count + 1, FloppyImageFormat.DialogFilter.Split('|').Length / 2);
    }
}
