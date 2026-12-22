namespace HyperVmware.Models.Disks;

/// <summary>
/// The file format of a virtual hard disk. The values are the Format values of Msvm_VirtualHardDiskSettingData.
/// </summary>
public enum VirtualDiskFormat : ushort
{
    /// <summary>The format is not known.</summary>
    Unknown = 0,

    /// <summary>The VHD format. The maximum size is 2040 GiB.</summary>
    Vhd = 2,

    /// <summary>The VHDX format. The maximum size is 64 TiB.</summary>
    Vhdx = 3,

    /// <summary>A VHD Set (.vhds), a disk that more than one virtual machine shares.</summary>
    VhdSet = 4,
}

/// <summary>
/// The type of a virtual hard disk. The values are the Type values of Msvm_VirtualHardDiskSettingData.
/// </summary>
public enum VirtualDiskType : ushort
{
    /// <summary>The type is not known.</summary>
    Unknown = 0,

    /// <summary>The file has the full size of the disk when it is made (VMware: preallocated).</summary>
    Fixed = 2,

    /// <summary>The file grows when the guest writes data (VMware: growable).</summary>
    Dynamic = 3,

    /// <summary>The file keeps only the changes to its parent disk, for example a snapshot disk.</summary>
    Differencing = 4,
}

/// <summary>
/// The data of one virtual hard disk file on the host.
/// </summary>
/// <param name="Path">The path of the file on the host.</param>
/// <param name="Format">The file format.</param>
/// <param name="Type">The disk type.</param>
/// <param name="MaxInternalSize">The virtual size that the guest sees, in bytes.</param>
/// <param name="FileSize">The size of the file on the host, in bytes.</param>
/// <param name="ParentPath">The parent of a differencing disk. Null for other disks.</param>
public sealed record VirtualDiskInfo(
    string Path,
    VirtualDiskFormat Format,
    VirtualDiskType Type,
    long MaxInternalSize,
    long FileSize,
    string? ParentPath)
{
    /// <summary>True when the disk is mounted on the host.</summary>
    public bool IsMounted { get; init; }

    /// <summary>The drive letters of the volumes of a mounted disk, for example "H:". Empty when not known.</summary>
    public IReadOnlyList<string> DriveLetters { get; init; } = Array.Empty<string>();

    /// <summary>The fragmentation of the file, in percent. Null when the host does not give it.</summary>
    public int? FragmentationPercent { get; init; }

    /// <summary>The block size in bytes. 0 for a fixed VHD disk, or when not known.</summary>
    public long BlockSize { get; init; }

    /// <summary>The sector size that the guest sees, in bytes. 0 when not known.</summary>
    public int LogicalSectorSize { get; init; }

    /// <summary>The physical sector size that the disk reports, in bytes. 0 when not known.</summary>
    public int PhysicalSectorSize { get; init; }

    /// <summary>The smallest virtual size that the disk can shrink to, in bytes. 0 when not known.</summary>
    public long MinInternalSize { get; init; }

    /// <summary>
    /// The text that tells why the host can read only a part of the data, for example because the parent disk is missing.
    /// Null for a good read.
    /// </summary>
    public string? ReadProblem { get; init; }
}

/// <summary>
/// A request to copy a virtual hard disk to a new file with a different format or type.
/// </summary>
/// <param name="SourcePath">The path of the disk to convert, on the host.</param>
/// <param name="TargetPath">The path of the new file, on the host. The file must not exist.</param>
/// <param name="Format">The format of the new file: VHD or VHDX.</param>
/// <param name="Type">The type of the new file: fixed or dynamic.</param>
public sealed record VirtualDiskConversion(string SourcePath, string TargetPath, VirtualDiskFormat Format, VirtualDiskType Type);

/// <summary>
/// A request to make a new virtual hard disk that no virtual machine uses.
/// </summary>
/// <param name="Path">The path of the new file, on the host. The file must not exist.</param>
/// <param name="Type">The type: fixed, dynamic or differencing. The extension of the path selects the format.</param>
/// <param name="SizeBytes">The virtual size in bytes. Not used for a differencing disk, which has the size of its parent.</param>
/// <param name="ParentPath">The parent of a differencing disk. Null for other types.</param>
public sealed record VirtualDiskCreation(string Path, VirtualDiskType Type, long SizeBytes, string? ParentPath = null);

/// <summary>
/// The result of a mount operation.
/// </summary>
/// <param name="Path">The path of the disk file on the host.</param>
/// <param name="ReadOnly">True when the guest data cannot change.</param>
/// <param name="DriveLetters">The drive letters of the volumes. Empty when the host does not give them.</param>
public sealed record VirtualDiskMount(string Path, bool ReadOnly, IReadOnlyList<string> DriveLetters);
