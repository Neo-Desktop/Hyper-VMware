using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Manage;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Manage;

/// <summary>
/// Renames and deletes Hyper-V virtual machines through WMI (namespace root\virtualization\v2).
/// Rename sets ElementName with Msvm_VirtualSystemManagementService.ModifySystemSettings.
/// Delete reads the disks of the virtual machine and of its snapshots, removes the virtual machine with DestroySystem,
/// then deletes the disks that no other virtual machine needs (see <see cref="VmDiskCleanupPlan"/>).
/// All the work runs on a background thread. Each operation uses its own connection, so that operations can run at the same time.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiVmManageService : VmManageServiceBase
{
    /// <summary>The number of attempts to delete a disk. Hyper-V can keep a disk open for a short time after DestroySystem.</summary>
    private const int DeleteAttempts = 3;

    /// <summary>The time between two attempts to delete a disk.</summary>
    private static readonly TimeSpan DeleteRetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly HostConnection _connection;

    /// <summary>
    /// Makes the service for one host. The service connects when it does an operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmManageService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task RenameCoreAsync(string vmId, string name, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            var session = new WmiHostSession(_connection);
            using ManagementObject system = session.GetVirtualMachine(vmId);
            using ManagementObject settings = session.GetSystemSettings(system);
            using ManagementObject service = session.GetSingleton("Msvm_VirtualSystemManagementService");
            settings["ElementName"] = name;
            WmiMethodRunner.Invoke(
                service,
                "ModifySystemSettings",
                new Dictionary<string, object?> { ["SystemSettings"] = settings.GetText(TextFormat.WmiDtd20) },
                "Rename the virtual machine",
                null,
                0,
                100,
                cancellationToken).Dispose();
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<string> UpgradeCoreAsync(string vmId, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            var session = new WmiHostSession(_connection);
            using ManagementObject system = session.GetVirtualMachine(vmId);
            using (ManagementObject settings = session.GetSystemSettings(system))
            using (ManagementObject service = session.GetSingleton("Msvm_VirtualSystemManagementService"))
            {
                WmiMethodRunner.Invoke(
                    service,
                    "UpgradeSystemVersion",
                    new Dictionary<string, object?>
                    {
                        ["ComputerSystem"] = system.Path.Path,
                        ["UpgradeSettingData"] = settings.GetText(TextFormat.WmiDtd20),
                    },
                    "Upgrade the configuration version",
                    null,
                    0,
                    100,
                    cancellationToken).Dispose();
            }

            // Read the settings again: the host gives the new version.
            using ManagementObject upgraded = session.GetSystemSettings(system);
            return upgraded["Version"] as string ?? string.Empty;
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<VmDeleteResult> DeleteCoreAsync(string vmId, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            var session = new WmiHostSession(_connection);
            using ManagementObject system = session.GetVirtualMachine(vmId);
            VmDiskCleanupPlan plan = PlanDiskCleanup(session, vmId);

            cancellationToken.ThrowIfCancellationRequested();
            using (ManagementObject service = session.GetSingleton("Msvm_VirtualSystemManagementService"))
            {
                // After this call the operation does not stop: a half-deleted virtual machine is worse than a slow one.
                WmiMethodRunner.Invoke(
                    service,
                    "DestroySystem",
                    new Dictionary<string, object?> { ["AffectedSystem"] = system.Path.Path },
                    "Remove the virtual machine",
                    null,
                    0,
                    100,
                    CancellationToken.None).Dispose();
            }

            var deleted = new List<string>();
            var failed = new List<string>();
            foreach (string disk in plan.Delete)
            {
                (TryDelete(session, disk) ? deleted : failed).Add(disk);
            }

            return new VmDeleteResult(deleted, plan.Keep, failed);
        }, cancellationToken);

    /// <summary>
    /// Reads the disks of the virtual machine, of its snapshots and of all the other virtual machines on the host,
    /// and makes the delete plan.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The plan.</returns>
    private static VmDiskCleanupPlan PlanDiskCleanup(WmiHostSession session, string vmId)
    {
        // The current settings and each snapshot have the GUID of the virtual machine in VirtualSystemIdentifier.
        var ownIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ownDisks = new List<string>();
        foreach (ManagementObject settings in session.Query(
            $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemIdentifier = {WmiText.Quote(vmId)}"))
        {
            using (settings)
            {
                foreach (ManagementObject disk in session.GetResourceSettings(settings, "Msvm_StorageAllocationSettingData"))
                {
                    using (disk)
                    {
                        if (DiskPath(disk) is { } path)
                        {
                            ownIds.Add((string)disk["InstanceID"]);
                            ownDisks.Add(path);
                        }
                    }
                }
            }
        }

        var otherDisks = new List<string>();
        foreach (ManagementObject disk in session.Query(
            $"SELECT InstanceID, HostResource, ResourceType FROM Msvm_StorageAllocationSettingData WHERE ResourceType = {WmiHostSession.LogicalDiskResourceType}"))
        {
            using (disk)
            {
                if (!ownIds.Contains((string)disk["InstanceID"]) && DiskPath(disk) is { } path)
                {
                    otherDisks.Add(path);
                }
            }
        }

        if (ownDisks.Count == 0)
        {
            return VmDiskCleanupPlan.Create(ownDisks, otherDisks, _ => null);
        }

        using ManagementObject images = session.GetSingleton("Msvm_ImageManagementService");
        return VmDiskCleanupPlan.Create(ownDisks, otherDisks, path => ReadParent(images, path));
    }

    /// <summary>
    /// Gives the file path of a virtual hard disk setting, or null for a setting that is not a disk file
    /// (for example a DVD image or a physical disk).
    /// </summary>
    /// <param name="disk">The Msvm_StorageAllocationSettingData.</param>
    /// <returns>The file path, or null.</returns>
    private static string? DiskPath(ManagementBaseObject disk)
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
    /// Reads the parent of a differencing disk with Msvm_ImageManagementService.GetVirtualHardDiskSettingData.
    /// </summary>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="path">The disk path on the host.</param>
    /// <returns>The parent path, or null for a disk without a parent or a disk that the host cannot read.</returns>
    private static string? ReadParent(ManagementObject images, string path)
    {
        try
        {
            using ManagementBaseObject output = WmiMethodRunner.Invoke(
                images,
                "GetVirtualHardDiskSettingData",
                new Dictionary<string, object?> { ["Path"] = path },
                "Read the disk",
                null,
                0,
                0,
                CancellationToken.None);
            string? parent = output["SettingData"] is string text ? WmiText.ReadProperty(new[] { text }, "ParentPath").FirstOrDefault() : null;
            return string.IsNullOrWhiteSpace(parent) ? null : parent;
        }
        catch (Exception ex) when (ex is HyperVServiceException or ManagementException or System.Runtime.InteropServices.COMException)
        {
            // A disk that is not there has no parent to keep.
            return null;
        }
    }

    /// <summary>
    /// Deletes one disk file. The method tries again a short time later when the file is in use.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="path">The disk path on the host.</param>
    /// <returns>True when the file is not there after the call.</returns>
    private static bool TryDelete(WmiHostSession session, string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                session.DeleteHostFile(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ManagementException
                or System.Runtime.InteropServices.COMException)
            {
                if (attempt >= DeleteAttempts)
                {
                    return false;
                }

                Thread.Sleep(DeleteRetryDelay);
            }
        }
    }
}
