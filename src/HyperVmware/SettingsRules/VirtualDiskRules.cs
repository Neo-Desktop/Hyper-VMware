namespace HyperVmware.SettingsRules;

/// <summary>
/// The format of a virtual disk file. The values are the same as Msvm_VirtualHardDiskSettingData.Format.
/// </summary>
public enum VirtualDiskFormat
{
    /// <summary>The file name extension is not a virtual disk extension.</summary>
    Unknown = 0,

    /// <summary>A VHD file (.vhd). The largest size is 2040 GB.</summary>
    Vhd = 2,

    /// <summary>A VHDX file (.vhdx). The largest size is 64 TB.</summary>
    Vhdx = 3,

    /// <summary>A VHD Set file (.vhds): a shared disk that guest clusters use. The largest size is 64 TB.</summary>
    VhdSet = 4,
}

/// <summary>
/// The rules for virtual disk files and shared disks. The class does not use WPF or WMI, so the tests can run on all platforms.
/// Each Validate method gives null when the values are correct, or else the error text for the user.
/// </summary>
public static class VirtualDiskRules
{
    /// <summary>The largest size of a VHD file in gigabytes.</summary>
    public const double MaximumVhdGB = 2040;

    /// <summary>The largest size of a VHDX or VHD Set file in gigabytes (64 TB).</summary>
    public const double MaximumVhdxGB = 64 * 1024;

    /// <summary>The file dialog filter for the virtual disk files that a hard disk can use.</summary>
    public const string BrowseFilter =
        "Virtual hard disks (*.vhdx;*.vhd;*.vhds;*.avhdx;*.avhd)|*.vhdx;*.vhd;*.vhds;*.avhdx;*.avhd|VHD Set files (*.vhds)|*.vhds|All files (*.*)|*.*";

    /// <summary>
    /// Gives the format of a virtual disk file from its file name extension. The method does not read the file.
    /// A checkpoint disk (.avhd or .avhdx) has the format of its parent. A dot in a folder name is not an extension.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>The format, or <see cref="VirtualDiskFormat.Unknown"/> for another extension.</returns>
    public static VirtualDiskFormat FormatOf(string? path)
    {
        ReadOnlySpan<char> text = (path ?? string.Empty).AsSpan().TrimEnd();
        int dot = text.LastIndexOf('.');
        if (dot < 0 || dot < text.LastIndexOfAny('\\', '/'))
        {
            return VirtualDiskFormat.Unknown;
        }

        ReadOnlySpan<char> extension = text[(dot + 1)..];
        if (extension.Equals("vhdx", StringComparison.OrdinalIgnoreCase) || extension.Equals("avhdx", StringComparison.OrdinalIgnoreCase))
        {
            return VirtualDiskFormat.Vhdx;
        }

        if (extension.Equals("vhd", StringComparison.OrdinalIgnoreCase) || extension.Equals("avhd", StringComparison.OrdinalIgnoreCase))
        {
            return VirtualDiskFormat.Vhd;
        }

        return extension.Equals("vhds", StringComparison.OrdinalIgnoreCase) ? VirtualDiskFormat.VhdSet : VirtualDiskFormat.Unknown;
    }

    /// <summary>
    /// Tells if a path is a checkpoint disk (.avhd or .avhdx): a differencing disk that Hyper-V makes for a checkpoint.
    /// A drive can use a checkpoint disk, but a new disk file must not have its extension.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>True for the .avhd and .avhdx extensions.</returns>
    public static bool IsCheckpointDisk(string? path)
    {
        ReadOnlySpan<char> text = (path ?? string.Empty).AsSpan().TrimEnd();
        return text.EndsWith(".avhdx", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".avhd", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gives the largest virtual size of a format in gigabytes.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The size in gigabytes.</returns>
    public static double MaximumGB(VirtualDiskFormat format) => format == VirtualDiskFormat.Vhd ? MaximumVhdGB : MaximumVhdxGB;

    /// <summary>
    /// Checks the file path of a hard disk and the shared disk value.
    /// A shared disk (SCSI persistent reservations) must be on a SCSI controller and must use a VHDX or VHD Set file.
    /// A VHD Set file must be on a SCSI controller.
    /// A new path must have a virtual disk extension (.vhdx, .vhd, .vhds, .avhdx or .avhd).
    /// The path that the drive already uses is always accepted, because Hyper-V reads the format from the file:
    /// a virtual machine that was imported in place can use a disk file with a different extension, or with no extension.
    /// </summary>
    /// <param name="path">The file path. Empty when the drive has no file.</param>
    /// <param name="shared">True when the disk is shared.</param>
    /// <param name="onScsi">True when the drive is on a SCSI controller.</param>
    /// <param name="currentPath">The path that the drive uses on the host now. Null or empty for a new drive.</param>
    /// <returns>Null when correct, or else the error text.</returns>
    public static string? ValidateDisk(string path, bool shared, bool onScsi, string? currentPath = null)
    {
        VirtualDiskFormat format = FormatOf(path);
        bool unchanged = path.Length > 0 && string.Equals(path, currentPath?.Trim(), StringComparison.OrdinalIgnoreCase);
        if (path.Length > 0 && format == VirtualDiskFormat.Unknown && !unchanged)
        {
            return "The virtual disk file must have the extension .vhdx, .vhd, .vhds, .avhdx or .avhd.";
        }

        if (format == VirtualDiskFormat.VhdSet && !onScsi)
        {
            return "A VHD Set file (.vhds) must be on a SCSI controller.";
        }

        if (!shared)
        {
            return null;
        }

        if (!onScsi)
        {
            return "A shared disk must be on a SCSI controller.";
        }

        return format == VirtualDiskFormat.Vhd ? "A shared disk must use a VHDX or VHD Set file, not a VHD file." : null;
    }
}
