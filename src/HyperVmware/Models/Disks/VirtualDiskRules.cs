using HyperVmware.Manage;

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

    /// <summary>The maximum virtual size of a VHDX file: 64 TiB.</summary>
    public const long MaxVhdxBytes = 64L << 40;

    /// <summary>The minimum virtual size of a new disk: 3 MiB.</summary>
    public const long MinBytes = 3L << 20;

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
    public static VirtualDiskFormat FormatOf(string? path) => (VirtualDiskFormat)(ushort)SettingsRules.VirtualDiskRules.FormatOf(path);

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
    /// Checks a request for a new disk.
    /// </summary>
    /// <param name="creation">The request.</param>
    /// <returns>Null when the request is permitted, or the problem text.</returns>
    public static string? CreateProblem(VirtualDiskCreation creation)
    {
        string path = creation.Path.Trim();
        if (path.Length == 0)
        {
            return "Type the path of the new disk file.";
        }

        // The checkpoint extensions are for the disks that Hyper-V makes.
        VirtualDiskFormat format = FormatOf(path);
        if (format is not (VirtualDiskFormat.Vhd or VirtualDiskFormat.Vhdx) || SettingsRules.VirtualDiskRules.IsCheckpointDisk(path))
        {
            return "The new disk file must have the .vhdx or .vhd extension.";
        }

        if (creation.Type == VirtualDiskType.Differencing)
        {
            return ParentPathProblem(path, creation.ParentPath);
        }

        return creation.Type is VirtualDiskType.Fixed or VirtualDiskType.Dynamic
            ? SizeProblem(creation.SizeBytes, format)
            : "Select the type of the disk.";
    }

    /// <summary>
    /// Checks a new virtual size. Hyper-V expands VHDX disks of all types, and VHD disks that are not differencing.
    /// It shrinks only VHDX disks.
    /// </summary>
    /// <param name="disk">The disk.</param>
    /// <param name="newBytes">The new virtual size in bytes.</param>
    /// <returns>Null when the size can change, or the problem text.</returns>
    public static string? ResizeProblem(VirtualDiskInfo disk, long newBytes)
    {
        if (disk.IsMounted)
        {
            return "Disconnect the disk from the host before you change its size.";
        }

        if (SettingsRules.VirtualDiskRules.IsCheckpointDisk(disk.Path))
        {
            return "This is a snapshot disk. Delete the snapshots before you change the size.";
        }

        if (disk.Format is not (VirtualDiskFormat.Vhd or VirtualDiskFormat.Vhdx) || disk.Type == VirtualDiskType.Unknown)
        {
            return "The size of this disk cannot change here.";
        }

        if (SizeProblem(newBytes, disk.Format) is { } size)
        {
            return size;
        }

        if (newBytes == disk.MaxInternalSize)
        {
            return "Type a size that is different from the size of the disk.";
        }

        if (newBytes > disk.MaxInternalSize)
        {
            return disk is { Format: VirtualDiskFormat.Vhd, Type: VirtualDiskType.Differencing }
                ? "A differencing VHD disk cannot expand. Convert it to a VHDX disk."
                : null;
        }

        if (disk.Format == VirtualDiskFormat.Vhd)
        {
            return "A VHD disk cannot shrink. Convert it to a VHDX disk.";
        }

        return newBytes < disk.MinInternalSize
            ? $"The disk can shrink to {Math.Ceiling(disk.MinInternalSize * 100.0 / (1L << 30)) / 100:0.##} GB. To shrink it more, make its last partition smaller in the guest first."
            : null;
    }

    /// <summary>
    /// Checks if a disk can be merged into its parent.
    /// </summary>
    /// <param name="disk">The child disk.</param>
    /// <returns>Null when the disk can be merged, or the problem text.</returns>
    public static string? MergeProblem(VirtualDiskInfo disk) =>
        disk.Type != VirtualDiskType.Differencing || disk.ParentPath is null ? "Only a differencing disk can merge into its parent."
        : disk.IsMounted ? "Disconnect the disk from the host before you merge it."
        : null;

    /// <summary>
    /// Checks the new parent of a differencing disk by the paths only, because the host can fail to read the disk without its parent.
    /// </summary>
    /// <param name="path">The differencing disk.</param>
    /// <param name="parentPath">The new parent.</param>
    /// <returns>Null when the paths are correct, or the problem text.</returns>
    public static string? ParentPathProblem(string path, string? parentPath)
    {
        string parent = parentPath?.Trim() ?? string.Empty;
        if (parent.Length == 0)
        {
            return "Type the path of the parent disk.";
        }

        if (string.Equals(parent, path.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return "The parent disk must be a different file.";
        }

        return FormatOf(parent) == FormatOf(path)
            ? null
            : "The parent disk must have the same format as the differencing disk: VHD with VHD, VHDX with VHDX.";
    }

    /// <summary>
    /// Checks that no child disk depends on the data or the size of a disk.
    /// </summary>
    /// <param name="use">The virtual machines that use the disk.</param>
    /// <returns>Null when no virtual machine uses the disk as a parent, or the problem text.</returns>
    public static string? ParentUseProblem(VirtualDiskUse use) =>
        use.AsParent.Count == 0
            ? null
            : $"A snapshot or a linked clone needs this disk as its parent ({VirtualDiskUse.Names(use.AsParent)}). A change to it would damage the child disks.";

    /// <summary>
    /// Checks that no virtual machine uses the two disks of a merge. After a merge the child file is not valid,
    /// and all the other children of the parent are damaged.
    /// </summary>
    /// <param name="child">The virtual machines that use the child disk.</param>
    /// <param name="parent">The virtual machines that use the parent disk.</param>
    /// <returns>Null when the merge is safe, or the problem text.</returns>
    public static string? MergeUseProblem(VirtualDiskUse child, VirtualDiskUse parent)
    {
        List<DiskUser> users = child.Direct.Concat(child.AsParent).Concat(parent.Direct).Concat(parent.AsParent).DistinctBy(u => u.Id).ToList();
        return users.Count == 0
            ? null
            : $"A virtual machine uses the disk or its parent ({VirtualDiskUse.Names(users)}). For a snapshot, delete it in the Snapshot Manager. For a linked clone, convert the disk to a new file.";
    }

    /// <summary>
    /// Checks a virtual size against the limits of a format.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <param name="format">The format.</param>
    /// <returns>Null when the size is correct, or the problem text.</returns>
    private static string? SizeProblem(long bytes, VirtualDiskFormat format) =>
        bytes < MinBytes ? "Type a disk size in GB."
        : format == VirtualDiskFormat.Vhd && bytes > MaxVhdBytes ? "The maximum size of a VHD file is 2040 GB. Use the VHDX format."
        : bytes > MaxVhdxBytes ? "The maximum size of a VHDX file is 64 TB."
        : null;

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
