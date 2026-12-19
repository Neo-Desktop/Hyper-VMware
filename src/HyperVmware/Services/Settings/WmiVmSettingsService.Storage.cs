using System.Management;
using HyperVmware.Models.Settings;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// This part of the class reads the storage devices that are not virtual disk files: physical (pass-through) disks
/// of the host and the key storage drive of a generation 1 virtual machine.
/// </summary>
public sealed partial class WmiVmSettingsService
{
    /// <summary>The resource subtype of a drive that uses a physical disk of the host.</summary>
    private const string PhysicalDiskType = "Microsoft:Hyper-V:Physical Disk Drive";

    /// <summary>
    /// The query for the default key storage drive. The name of the resource subtype is not in the public documentation,
    /// so the query finds it with a pattern. A host without key storage drives gives no object.
    /// </summary>
    private const string KeyStorageDefaultQuery =
        "SELECT * FROM Msvm_ResourceAllocationSettingData WHERE InstanceID LIKE '%Default' AND ResourceSubType LIKE '%Key%Storage%'";

    /// <summary>
    /// Tells if a resource subtype is the subtype of a key storage drive. The method ignores spaces and letter case.
    /// </summary>
    /// <param name="subType">The ResourceSubType value.</param>
    /// <returns>True for a key storage drive.</returns>
    private static bool IsKeyStorageType(string subType) =>
        subType.Length > 0 && subType.Replace(" ", string.Empty, StringComparison.Ordinal).Contains("KeyStorage", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells if the host can add a key storage drive. Only a generation 1 virtual machine can have one.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="generation">The generation of the virtual machine.</param>
    /// <returns>True when the host has a default key storage drive.</returns>
    private static bool ReadKeyStorageSupport(ManagementScope scope, int generation)
    {
        if (generation != 1)
        {
            return false;
        }

        List<ManagementObject> found = QueryOptional(scope, KeyStorageDefaultQuery);
        foreach (ManagementObject item in found)
        {
            item.Dispose();
        }

        return found.Count > 0;
    }

    /// <summary>
    /// Reads the physical disks of the host that a virtual machine can use as pass-through disks.
    /// Hyper-V gives an Msvm_DiskDrive object with a disk number for each offline disk of the host.
    /// The method leaves out the disks that other virtual machines use.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="vmId">The GUID of the virtual machine.</param>
    /// <returns>The disks, sorted by disk number.</returns>
    private static List<HostPhysicalDisk> ReadHostPhysicalDisks(ManagementScope scope, string vmId)
    {
        List<ManagementObject> found = QueryOptional(scope, "SELECT * FROM Msvm_DiskDrive");
        if (found.Count == 0)
        {
            return new List<HostPhysicalDisk>();
        }

        // The disks that other virtual machines (or their snapshots) use. Two virtual machines cannot use one physical disk.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject drive in QueryOptional(
            scope, $"SELECT InstanceID, HostResource FROM Msvm_ResourceAllocationSettingData WHERE ResourceSubType = '{PhysicalDiskType}'"))
        {
            using (drive)
            {
                string host = ReadFirst(drive, "HostResource");
                if (host.Length > 0 && !ReadString(drive, "InstanceID").Contains(vmId, StringComparison.OrdinalIgnoreCase))
                {
                    used.Add(SafeRelativePath(host));
                }
            }
        }

        var disks = new List<HostPhysicalDisk>();
        foreach (ManagementObject disk in found)
        {
            using (disk)
            {
                // The disk drives of virtual machines have the virtual machine GUID as the system name. They are not host disks.
                if (Read(disk, "DriveNumber") is null
                    || Guid.TryParse(ReadString(disk, "SystemName"), out _)
                    || used.Contains(disk.Path.RelativePath))
                {
                    continue;
                }

                disks.Add(new HostPhysicalDisk(disk.Path.Path, (int)ReadLong(disk, "DriveNumber"), ReadString(disk, "ElementName")));
            }
        }

        disks.Sort((a, b) => a.Number.CompareTo(b.Number));
        return disks;
    }
}
