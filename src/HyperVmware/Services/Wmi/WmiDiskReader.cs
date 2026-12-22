using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HyperVmware.Manage;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Reads the disk files that the virtual machines of a host use, and the parents of these files.
/// Delete from Disk, import and the disk utilities use this class.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiDiskReader
{
    /// <summary>The VirtualSystemType of the current settings of a virtual machine. A snapshot has a different type.</summary>
    private const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";

    /// <summary>
    /// Gives the file path of a virtual hard disk setting, or null for a setting that is not a disk file
    /// (for example a DVD image or a physical disk).
    /// </summary>
    /// <param name="disk">The Msvm_StorageAllocationSettingData.</param>
    /// <returns>The file path, or null.</returns>
    public static string? DiskPath(ManagementBaseObject disk)
    {
        if (WmiSession.ToUInt16(disk["ResourceType"]) != WmiHostSession.LogicalDiskResourceType
            || disk["HostResource"] is not string[] { Length: > 0 } paths)
        {
            return null;
        }

        string path = paths[0];
        bool isFile = path.Length > 2 && (path[1] == ':' || path.StartsWith(@"\\", StringComparison.Ordinal));
        return isFile ? path : null;
    }

    /// <summary>
    /// Reads the parent of a disk with Msvm_ImageManagementService.GetVirtualHardDiskSettingData.
    /// </summary>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="path">The disk path on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The parent path, or null for a disk without a parent.</returns>
    /// <exception cref="HyperVServiceException">The host cannot read the disk.</exception>
    public static string? ReadParent(ManagementObject images, string path, CancellationToken cancellationToken)
    {
        using ManagementBaseObject output = WmiMethodRunner.Invoke(
            images,
            "GetVirtualHardDiskSettingData",
            new Dictionary<string, object?> { ["Path"] = path },
            $"Reading the disk {path}",
            null,
            0,
            0,
            cancellationToken);
        string? parent = output["SettingData"] is string text ? WmiText.ReadProperty(new[] { text }, "ParentPath").FirstOrDefault() : null;
        return string.IsNullOrWhiteSpace(parent) ? null : parent;
    }

    /// <summary>
    /// Reads the parent of a disk that can be missing.
    /// </summary>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="path">The disk path on the host.</param>
    /// <returns>The parent path, or null for a disk without a parent or a disk that the host cannot read.</returns>
    public static string? TryReadParent(ManagementObject images, string path)
    {
        try
        {
            return ReadParent(images, path, CancellationToken.None);
        }
        catch (Exception ex) when (ex is HyperVServiceException or ManagementException or COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the disks of all the virtual machines and snapshots of the host.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <returns>The disks, with the virtual machine of each one.</returns>
    public static List<VmDiskReference> ReadReferences(WmiHostSession session)
    {
        // The InstanceID of a disk starts with the InstanceID of its settings: the current settings or a snapshot.
        var vmOfSettings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject settings in session.Query(
            "SELECT InstanceID, VirtualSystemIdentifier, VirtualSystemType, ElementName FROM Msvm_VirtualSystemSettingData"))
        {
            using (settings)
            {
                if (settings["InstanceID"] is string id && settings["VirtualSystemIdentifier"] is string vmId)
                {
                    vmOfSettings[id] = vmId;
                    if (settings["VirtualSystemType"] as string == RealizedSystemType)
                    {
                        names[vmId] = settings["ElementName"] as string ?? vmId;
                    }
                }
            }
        }

        var references = new List<VmDiskReference>();
        foreach (ManagementObject disk in session.Query(
            $"SELECT InstanceID, HostResource, ResourceType FROM Msvm_StorageAllocationSettingData WHERE ResourceType = {WmiHostSession.LogicalDiskResourceType}"))
        {
            using (disk)
            {
                if (DiskPath(disk) is { } path)
                {
                    // Keep a disk whose virtual machine is not known. It is not safe to call it unused.
                    string settingsId = ((string)disk["InstanceID"]).Split('\\')[0];
                    string vmId = vmOfSettings.GetValueOrDefault(settingsId, settingsId);
                    references.Add(new VmDiskReference(new DiskUser(vmId, names.GetValueOrDefault(vmId, "another virtual machine")), path));
                }
            }
        }

        return references;
    }
}
