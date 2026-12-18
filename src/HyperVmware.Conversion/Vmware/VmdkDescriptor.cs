using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace HyperVmware.Conversion.Vmware;

/// <summary>
/// Reads values from the text descriptor of a VMDK disk. The descriptor is a separate text file, or it is inside a sparse
/// disk file at the offset in the sparse header.
/// </summary>
public static partial class VmdkDescriptor
{
    /// <summary>The magic number of a hosted sparse extent header: "KDMV".</summary>
    private const uint SparseMagic = 0x564D444B;

    /// <summary>The largest descriptor that the method reads. Real descriptors are a few kilobytes.</summary>
    private const int MaxDescriptorBytes = 1024 * 1024;

    /// <summary>
    /// Reads the descriptor text of a VMDK file.
    /// </summary>
    /// <param name="stream">The VMDK file.</param>
    /// <returns>The descriptor text, or an empty text when the file has no descriptor.</returns>
    public static string ReadText(Stream stream)
    {
        byte[] header = new byte[512];
        stream.Position = 0;
        int read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        if (read >= 44 && BinaryPrimitives.ReadUInt32LittleEndian(header) == SparseMagic)
        {
            // The header gives the offset and the size of the embedded descriptor in sectors.
            long offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(28)) * 512;
            long size = (long)BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(36)) * 512;
            if (offset <= 0 || size <= 0 || size > MaxDescriptorBytes || offset + size > stream.Length)
            {
                return string.Empty;
            }

            byte[] embedded = new byte[size];
            stream.Position = offset;
            stream.ReadExactly(embedded);
            return Text(embedded);
        }

        if (stream.Length > MaxDescriptorBytes)
        {
            return string.Empty;
        }

        byte[] all = new byte[stream.Length];
        stream.Position = 0;
        stream.ReadExactly(all);
        return Text(all);
    }

    /// <summary>
    /// Reads the adapter type of a disk: "ide", "buslogic", "lsilogic" or "legacyESX".
    /// </summary>
    /// <param name="stream">The VMDK file.</param>
    /// <returns>The adapter type in lowercase, or an empty text when the descriptor does not tell.</returns>
    public static string ReadAdapterType(Stream stream)
    {
        Match match = AdapterType().Match(ReadText(stream));
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : string.Empty;
    }

    /// <summary>
    /// Changes descriptor bytes to text. The text ends at the first zero byte.
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The text.</returns>
    private static string Text(byte[] data)
    {
        int end = Array.IndexOf(data, (byte)0);
        return Encoding.UTF8.GetString(data, 0, end < 0 ? data.Length : end);
    }

    /// <summary>Matches the adapter type line, for example ddb.adapterType = "lsilogic".</summary>
    [GeneratedRegex(@"^\s*ddb\.adapterType\s*=\s*""?([A-Za-z]+)""?", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex AdapterType();
}
