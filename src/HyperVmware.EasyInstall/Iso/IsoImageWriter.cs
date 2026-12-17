using System.Buffers.Binary;
using System.Text;

namespace HyperVmware.EasyInstall.Iso;

/// <summary>
/// One file on a disc that <see cref="IsoImageWriter"/> makes.
/// </summary>
/// <param name="Name">The file name, for example "user-data". The disc keeps the case in its Joliet names.</param>
/// <param name="Content">The file data.</param>
public sealed record IsoFile(string Name, byte[] Content);

/// <summary>
/// Makes a small ISO 9660 disc image with Joliet names. All files go into the root folder.
/// </summary>
/// <remarks>
/// <para>
/// Easy Install puts its answer files on such a disc. The installers find the disc by its label:
/// cloud-init looks for "CIDATA", Anaconda looks for "OEMDRV", and Windows Setup looks at all discs.
/// </para>
/// <para>
/// The writer pads the Joliet text fields with UCS-2 spaces (00 20). Some libraries pad with single-byte
/// spaces. Linux then reads the label as "CIDATA" followed by wrong characters, and cloud-init does not find the disc.
/// </para>
/// <para>Layout of the image (2048-byte sectors):</para>
/// <list type="table">
/// <item><term>0 to 15</term><description>System area (zeros).</description></item>
/// <item><term>16</term><description>Primary volume descriptor.</description></item>
/// <item><term>17</term><description>Joliet supplementary volume descriptor.</description></item>
/// <item><term>18</term><description>Volume descriptor set terminator.</description></item>
/// <item><term>19 to 22</term><description>Path tables: primary L and M, Joliet L and M.</description></item>
/// <item><term>23 and next</term><description>Primary root folder, Joliet root folder, then the file data.</description></item>
/// </list>
/// </remarks>
public static class IsoImageWriter
{
    private const int SectorSize = IsoInspector.SectorSize;
    private const int FirstPathTableSector = 19;
    private const int PathTableSize = 10;
    private const int MaxJolietNameLength = 64;

    /// <summary>
    /// Makes a disc image.
    /// </summary>
    /// <param name="volumeLabel">The volume label: 1 to 16 characters A-Z, 0-9 and "_".</param>
    /// <param name="files">The files. Each name must be unique (case is ignored) and have 1 to 64 characters, without "/" or "\".</param>
    /// <param name="timestamp">The time to record on the disc. Null for the current time. Tests give a fixed time.</param>
    /// <returns>The image data.</returns>
    /// <exception cref="ArgumentException">The label or a file name is not valid.</exception>
    public static byte[] Build(string volumeLabel, IReadOnlyList<IsoFile> files, DateTimeOffset? timestamp = null)
    {
        ValidateLabel(volumeLabel);
        ValidateNames(files);
        DateTimeOffset time = timestamp ?? DateTimeOffset.UtcNow;

        // The primary names are ISO 9660 level 1 names (8.3). The Joliet names keep the real names.
        List<Entry> entries = MakeEntries(files);

        int primaryRootSize = DirectorySize(entries.Select(e => e.PrimaryName.Length));
        int jolietRootSize = DirectorySize(entries.Select(e => e.JolietName.Length * 2));
        int primaryRoot = FirstPathTableSector + 4;
        int jolietRoot = primaryRoot + Sectors(primaryRootSize);
        int next = jolietRoot + Sectors(jolietRootSize);
        foreach (Entry entry in entries)
        {
            entry.Sector = next;
            next += Math.Max(1, Sectors(entry.File.Content.Length));
        }

        int totalSectors = next;
        byte[] image = new byte[(long)totalSectors * SectorSize];

        WriteDescriptor(image.AsSpan(16 * SectorSize, SectorSize), joliet: false, volumeLabel, totalSectors, primaryRoot, primaryRootSize, time);
        WriteDescriptor(image.AsSpan(17 * SectorSize, SectorSize), joliet: true, volumeLabel, totalSectors, jolietRoot, jolietRootSize, time);
        WriteTerminator(image.AsSpan(18 * SectorSize, SectorSize));

        WritePathTable(image.AsSpan((FirstPathTableSector + 0) * SectorSize), primaryRoot, bigEndian: false);
        WritePathTable(image.AsSpan((FirstPathTableSector + 1) * SectorSize), primaryRoot, bigEndian: true);
        WritePathTable(image.AsSpan((FirstPathTableSector + 2) * SectorSize), jolietRoot, bigEndian: false);
        WritePathTable(image.AsSpan((FirstPathTableSector + 3) * SectorSize), jolietRoot, bigEndian: true);

        WriteDirectory(image.AsSpan(primaryRoot * SectorSize), primaryRoot, primaryRootSize, entries.OrderBy(e => e.PrimaryName, StringComparer.Ordinal), joliet: false, time);
        WriteDirectory(image.AsSpan(jolietRoot * SectorSize), jolietRoot, jolietRootSize, entries.OrderBy(e => e.JolietName, StringComparer.Ordinal), joliet: true, time);

        foreach (Entry entry in entries)
        {
            entry.File.Content.CopyTo(image.AsSpan(entry.Sector * SectorSize));
        }

        return image;
    }

    /// <summary>
    /// Makes the primary and the Joliet names of the files.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>One entry for each file.</returns>
    private static List<Entry> MakeEntries(IReadOnlyList<IsoFile> files)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<Entry>(files.Count);
        foreach (IsoFile file in files)
        {
            string primary = PrimaryName(file.Name, used);
            used.Add(primary);
            entries.Add(new Entry(file, primary + ";1", file.Name + ";1"));
        }

        return entries;
    }

    /// <summary>
    /// Makes a unique ISO 9660 level 1 name: up to 8 characters, a dot and up to 3 characters,
    /// with only A-Z, 0-9 and "_".
    /// </summary>
    /// <param name="name">The real file name.</param>
    /// <param name="used">The primary names that other files use.</param>
    /// <returns>The name without the ";1" version.</returns>
    internal static string PrimaryName(string name, IReadOnlySet<string> used)
    {
        int dot = name.LastIndexOf('.');
        string stem = Clean(dot > 0 ? name[..dot] : name, 8);
        string extension = Clean(dot > 0 ? name[(dot + 1)..] : string.Empty, 3);
        if (stem.Length == 0)
        {
            stem = "FILE";
        }

        string candidate = $"{stem}.{extension}";
        for (int i = 1; used.Contains(candidate); i++)
        {
            string suffix = "_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            candidate = $"{stem[..Math.Min(stem.Length, 8 - suffix.Length)]}{suffix}.{extension}";
        }

        return candidate;
    }

    /// <summary>
    /// Changes text to ISO 9660 d-characters (A-Z, 0-9, "_") and cuts it to a maximum length.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="max">The maximum length.</param>
    /// <returns>The clean text.</returns>
    private static string Clean(string text, int max)
    {
        var builder = new StringBuilder(max);
        foreach (char c in text.ToUpperInvariant())
        {
            if (builder.Length == max)
            {
                break;
            }

            builder.Append(c is >= 'A' and <= 'Z' or >= '0' and <= '9' ? c : '_');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Writes a primary (type 1) or a Joliet supplementary (type 2) volume descriptor.
    /// </summary>
    /// <param name="d">The sector of the descriptor.</param>
    /// <param name="joliet">True for the Joliet descriptor.</param>
    /// <param name="label">The volume label.</param>
    /// <param name="totalSectors">The size of the volume in sectors.</param>
    /// <param name="rootSector">The first sector of the root folder.</param>
    /// <param name="rootSize">The size of the root folder in bytes.</param>
    /// <param name="time">The time to record.</param>
    private static void WriteDescriptor(Span<byte> d, bool joliet, string label, int totalSectors, int rootSector, int rootSize, DateTimeOffset time)
    {
        d[0] = joliet ? (byte)2 : (byte)1;
        "CD001"u8.CopyTo(d[1..]);
        d[6] = 1;

        WriteText(d.Slice(8, 32), string.Empty, joliet);       // System identifier.
        WriteText(d.Slice(40, 32), label, joliet);             // Volume identifier.
        WriteBoth32(d[80..], totalSectors);                     // Volume space size.
        if (joliet)
        {
            // Escape sequence "%/E": UCS-2 level 3.
            d[88] = 0x25;
            d[89] = 0x2F;
            d[90] = 0x45;
        }

        WriteBoth16(d[120..], 1);                               // Volume set size.
        WriteBoth16(d[124..], 1);                               // Volume sequence number.
        WriteBoth16(d[128..], SectorSize);                      // Logical block size.
        WriteBoth32(d[132..], PathTableSize);                   // Path table size.
        int pathTable = FirstPathTableSector + (joliet ? 2 : 0);
        BinaryPrimitives.WriteInt32LittleEndian(d[140..], pathTable);
        BinaryPrimitives.WriteInt32BigEndian(d[148..], pathTable + 1);
        WriteRecord(d.Slice(156, 34), rootSector, rootSize, isDirectory: true, new byte[] { 0 }, time);

        WriteText(d.Slice(190, 128), string.Empty, joliet);    // Volume set identifier.
        WriteText(d.Slice(318, 128), string.Empty, joliet);    // Publisher identifier.
        WriteText(d.Slice(446, 128), string.Empty, joliet);    // Data preparer identifier.
        WriteText(d.Slice(574, 128), "HYPER-VMWARE EASY INSTALL", joliet); // Application identifier.
        WriteText(d.Slice(702, 37), string.Empty, joliet);     // Copyright file.
        WriteText(d.Slice(739, 37), string.Empty, joliet);     // Abstract file.
        WriteText(d.Slice(776, 37), string.Empty, joliet);     // Bibliographic file.

        WriteLongDate(d.Slice(813, 17), time);                  // Creation.
        WriteLongDate(d.Slice(830, 17), time);                  // Modification.
        WriteLongDate(d.Slice(847, 17), null);                  // Expiration: not specified.
        WriteLongDate(d.Slice(864, 17), null);                  // Effective: not specified.
        d[881] = 1;                                             // File structure version.
    }

    /// <summary>
    /// Writes the volume descriptor set terminator (type 255).
    /// </summary>
    /// <param name="d">The sector of the terminator.</param>
    private static void WriteTerminator(Span<byte> d)
    {
        d[0] = 255;
        "CD001"u8.CopyTo(d[1..]);
        d[6] = 1;
    }

    /// <summary>
    /// Writes a path table with one entry: the root folder.
    /// </summary>
    /// <param name="d">The sector of the path table.</param>
    /// <param name="rootSector">The first sector of the root folder.</param>
    /// <param name="bigEndian">True for the M (big-endian) table, false for the L (little-endian) table.</param>
    private static void WritePathTable(Span<byte> d, int rootSector, bool bigEndian)
    {
        d[0] = 1; // Length of the directory identifier.
        d[1] = 0; // Extended attribute record length.
        if (bigEndian)
        {
            BinaryPrimitives.WriteInt32BigEndian(d[2..], rootSector);
            BinaryPrimitives.WriteInt16BigEndian(d[6..], 1);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(d[2..], rootSector);
            BinaryPrimitives.WriteInt16LittleEndian(d[6..], 1);
        }

        d[8] = 0; // The root identifier.
        d[9] = 0; // Padding.
    }

    /// <summary>
    /// Writes the root folder: the "." and ".." records, then one record for each file.
    /// </summary>
    /// <param name="d">The space of the folder, from its first sector.</param>
    /// <param name="rootSector">The first sector of the folder.</param>
    /// <param name="rootSize">The size of the folder in bytes.</param>
    /// <param name="entries">The files, in the sort order of the names.</param>
    /// <param name="joliet">True to write the Joliet names.</param>
    /// <param name="time">The time to record.</param>
    private static void WriteDirectory(Span<byte> d, int rootSector, int rootSize, IEnumerable<Entry> entries, bool joliet, DateTimeOffset time)
    {
        int position = 0;
        position += WriteRecord(d[position..], rootSector, rootSize, isDirectory: true, new byte[] { 0 }, time);
        position += WriteRecord(d[position..], rootSector, rootSize, isDirectory: true, new byte[] { 1 }, time);

        foreach (Entry entry in entries)
        {
            byte[] name = joliet ? Encoding.BigEndianUnicode.GetBytes(entry.JolietName) : Encoding.ASCII.GetBytes(entry.PrimaryName);
            int length = RecordLength(name.Length);

            // A record must not cross a sector boundary. Go to the next sector when it does not fit.
            int room = SectorSize - (position % SectorSize);
            if (length > room)
            {
                position += room;
            }

            position += WriteRecord(d[position..], entry.Sector, entry.File.Content.Length, isDirectory: false, name, time);
        }
    }

    /// <summary>
    /// Writes one directory record.
    /// </summary>
    /// <param name="d">The space for the record.</param>
    /// <param name="sector">The first sector of the file or folder.</param>
    /// <param name="size">The size in bytes.</param>
    /// <param name="isDirectory">True for a folder.</param>
    /// <param name="name">The identifier bytes.</param>
    /// <param name="time">The time to record.</param>
    /// <returns>The length of the record.</returns>
    private static int WriteRecord(Span<byte> d, int sector, int size, bool isDirectory, byte[] name, DateTimeOffset time)
    {
        int length = RecordLength(name.Length);
        d[0] = (byte)length;
        d[1] = 0;
        WriteBoth32(d[2..], sector);
        WriteBoth32(d[10..], size);
        WriteShortDate(d.Slice(18, 7), time);
        d[25] = isDirectory ? (byte)2 : (byte)0;
        d[26] = 0;
        d[27] = 0;
        WriteBoth16(d[28..], 1);
        d[32] = (byte)name.Length;
        name.CopyTo(d[33..]);
        return length;
    }

    /// <summary>
    /// Gives the length of a directory record: 33 bytes, the name and a padding byte to make the length even.
    /// </summary>
    /// <param name="nameLength">The length of the identifier in bytes.</param>
    /// <returns>The record length.</returns>
    private static int RecordLength(int nameLength) => 33 + nameLength + ((nameLength % 2 == 0) ? 1 : 0);

    /// <summary>
    /// Gives the size of a root folder in bytes, rounded up to full sectors.
    /// </summary>
    /// <param name="nameLengths">The identifier length of each file in bytes.</param>
    /// <returns>The size.</returns>
    private static int DirectorySize(IEnumerable<int> nameLengths)
    {
        int position = RecordLength(1) * 2;
        foreach (int length in nameLengths)
        {
            int record = RecordLength(length);
            int room = SectorSize - (position % SectorSize);
            if (record > room)
            {
                position += room;
            }

            position += record;
        }

        return Sectors(position) * SectorSize;
    }

    /// <summary>
    /// Gives the number of sectors for a number of bytes.
    /// </summary>
    /// <param name="bytes">The number of bytes.</param>
    /// <returns>The number of sectors, rounded up.</returns>
    private static int Sectors(int bytes) => (bytes + SectorSize - 1) / SectorSize;

    /// <summary>
    /// Writes a text field. A primary field uses ASCII padded with spaces. A Joliet field uses UCS-2
    /// big-endian padded with UCS-2 spaces (00 20).
    /// </summary>
    /// <param name="d">The field.</param>
    /// <param name="text">The text.</param>
    /// <param name="joliet">True for a Joliet field.</param>
    private static void WriteText(Span<byte> d, string text, bool joliet)
    {
        if (!joliet)
        {
            d.Fill((byte)' ');
            Encoding.ASCII.GetBytes(text.AsSpan(0, Math.Min(text.Length, d.Length)), d);
            return;
        }

        int chars = d.Length / 2;
        for (int i = 0; i < chars; i++)
        {
            char c = i < text.Length ? text[i] : ' ';
            BinaryPrimitives.WriteUInt16BigEndian(d[(i * 2)..], c);
        }

        if (d.Length % 2 == 1)
        {
            // A field with an odd length (37 bytes) ends with a zero byte.
            d[^1] = 0;
        }
    }

    /// <summary>
    /// Writes a 17-byte date: "YYYYMMDDHHMMSSCC" and the time zone offset in 15-minute units.
    /// </summary>
    /// <param name="d">The field.</param>
    /// <param name="time">The time, or null for "not specified" (all digits zero).</param>
    private static void WriteLongDate(Span<byte> d, DateTimeOffset? time)
    {
        string text = time is { } t
            ? t.UtcDateTime.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + "00"
            : "0000000000000000";
        Encoding.ASCII.GetBytes(text, d);
        d[16] = 0;
    }

    /// <summary>
    /// Writes a 7-byte directory record date in UTC.
    /// </summary>
    /// <param name="d">The field.</param>
    /// <param name="time">The time.</param>
    private static void WriteShortDate(Span<byte> d, DateTimeOffset time)
    {
        DateTime utc = time.UtcDateTime;
        d[0] = (byte)(utc.Year - 1900);
        d[1] = (byte)utc.Month;
        d[2] = (byte)utc.Day;
        d[3] = (byte)utc.Hour;
        d[4] = (byte)utc.Minute;
        d[5] = (byte)utc.Second;
        d[6] = 0;
    }

    /// <summary>
    /// Writes a 16-bit number in both byte orders (little-endian, then big-endian).
    /// </summary>
    /// <param name="d">The field (4 bytes).</param>
    /// <param name="value">The number.</param>
    private static void WriteBoth16(Span<byte> d, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(d, (ushort)value);
        BinaryPrimitives.WriteUInt16BigEndian(d[2..], (ushort)value);
    }

    /// <summary>
    /// Writes a 32-bit number in both byte orders (little-endian, then big-endian).
    /// </summary>
    /// <param name="d">The field (8 bytes).</param>
    /// <param name="value">The number.</param>
    private static void WriteBoth32(Span<byte> d, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(d, value);
        BinaryPrimitives.WriteInt32BigEndian(d[4..], value);
    }

    /// <summary>
    /// Makes sure that the volume label is a valid label: 1 to 16 characters A-Z, 0-9 and "_".
    /// 16 is the maximum length of a Joliet label.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <exception cref="ArgumentException">The label is not valid.</exception>
    private static void ValidateLabel(string label)
    {
        if (label.Length is 0 or > 16 || label.Any(c => c is not (>= 'A' and <= 'Z' or >= '0' and <= '9' or '_')))
        {
            throw new ArgumentException("The volume label must have 1 to 16 characters A-Z, 0-9 and \"_\".", nameof(label));
        }
    }

    /// <summary>
    /// Makes sure that the file names are valid and unique.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <exception cref="ArgumentException">A name is not valid or not unique.</exception>
    private static void ValidateNames(IReadOnlyList<IsoFile> files)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (IsoFile file in files)
        {
            if (file.Name.Length is 0 or > MaxJolietNameLength - 2 || file.Name.IndexOfAny(new[] { '/', '\\', ';', '\0' }) >= 0)
            {
                throw new ArgumentException($"The file name \"{file.Name}\" is not valid.", nameof(files));
            }

            if (!names.Add(file.Name))
            {
                throw new ArgumentException($"Two files have the name \"{file.Name}\".", nameof(files));
            }
        }
    }

    /// <summary>
    /// A file with its names and its first sector.
    /// </summary>
    /// <param name="File">The file.</param>
    /// <param name="PrimaryName">The ISO 9660 name with the version, for example "USER_DAT.;1".</param>
    /// <param name="JolietName">The Joliet name with the version, for example "user-data;1".</param>
    private sealed record Entry(IsoFile File, string PrimaryName, string JolietName)
    {
        /// <summary>The first sector of the file data.</summary>
        public int Sector { get; set; }
    }
}
