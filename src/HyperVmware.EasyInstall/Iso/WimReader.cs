using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;

namespace HyperVmware.EasyInstall.Iso;

/// <summary>
/// Reads the image list of a Windows image file (WIM or ESD). The file header points to an XML
/// resource. The XML is not compressed, also in an ESD file. Thus, the reader reads only the header
/// and the XML, not the large image data.
/// </summary>
public static class WimReader
{
    /// <summary>The size of the WIM header that the reader uses.</summary>
    private const int HeaderSize = 96;

    /// <summary>The offset of the XML resource header (RESHDR_DISK_SHORT) in the WIM header.</summary>
    private const int XmlResourceOffset = 72;

    /// <summary>The largest XML resource that the reader accepts. Real files have less than 1 MB.</summary>
    private const long MaxXmlBytes = 16 * 1024 * 1024;

    /// <summary>The magic bytes at the start of a WIM file: "MSWIM" and three zero bytes.</summary>
    private static ReadOnlySpan<byte> Magic => "MSWIM\0\0\0"u8;

    /// <summary>
    /// Reads the image list.
    /// </summary>
    /// <param name="stream">The image file. It must be seekable.</param>
    /// <returns>The images, sorted by index. Empty when the stream is not a WIM file.</returns>
    public static IReadOnlyList<WimImage> ReadImages(Stream stream)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        stream.Position = 0;
        if (stream.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) < HeaderSize || !header[..8].SequenceEqual(Magic))
        {
            return Array.Empty<WimImage>();
        }

        // RESHDR_DISK_SHORT: 7 bytes of stored size, 1 byte of flags, 8 bytes of offset, 8 bytes of original size.
        ReadOnlySpan<byte> resource = header.Slice(XmlResourceOffset, 24);
        long offset = BinaryPrimitives.ReadInt64LittleEndian(resource.Slice(8, 8));
        long size = BinaryPrimitives.ReadInt64LittleEndian(resource.Slice(16, 8));
        if (offset <= 0 || size <= 2 || size > MaxXmlBytes || offset + size > stream.Length)
        {
            return Array.Empty<WimImage>();
        }

        byte[] xml = new byte[size];
        stream.Position = offset;
        stream.ReadExactly(xml);
        return ParseXml(Encoding.Unicode.GetString(xml).TrimStart('\uFEFF'));
    }

    /// <summary>
    /// Gets the images from the XML resource of a WIM file.
    /// </summary>
    /// <param name="xml">The XML text, for example "&lt;WIM&gt;&lt;IMAGE INDEX="1"&gt;...".</param>
    /// <returns>The images, sorted by index. Empty when the XML is not valid.</returns>
    internal static IReadOnlyList<WimImage> ParseXml(string xml)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml);
        }
        catch (System.Xml.XmlException)
        {
            return Array.Empty<WimImage>();
        }

        var images = new List<WimImage>();
        foreach (XElement image in document.Root?.Elements("IMAGE") ?? Enumerable.Empty<XElement>())
        {
            if (int.TryParse((string?)image.Attribute("INDEX"), out int index) && index > 0)
            {
                string name = ((string?)image.Element("NAME"))?.Trim() ?? string.Empty;
                string display = ((string?)image.Element("DISPLAYNAME"))?.Trim() ?? string.Empty;
                images.Add(new WimImage(index, name.Length > 0 ? name : $"Image {index}", display));
            }
        }

        images.Sort((a, b) => a.Index.CompareTo(b.Index));
        return images;
    }
}
