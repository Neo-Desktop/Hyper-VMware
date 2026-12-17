using System.Buffers.Binary;
using System.Text;
using DiscUtils.Iso9660;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for <see cref="IsoImageWriter"/>, <see cref="IsoInspector"/> and <see cref="WimReader"/>.
/// An independent reader (DiscUtils) reads the images that the writer makes.
/// </summary>
public class IsoTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Checks that DiscUtils reads the Joliet names and the data of each file.
    /// </summary>
    [Fact]
    public void JolietNamesAndDataAreReadable()
    {
        var files = new[]
        {
            new IsoFile("user-data", Encoding.UTF8.GetBytes("#cloud-config\n")),
            new IsoFile("meta-data", Encoding.UTF8.GetBytes("instance-id: a\n")),
            new IsoFile("empty.txt", Array.Empty<byte>()),
            new IsoFile("big.bin", Enumerable.Range(0, 5000).Select(i => (byte)i).ToArray()),
        };

        byte[] image = IsoImageWriter.Build("CIDATA", files, FixedTime);
        using var reader = new CDReader(new MemoryStream(image), joliet: true);

        string[] names = reader.GetFiles(string.Empty).Select(n => n.TrimStart('\\', '/').Split(';')[0]).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "big.bin", "empty.txt", "meta-data", "user-data" }, names);
        foreach (IsoFile file in files)
        {
            using Stream stream = reader.OpenFile(file.Name, FileMode.Open);
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            Assert.Equal(file.Content, copy.ToArray());
        }
    }

    /// <summary>
    /// Checks that the Joliet label has UCS-2 space padding, so that Linux reads exactly "CIDATA".
    /// </summary>
    [Fact]
    public void JolietLabelUsesUcs2Padding()
    {
        byte[] image = IsoImageWriter.Build("CIDATA", new[] { new IsoFile("a", new byte[] { 1 }) }, FixedTime);
        ReadOnlySpan<byte> label = image.AsSpan(17 * 2048 + 40, 32);
        string text = Encoding.BigEndianUnicode.GetString(label);
        Assert.Equal("CIDATA" + new string(' ', 10), text);
        Assert.Equal((byte)2, image[17 * 2048]);
        Assert.Equal("%/E", Encoding.ASCII.GetString(image, 17 * 2048 + 88, 3));
    }

    /// <summary>
    /// Checks that the inspector reads the primary label and the root names of a written image.
    /// </summary>
    [Fact]
    public void InspectorReadsLabelAndRoot()
    {
        byte[] image = IsoImageWriter.Build("OEMDRV", new[] { new IsoFile("ks.cfg", "text\n"u8.ToArray()) }, FixedTime);
        IsoVolumeInfo? info = IsoInspector.Inspect(new MemoryStream(image));
        Assert.NotNull(info);
        Assert.Equal("OEMDRV", info!.Label);
        Assert.True(info.HasRootEntry("ks.cfg"));
        Assert.Empty(info.WindowsImages);
    }

    /// <summary>
    /// Checks that a stream that is not a disc image gives null.
    /// </summary>
    [Fact]
    public void InspectorRejectsOtherFiles()
    {
        Assert.Null(IsoInspector.Inspect(new MemoryStream(new byte[40000])));
        Assert.Null(IsoInspector.Inspect(new MemoryStream(new byte[100])));
    }

    /// <summary>
    /// Checks that many files make a root folder of more than one sector, and that all files stay readable.
    /// </summary>
    [Fact]
    public void LargeRootFolderSpansSectors()
    {
        var files = Enumerable.Range(0, 120)
            .Select(i => new IsoFile($"a-long-file-name-number-{i:D3}.txt", Encoding.ASCII.GetBytes(i.ToString())))
            .ToArray();
        byte[] image = IsoImageWriter.Build("MANY", files, FixedTime);
        using var reader = new CDReader(new MemoryStream(image), joliet: true);
        Assert.Equal(120, reader.GetFiles(string.Empty).Count());
        using Stream last = reader.OpenFile("a-long-file-name-number-119.txt", FileMode.Open);
        Assert.Equal("119", new StreamReader(last).ReadToEnd());
    }

    /// <summary>
    /// Checks the primary 8.3 names: clean characters, unique names.
    /// </summary>
    [Fact]
    public void PrimaryNamesAreUnique()
    {
        var used = new HashSet<string>();
        string a = IsoImageWriter.PrimaryName("user-data", used);
        used.Add(a);
        string b = IsoImageWriter.PrimaryName("user-data2", used);
        Assert.Equal("USER_DAT.", a);
        Assert.Equal("USER_D_1.", b);
        Assert.Equal("AUTOUNAT.XML", IsoImageWriter.PrimaryName("autounattend.xml", new HashSet<string>()));
    }

    /// <summary>
    /// Checks that a bad label or bad names are refused.
    /// </summary>
    [Fact]
    public void BadInputIsRefused()
    {
        var one = new[] { new IsoFile("a", Array.Empty<byte>()) };
        Assert.Throws<ArgumentException>(() => IsoImageWriter.Build("cidata", one));
        Assert.Throws<ArgumentException>(() => IsoImageWriter.Build("TOO_LONG_LABEL_123", one));
        Assert.Throws<ArgumentException>(() => IsoImageWriter.Build("OK", new[] { new IsoFile("a/b", Array.Empty<byte>()) }));
        Assert.Throws<ArgumentException>(() => IsoImageWriter.Build("OK", new[] { new IsoFile("a", Array.Empty<byte>()), new IsoFile("A", Array.Empty<byte>()) }));
    }

    /// <summary>
    /// Checks that the WIM reader finds the XML resource from the header and reads the image list.
    /// </summary>
    [Fact]
    public void WimReaderReadsImageList()
    {
        const string Xml = "<WIM><IMAGE INDEX=\"2\"><NAME>Windows Server 2022 SERVERSTANDARD</NAME>"
            + "<DISPLAYNAME>Windows Server 2022 Standard (Desktop Experience)</DISPLAYNAME></IMAGE>"
            + "<IMAGE INDEX=\"1\"><NAME>Windows Server 2022 SERVERSTANDARDCORE</NAME></IMAGE></WIM>";
        byte[] wim = MakeWim(Xml);

        IReadOnlyList<WimImage> images = WimReader.ReadImages(new MemoryStream(wim));
        Assert.Equal(2, images.Count);
        Assert.Equal(1, images[0].Index);
        Assert.Equal("Windows Server 2022 SERVERSTANDARDCORE", images[0].DisplayLabel);
        Assert.Equal("Windows Server 2022 Standard (Desktop Experience)", images[1].DisplayLabel);
    }

    /// <summary>
    /// Checks that a file without the WIM magic gives an empty list.
    /// </summary>
    [Fact]
    public void WimReaderIgnoresOtherFiles()
    {
        Assert.Empty(WimReader.ReadImages(new MemoryStream(new byte[200])));
        Assert.Empty(WimReader.ParseXml("<not xml"));
    }

    /// <summary>
    /// Makes a small WIM file: the header and a UTF-16 XML resource with a byte order mark.
    /// </summary>
    /// <param name="xml">The XML text.</param>
    /// <returns>The file data.</returns>
    internal static byte[] MakeWim(string xml)
    {
        byte[] xmlBytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml)).ToArray();
        byte[] wim = new byte[208 + xmlBytes.Length];
        "MSWIM\0\0\0"u8.CopyTo(wim);
        BinaryPrimitives.WriteInt64LittleEndian(wim.AsSpan(72), xmlBytes.Length);
        BinaryPrimitives.WriteInt64LittleEndian(wim.AsSpan(80), 208);
        BinaryPrimitives.WriteInt64LittleEndian(wim.AsSpan(88), xmlBytes.Length);
        xmlBytes.CopyTo(wim, 208);
        return wim;
    }
}
