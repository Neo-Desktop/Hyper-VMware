namespace HyperVmware.Models.Disks;

/// <summary>
/// The rules of the disk utilities: which operations a disk accepts, the file extensions and the texts.
/// The view model and the services use the same rules, so that the dialog and the host give the same answers.
/// Each check gives null when the operation is permitted, or the text that tells the user why it is not.
/// </summary>
public static class VirtualDiskRules
{
    /// <summary>The maximum virtual size of a VHD file: 2040 GiB.</summary>
    public const long MaxVhdBytes = 2040L << 30;

    /// <summary>The path separators of Windows and of other systems.</summary>
    private static readonly char[] Separators = { '\\', '/' };

    /// <summary>The suffixes that <see cref="SuggestTargetPath"/> adds and replaces.</summary>
    private static readonly string[] TypeSuffixes = { "-fixed", "-dynamic" };

    /// <summary>
    /// Gives the file extension of a format, with the dot.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>".vhd", ".vhdx" or ".vhds".</returns>
    public static string Extension(VirtualDiskFormat format) => format switch
    {
        VirtualDiskFormat.Vhd => ".vhd",
        VirtualDiskFormat.VhdSet => ".vhds",
        _ => ".vhdx",
    };

    /// <summary>
    /// Finds the format of a disk file from its extension. Snapshot disks (.avhd and .avhdx) have the format of their parent.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>The format, or <see cref="VirtualDiskFormat.Unknown"/> for a different extension.</returns>
    public static VirtualDiskFormat FormatOf(string? path)
    {
        string extension = ExtensionOf(path ?? string.Empty).ToLowerInvariant();
        return extension switch
        {
            ".vhd" or ".avhd" => VirtualDiskFormat.Vhd,
            ".vhdx" or ".avhdx" => VirtualDiskFormat.Vhdx,
            ".vhds" => VirtualDiskFormat.VhdSet,
            _ => VirtualDiskFormat.Unknown,
        };
    }

    /// <summary>
    /// Gives the name of a format for the dialog, for example "VHDX".
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The name.</returns>
    public static string FormatName(VirtualDiskFormat format) => format switch
    {
        VirtualDiskFormat.Vhd => "VHD",
        VirtualDiskFormat.Vhdx => "VHDX",
        VirtualDiskFormat.VhdSet => "VHD Set (shared disk)",
        _ => "Unknown",
    };

    /// <summary>
    /// Gives the name of a type for the dialog, with the VMware name, for example "Dynamically expanding (growable)".
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string TypeName(VirtualDiskType type) => type switch
    {
        VirtualDiskType.Fixed => "Fixed size (preallocated)",
        VirtualDiskType.Dynamic => "Dynamically expanding (growable)",
        VirtualDiskType.Differencing => "Differencing (snapshot or linked clone)",
        _ => "Unknown",
    };

    /// <summary>
    /// Checks the power state of the virtual machine. The utilities change or lock the disk file,
    /// so the virtual machine must be off. A suspended virtual machine has data for the disk in its saved state.
    /// </summary>
    /// <param name="state">The power state of the virtual machine that uses the disk.</param>
    /// <returns>Null when the state is off, or the problem text.</returns>
    public static string? StateProblem(VmState state) =>
        state == VmState.Off
            ? null
            : "Power off the virtual machine to use the disk utilities. Shut down the guest: a suspended virtual machine also uses its disks.";

    /// <summary>
    /// Checks if a disk can be compacted. Hyper-V compacts dynamic and differencing disks, and fixed VHDX disks (it gives unused blocks back to the host storage).
    /// </summary>
    /// <param name="disk">The disk.</param>
    /// <returns>Null when the disk can be compacted, or the problem text.</returns>
    public static string? CompactProblem(VirtualDiskInfo disk)
    {
        if (disk.IsMounted)
        {
            return "Disconnect the disk from the host before you compact it.";
        }

        return (disk.Format, disk.Type) switch
        {
            (VirtualDiskFormat.VhdSet, _) => "A shared disk (VHD Set) cannot be compacted.",
            (VirtualDiskFormat.Vhd, VirtualDiskType.Fixed) => "A fixed size VHD disk cannot be compacted. Convert it to a dynamically expanding disk.",
            (_, VirtualDiskType.Unknown) => "The type of the disk is not known.",
            _ => null,
        };
    }

    /// <summary>
    /// Checks if a disk can be mounted on the host.
    /// </summary>
    /// <param name="disk">The disk.</param>
    /// <returns>Null when the disk can be mounted, or the problem text.</returns>
    public static string? MountProblem(VirtualDiskInfo disk) =>
        disk.IsMounted ? "The disk is already mounted on the host."
        : disk.Format == VirtualDiskFormat.VhdSet ? "A shared disk (VHD Set) cannot be mounted on the host."
        : null;

    /// <summary>
    /// Checks a conversion request.
    /// </summary>
    /// <param name="disk">The source disk.</param>
    /// <param name="conversion">The request.</param>
    /// <returns>Null when the conversion is permitted, or the problem text.</returns>
    public static string? ConvertProblem(VirtualDiskInfo disk, VirtualDiskConversion conversion)
    {
        if (disk.IsMounted)
        {
            return "Disconnect the disk from the host before you convert it.";
        }

        if (disk.Format == VirtualDiskFormat.VhdSet)
        {
            return "A shared disk (VHD Set) cannot be converted.";
        }

        if (conversion.Format is not (VirtualDiskFormat.Vhd or VirtualDiskFormat.Vhdx))
        {
            return "Select the VHD or the VHDX format.";
        }

        if (conversion.Type is not (VirtualDiskType.Fixed or VirtualDiskType.Dynamic))
        {
            return "Select a fixed size or a dynamically expanding disk.";
        }

        string target = conversion.TargetPath.Trim();
        if (target.Length == 0)
        {
            return "Type the path of the new disk file.";
        }

        if (!string.Equals(ExtensionOf(target), Extension(conversion.Format), StringComparison.OrdinalIgnoreCase))
        {
            return $"The new disk file must have the {Extension(conversion.Format)} extension.";
        }

        if (string.Equals(target, conversion.SourcePath.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return "The new disk file must be a different file.";
        }

        if (conversion.Format == VirtualDiskFormat.Vhd && disk.MaxInternalSize > MaxVhdBytes)
        {
            return "The disk is larger than 2040 GB, the maximum size of a VHD file. Use the VHDX format.";
        }

        if (disk.Format == conversion.Format && disk.Type == conversion.Type)
        {
            return "The disk already has this format and type.";
        }

        return null;
    }

    /// <summary>
    /// Checks if the virtual machine can use the converted disk in place of the source disk.
    /// A differencing disk is a part of a snapshot tree or a linked clone. Its replacement would disconnect the snapshots.
    /// </summary>
    /// <param name="disk">The source disk.</param>
    /// <returns>Null when the replacement is permitted, or the problem text.</returns>
    public static string? ReplaceProblem(VirtualDiskInfo disk) =>
        disk.Type == VirtualDiskType.Differencing
            ? "The disk is a snapshot or linked clone disk. Delete the snapshots before you replace it, or keep the new file as a copy."
            : null;

    /// <summary>
    /// Gives the conversion that the dialog proposes first for a disk: a VHD disk goes to VHDX with the same type,
    /// and a VHDX disk changes its type (dynamic to fixed, fixed to dynamic). A differencing disk becomes a dynamic disk.
    /// </summary>
    /// <param name="disk">The source disk.</param>
    /// <returns>The format and the type of the proposed new file.</returns>
    public static (VirtualDiskFormat Format, VirtualDiskType Type) DefaultConversion(VirtualDiskInfo disk)
    {
        VirtualDiskType sameType = disk.Type == VirtualDiskType.Fixed ? VirtualDiskType.Fixed : VirtualDiskType.Dynamic;
        return disk.Format == VirtualDiskFormat.Vhd
            ? (VirtualDiskFormat.Vhdx, sameType)
            : (VirtualDiskFormat.Vhdx, disk.Type == VirtualDiskType.Dynamic ? VirtualDiskType.Fixed : VirtualDiskType.Dynamic);
    }

    /// <summary>
    /// Makes a name for the converted file in the folder of the source file, for example
    /// "D:\VMs\web01-fixed.vhdx" for "D:\VMs\web01.vhd". A "-fixed" or "-dynamic" suffix of the source is replaced.
    /// </summary>
    /// <param name="sourcePath">The path of the source disk.</param>
    /// <param name="format">The format of the new file.</param>
    /// <param name="type">The type of the new file.</param>
    /// <returns>The path of the new file.</returns>
    public static string SuggestTargetPath(string sourcePath, VirtualDiskFormat format, VirtualDiskType type)
    {
        int slash = sourcePath.LastIndexOfAny(Separators);
        string folder = sourcePath[..(slash + 1)];
        string name = sourcePath[(slash + 1)..];
        string extension = ExtensionOf(name);
        string stem = name[..(name.Length - extension.Length)];
        foreach (string suffix in TypeSuffixes)
        {
            if (stem.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                stem = stem[..^suffix.Length];
                break;
            }
        }

        string newSuffix = type == VirtualDiskType.Fixed ? "-fixed" : "-dynamic";
        return folder + stem + newSuffix + Extension(format);
    }

    /// <summary>
    /// Gives the extension of a file name, with the dot. A dot in a folder name is not an extension.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The extension, or an empty text.</returns>
    private static string ExtensionOf(string path)
    {
        int dot = path.LastIndexOf('.');
        return dot > path.LastIndexOfAny(Separators) ? path[dot..] : string.Empty;
    }
}
