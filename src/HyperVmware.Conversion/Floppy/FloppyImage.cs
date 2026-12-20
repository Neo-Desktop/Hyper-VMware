namespace HyperVmware.Conversion.Floppy;

/// <summary>
/// The sectors of a floppy disk that a <see cref="FloppyImageFormat"/> read from a file.
/// </summary>
/// <param name="Format">The name of the file format, for example "ImageDisk (.imd)".</param>
/// <param name="Geometry">The layout of the disk.</param>
/// <param name="Data">All sectors in cylinder, head, sector order. The length is <see cref="FloppyGeometry.Bytes"/>.</param>
public sealed record FloppyImage(string Format, FloppyGeometry Geometry, byte[] Data);
