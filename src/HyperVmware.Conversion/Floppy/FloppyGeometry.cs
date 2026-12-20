namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// The layout of a floppy disk: cylinders, heads and sectors per track. All sectors have 512 bytes.
/// The image file keeps the sectors in this order: cylinder, then head, then sector.
/// </summary>
/// <param name="Cylinders">The number of cylinders (tracks on each side).</param>
/// <param name="Heads">The number of heads (sides): 1 or 2.</param>
/// <param name="SectorsPerTrack">The number of sectors on each track.</param>
public readonly record struct FloppyGeometry(int Cylinders, int Heads, int SectorsPerTrack)
{
    /// <summary>The size of one sector, in bytes.</summary>
    public const int SectorBytes = 512;

    /// <summary>A 160 KB, single-sided 5.25 inch disk.</summary>
    public static readonly FloppyGeometry Ss160 = new(40, 1, 8);

    /// <summary>A 180 KB, single-sided 5.25 inch disk.</summary>
    public static readonly FloppyGeometry Ss180 = new(40, 1, 9);

    /// <summary>A 320 KB, double-sided 5.25 inch disk.</summary>
    public static readonly FloppyGeometry Ds320 = new(40, 2, 8);

    /// <summary>A 360 KB, double-sided 5.25 inch disk.</summary>
    public static readonly FloppyGeometry Ds360 = new(40, 2, 9);

    /// <summary>A 720 KB, double-density 3.5 inch disk. Hyper-V accepts this size.</summary>
    public static readonly FloppyGeometry Dd720 = new(80, 2, 9);

    /// <summary>A 1.2 MB, high-density 5.25 inch disk.</summary>
    public static readonly FloppyGeometry Hd1200 = new(80, 2, 15);

    /// <summary>A 1.44 MB, high-density 3.5 inch disk. Hyper-V accepts this size.</summary>
    public static readonly FloppyGeometry Hd1440 = new(80, 2, 18);

    /// <summary>A 1.68 MB DMF (Distribution Media Format) disk.</summary>
    public static readonly FloppyGeometry Dmf1680 = new(80, 2, 21);

    /// <summary>A 1.72 MB disk with 82 cylinders and 21 sectors on each track.</summary>
    public static readonly FloppyGeometry Hd1722 = new(82, 2, 21);

    /// <summary>A 2.88 MB, extra-density 3.5 inch disk.</summary>
    public static readonly FloppyGeometry Ed2880 = new(80, 2, 36);

    /// <summary>The standard PC floppy disk sizes, from the smallest to the largest.</summary>
    public static readonly IReadOnlyList<FloppyGeometry> Standard = new[]
    {
        Ss160, Ss180, Ds320, Ds360, Dd720, Hd1200, Hd1440, Dmf1680, Hd1722, Ed2880,
    };

    /// <summary>The number of sectors on the disk.</summary>
    public int TotalSectors => Cylinders * Heads * SectorsPerTrack;

    /// <summary>The size of the disk, in bytes.</summary>
    public long Bytes => (long)TotalSectors * SectorBytes;

    /// <summary>The size of one track, in bytes.</summary>
    public int TrackBytes => SectorsPerTrack * SectorBytes;

    /// <summary>
    /// Gives the standard geometry for an image size.
    /// </summary>
    /// <param name="bytes">The size of the image, in bytes.</param>
    /// <returns>The geometry, or null when no standard disk has this size.</returns>
    public static FloppyGeometry? FromSize(long bytes)
    {
        foreach (FloppyGeometry geometry in Standard)
        {
            if (geometry.Bytes == bytes)
            {
                return geometry;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the geometry from the BIOS parameter block of a FAT boot sector.
    /// The method accepts the values only when they agree with a floppy disk: 512-byte sectors, 1 or 2 heads,
    /// 1 to 63 sectors on each track, at most 255 cylinders, and a whole number of cylinders.
    /// </summary>
    /// <param name="bootSector">The first sector of the disk. It can be shorter than 512 bytes.</param>
    /// <returns>The geometry, or null when the sector has no correct parameter block.</returns>
    public static FloppyGeometry? FromBootSector(ReadOnlySpan<byte> bootSector)
    {
        if (bootSector.Length < 36)
        {
            return null;
        }

        int bytesPerSector = bootSector[11] | (bootSector[12] << 8);
        int total = bootSector[19] | (bootSector[20] << 8);
        if (total == 0)
        {
            total = bootSector[32] | (bootSector[33] << 8) | (bootSector[34] << 16) | (bootSector[35] << 24);
        }

        int sectors = bootSector[24] | (bootSector[25] << 8);
        int heads = bootSector[26] | (bootSector[27] << 8);
        if (bytesPerSector != SectorBytes || heads is < 1 or > 2 || sectors is < 1 or > 63 || total <= 0 || total % (heads * sectors) != 0)
        {
            return null;
        }

        int cylinders = total / (heads * sectors);
        return cylinders is >= 1 and <= 255 ? new FloppyGeometry(cylinders, heads, sectors) : null;
    }

    /// <summary>
    /// Gives a short name for the size of the disk, for example "1.2 MB" or "360 KB".
    /// The name uses the floppy convention: 1 MB is 1,000 KB of 1,024 bytes.
    /// </summary>
    /// <returns>The text.</returns>
    public string SizeText()
    {
        long kib = Bytes / 1024;
        return kib >= 1000 ? $"{kib / 1000.0:0.##} MB" : $"{kib} KB";
    }

    /// <summary>
    /// Gives the size and the layout, for example "1.2 MB (80 cylinders, 2 heads, 15 sectors on each track)".
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() =>
        $"{SizeText()} ({Cylinders} cylinders, {Heads} {(Heads == 1 ? "head" : "heads")}, {SectorsPerTrack} sectors on each track)";
}
