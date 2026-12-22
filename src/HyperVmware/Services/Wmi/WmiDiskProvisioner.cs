using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Makes the new virtual hard disk for one disk of a planned system. A subclass selects how:
/// <see cref="FullCopyDiskProvisioner"/> copies the data, <see cref="DifferencingDiskProvisioner"/> makes a child disk.
/// All work is on the host, through Msvm_ImageManagementService.
/// </summary>
[SupportedOSPlatform("windows")]
public abstract class WmiDiskProvisioner
{
    /// <summary>Msvm_VirtualHardDiskSettingData.Type of a dynamically expanding disk.</summary>
    protected const ushort DynamicDiskType = 3;

    /// <summary>Msvm_VirtualHardDiskSettingData.Type of a differencing disk.</summary>
    protected const ushort DifferencingDiskType = 4;

    /// <summary>Msvm_VirtualHardDiskSettingData.Format of a VHD Set (.vhds), a shared disk.</summary>
    protected const ushort VhdSetFormat = 4;

    /// <summary>
    /// Gives the progress text for one disk, for example "Copying disk 1 of 2".
    /// </summary>
    /// <param name="index">The disk number, from 0.</param>
    /// <param name="count">The number of disks.</param>
    /// <returns>The text.</returns>
    public abstract string StepText(int index, int count);

    /// <summary>
    /// Makes the new disk at <paramref name="target"/> from the disk at <paramref name="source"/>. Blocks until it is complete.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="source">The path of the source disk on the host.</param>
    /// <param name="target">The path of the new disk on the host.</param>
    /// <param name="step">The progress text.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="fromPercent">The overall percent when the disk starts.</param>
    /// <param name="toPercent">The overall percent when the disk is complete.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    public abstract void Provision(
        WmiHostSession session,
        ManagementObject images,
        string source,
        string target,
        string step,
        IProgress<VmTransferProgress>? progress,
        int fromPercent,
        int toPercent,
        CancellationToken cancellationToken);

    /// <summary>
    /// Changes the extension of a snapshot disk to the extension of a normal disk: ".avhdx" to ".vhdx" and ".avhd" to ".vhd".
    /// Hyper-V accepts all disk types with the normal extensions.
    /// </summary>
    /// <param name="extension">The extension with the dot.</param>
    /// <returns>The normal extension.</returns>
    public static string NormalExtension(string extension) =>
        extension.StartsWith(".a", StringComparison.OrdinalIgnoreCase) ? "." + extension[2..] : extension;

    /// <summary>
    /// Reads the settings of an existing disk: its type and its format.
    /// </summary>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="path">The disk path on the host.</param>
    /// <returns>The type (for example 3 for dynamic) and the format (2 VHD, 3 VHDX, 4 VHD Set; 0 when not known).</returns>
    protected static (ushort Type, ushort Format) ReadDiskInfo(ManagementObject images, string path)
    {
        ManagementBaseObject inParams = images.GetMethodParameters("GetVirtualHardDiskSettingData");
        inParams["Path"] = path;
        ManagementBaseObject result = images.InvokeMethod("GetVirtualHardDiskSettingData", inParams, null);
        string[]? embedded = result["SettingData"] is string text ? new[] { text } : null;
        return (ReadUInt16(embedded, "Type", DynamicDiskType), ReadUInt16(embedded, "Format", 0));
    }

    /// <summary>
    /// Makes the CIM-XML text of a Msvm_VirtualHardDiskSettingData.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="path">The path of the new disk.</param>
    /// <param name="type">The disk type.</param>
    /// <param name="format">The disk format, or 0 to let Hyper-V use the extension.</param>
    /// <param name="parentPath">The parent of a differencing disk, or null.</param>
    /// <param name="maxInternalSize">The virtual size in bytes, or 0 to let Hyper-V use the size of the source or the parent.</param>
    /// <returns>The settings as CIM-XML text.</returns>
    internal static string DiskSettings(WmiHostSession session, string path, ushort type, ushort format, string? parentPath, long maxInternalSize = 0)
    {
        using var diskClass = new ManagementClass(session.Scope, new ManagementPath("Msvm_VirtualHardDiskSettingData"), null);
        using ManagementObject settings = diskClass.CreateInstance();
        settings["Path"] = path;
        settings["Type"] = type;
        if (format != 0)
        {
            settings["Format"] = format;
        }

        if (parentPath is not null)
        {
            settings["ParentPath"] = parentPath;
        }

        if (maxInternalSize > 0)
        {
            settings["MaxInternalSize"] = (ulong)maxInternalSize;
        }

        return settings.GetText(TextFormat.WmiDtd20);
    }

    /// <summary>
    /// Reads one number property from embedded instances in CIM-XML form.
    /// </summary>
    /// <param name="embedded">The CIM-XML texts. Can be null.</param>
    /// <param name="name">The property name.</param>
    /// <param name="fallback">The value to use when the property is missing.</param>
    /// <returns>The value.</returns>
    private static ushort ReadUInt16(string[]? embedded, string name, ushort fallback)
    {
        IReadOnlyList<string> values = WmiText.ReadProperty(embedded, name);
        return values.Count > 0 && ushort.TryParse(values[0], out ushort value) ? value : fallback;
    }
}

/// <summary>
/// Copies a disk to a new single disk with ConvertVirtualHardDisk. A differencing disk becomes a dynamic disk,
/// because the copy has the data of all its parents. Import (Copy, Restore) and full clones use this class.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class FullCopyDiskProvisioner : WmiDiskProvisioner
{
    /// <inheritdoc />
    public override string StepText(int index, int count) => $"Copying disk {index + 1} of {count}";

    /// <inheritdoc />
    public override void Provision(
        WmiHostSession session,
        ManagementObject images,
        string source,
        string target,
        string step,
        IProgress<VmTransferProgress>? progress,
        int fromPercent,
        int toPercent,
        CancellationToken cancellationToken)
    {
        (ushort type, ushort format) = ReadDiskInfo(images, source);
        WmiMethodRunner.Invoke(
            images,
            "ConvertVirtualHardDisk",
            new Dictionary<string, object?>
            {
                ["SourcePath"] = source,
                ["VirtualDiskSettingData"] = DiskSettings(session, target, type == DifferencingDiskType ? DynamicDiskType : type, format, null),
            },
            step,
            progress,
            fromPercent,
            toPercent,
            cancellationToken);
    }
}

/// <summary>
/// Makes a differencing disk whose parent is the source disk, with CreateVirtualHardDisk. Linked clones use this class.
/// The new disk has the same format as its parent (VHD or VHDX), because Hyper-V does not accept a different format.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DifferencingDiskProvisioner : WmiDiskProvisioner
{
    /// <inheritdoc />
    public override string StepText(int index, int count) => $"Making differencing disk {index + 1} of {count}";

    /// <inheritdoc />
    public override void Provision(
        WmiHostSession session,
        ManagementObject images,
        string source,
        string target,
        string step,
        IProgress<VmTransferProgress>? progress,
        int fromPercent,
        int toPercent,
        CancellationToken cancellationToken)
    {
        (_, ushort format) = ReadDiskInfo(images, source);
        if (format == VhdSetFormat)
        {
            throw new HyperVServiceException(
                $"A linked clone cannot use the shared disk {Path.GetFileName(source)}. Make a full clone, or remove the shared disk from the source.");
        }

        WmiMethodRunner.Invoke(
            images,
            "CreateVirtualHardDisk",
            new Dictionary<string, object?>
            {
                ["VirtualDiskSettingData"] = DiskSettings(session, target, DifferencingDiskType, format, source),
            },
            step,
            progress,
            fromPercent,
            toPercent,
            cancellationToken);
    }
}
