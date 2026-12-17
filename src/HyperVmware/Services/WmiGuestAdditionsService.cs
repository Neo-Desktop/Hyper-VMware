using System.IO;
using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services;

/// <summary>
/// Puts the Guest Additions CD into a Hyper-V virtual machine through WMI.
/// </summary>
/// <remarks>
/// When the host has C:\Windows\System32\vmguest.iso (Windows Server 2012 R2 and older), the service adds
/// its integration services for older Windows to the image.
/// The image must be on a disk of the host. For the local host, the service writes it to
/// %ProgramData%\Hyper-VMware\GuestAdditions. For a remote host, the service copies it to the
/// same folder through the administrative share \\HOST\C$.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiGuestAdditionsService : GuestAdditionsServiceBase
{
    private const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";
    private const string DvdDriveType = "Microsoft:Hyper-V:Synthetic DVD Drive";
    private const string DvdDiskType = "Microsoft:Hyper-V:Virtual CD/DVD Disk";
    private const string IdeControllerType = "Microsoft:Hyper-V:Emulated IDE Controller";
    private const string ScsiControllerType = "Microsoft:Hyper-V:Synthetic SCSI Controller";

    /// <summary>The image folder on a remote host, as a local path of that host.</summary>
    private const string RemoteHostDirectory = @"C:\ProgramData\Hyper-VMware\GuestAdditions";

    private readonly HostConnection _connection;
    private readonly object _scopeLock = new();
    private ManagementScope? _scope;

    /// <summary>
    /// Makes a service for one host. The service connects at the first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials to use.</param>
    public WmiGuestAdditionsService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <summary>The host name for messages.</summary>
    private string HostDisplayName => _connection.IsLocal ? Environment.MachineName : _connection.Host;

    /// <summary>The connected WMI scope. The property connects at the first use.</summary>
    private ManagementScope Scope
    {
        get
        {
            lock (_scopeLock)
            {
                return _scope ??= WmiHost.Connect(_connection, HostDisplayName);
            }
        }
    }

    /// <inheritdoc />
    protected override IEnumerable<string> GetLegacyIsoCandidates()
    {
        foreach (string candidate in base.GetLegacyIsoCandidates())
        {
            yield return candidate;
        }

        yield return _connection.IsLocal
            ? Path.Combine(Environment.SystemDirectory, "vmguest.iso")
            : $@"\\{_connection.Host}\ADMIN$\System32\vmguest.iso";
    }

    /// <inheritdoc />
    protected override string StageImage()
    {
        if (_connection.IsLocal)
        {
            string shared = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Hyper-VMware", "GuestAdditions");
            return BuildImage(shared);
        }

        string local = BuildImage(LocalCacheDirectory);
        string hostPath = Path.Combine(RemoteHostDirectory, Image.FileName);
        string uncDirectory = $@"\\{_connection.Host}\{RemoteHostDirectory.Replace(":", "$", StringComparison.Ordinal)}";
        string uncPath = Path.Combine(uncDirectory, Image.FileName);

        try
        {
            if (!File.Exists(uncPath))
            {
                Directory.CreateDirectory(uncDirectory);
                string temporary = uncPath + ".tmp";
                File.Copy(local, temporary, overwrite: true);
                File.Move(temporary, uncPath, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HyperVServiceException(
                $"Cannot copy the Guest Additions image to {HostDisplayName}: {ex.Message}{Environment.NewLine}"
                + $"Copy \"{local}\" to \"{hostPath}\" on the host, then try again.", ex);
        }

        return hostPath;
    }

    /// <inheritdoc />
    protected override string? ReadInsertedMedia(string vmId)
    {
        return Run("Read the DVD drive", () =>
        {
            using ManagementObject settings = GetSystemSettings(vmId);
            foreach (ManagementObject disk in GetResources(settings, "Msvm_StorageAllocationSettingData", DvdDiskType))
            {
                if (disk["HostResource"] is string[] { Length: > 0 } paths && !string.IsNullOrEmpty(paths[0]))
                {
                    return paths[0];
                }
            }

            return null;
        });
    }

    /// <inheritdoc />
    protected override bool InsertDisc(string vmId, string hostIsoPath)
    {
        return Run("Insert the Guest Additions CD", () =>
        {
            ManagementScope scope = Scope;
            using ManagementObject settings = GetSystemSettings(vmId);
            using ManagementObject service = WmiHost.GetManagementService(scope);

            List<ManagementObject> resources = GetResources(settings, "Msvm_ResourceAllocationSettingData", null);
            List<ManagementObject> disks = GetResources(settings, "Msvm_StorageAllocationSettingData", DvdDiskType);
            var drives = resources.Where(r => IsSubType(r, DvdDriveType)).ToList();

            bool added = false;
            ManagementObject? drive = ChooseDrive(drives, disks);
            if (drive is null)
            {
                drive = AddDvdDrive(scope, service, settings, resources);
                added = true;
            }

            string driveKey = WmiHost.PathKey(drive.Path.Path);
            ManagementObject? disk = disks.FirstOrDefault(d => ParentKey(d) == driveKey);

            if (disk is not null)
            {
                disk["HostResource"] = new[] { hostIsoPath };
                WmiHost.InvokeAndWait(scope, service, "ModifyResourceSettings",
                    input => input["ResourceSettings"] = new[] { disk.GetText(TextFormat.WmiDtd20) },
                    "Change the disc in the DVD drive");
            }
            else
            {
                using ManagementObject newDisk = WmiHost.GetDefaultSettings(scope, DvdDiskType);
                newDisk["Parent"] = drive.Path.Path;
                newDisk["HostResource"] = new[] { hostIsoPath };
                WmiHost.InvokeAndWait(scope, service, "AddResourceSettings",
                    input =>
                    {
                        input["AffectedConfiguration"] = settings.Path.Path;
                        input["ResourceSettings"] = new[] { newDisk.GetText(TextFormat.WmiDtd20) };
                    },
                    "Insert the disc into the DVD drive");
            }

            return added;
        });
    }

    /// <summary>
    /// Selects the DVD drive for the Guest Additions CD. The order of preference is: the drive that
    /// has a Guest Additions CD, then an empty drive, then the first drive.
    /// </summary>
    /// <param name="drives">The DVD drives of the virtual machine.</param>
    /// <param name="disks">The discs in the DVD drives.</param>
    /// <returns>The drive, or null when the virtual machine has no DVD drive.</returns>
    private static ManagementObject? ChooseDrive(List<ManagementObject> drives, List<ManagementObject> disks)
    {
        if (drives.Count == 0)
        {
            return null;
        }

        var media = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (ManagementObject disk in disks)
        {
            media[ParentKey(disk)] = (disk["HostResource"] as string[])?.FirstOrDefault();
        }

        string? MediaOf(ManagementObject drive) => media.GetValueOrDefault(WmiHost.PathKey(drive.Path.Path));

        return drives.FirstOrDefault(d => IsGuestAdditionsMedia(MediaOf(d)))
            ?? drives.FirstOrDefault(d => string.IsNullOrEmpty(MediaOf(d)))
            ?? drives[0];
    }

    /// <summary>
    /// Adds a DVD drive to the first free slot of a controller. Generation 1 uses the IDE controllers
    /// (two slots each). Generation 2 uses the SCSI controllers (64 slots each).
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="service">The management service.</param>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="resources">All resource settings of the virtual machine.</param>
    /// <returns>The settings of the new DVD drive.</returns>
    /// <exception cref="HyperVServiceException">No slot is free, or Hyper-V refused the change.</exception>
    private static ManagementObject AddDvdDrive(
        ManagementScope scope, ManagementObject service, ManagementObject settings, List<ManagementObject> resources)
    {
        bool generation2 = (settings["VirtualSystemSubType"] as string ?? string.Empty).EndsWith(":2", StringComparison.Ordinal);
        string controllerType = generation2 ? ScsiControllerType : IdeControllerType;
        int slots = generation2 ? 64 : 2;

        var used = resources
            .Where(r => r["Parent"] is string)
            .Select(r => (Parent: ParentKey(r), Address: r["AddressOnParent"] as string ?? string.Empty))
            .ToHashSet();

        foreach (ManagementObject controller in resources.Where(r => IsSubType(r, controllerType)))
        {
            string controllerKey = WmiHost.PathKey(controller.Path.Path);
            for (int slot = 0; slot < slots; slot++)
            {
                string address = slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (used.Contains((controllerKey, address)))
                {
                    continue;
                }

                using ManagementObject drive = WmiHost.GetDefaultSettings(scope, DvdDriveType);
                drive["Parent"] = controller.Path.Path;
                drive["AddressOnParent"] = address;

                ManagementBaseObject output = WmiHost.InvokeAndWait(scope, service, "AddResourceSettings",
                    input =>
                    {
                        input["AffectedConfiguration"] = settings.Path.Path;
                        input["ResourceSettings"] = new[] { drive.GetText(TextFormat.WmiDtd20) };
                    },
                    "Add a DVD drive");

                if (output["ResultingResourceSettings"] is not string[] { Length: > 0 } created)
                {
                    throw new HyperVServiceException("Hyper-V added a DVD drive but did not give its settings.");
                }

                var result = new ManagementObject(scope, new ManagementPath(created[0]), null);
                result.Get();
                return result;
            }
        }

        string bus = generation2 ? "SCSI" : "IDE";
        throw new HyperVServiceException(
            $"The virtual machine has no DVD drive and no free {bus} slot for a new one. Add a DVD drive in the settings, then try again.");
    }

    /// <summary>
    /// Gets the realized settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, in uppercase.</param>
    /// <returns>The Msvm_VirtualSystemSettingData instance.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine does not exist.</exception>
    private ManagementObject GetSystemSettings(string vmId)
    {
        string wql = "SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = "
            + $"'{RealizedSystemType}' AND VirtualSystemIdentifier = '{vmId}'";
        foreach (ManagementObject settings in WmiHost.Query(Scope, wql))
        {
            return settings;
        }

        throw new HyperVServiceException($"The virtual machine {vmId} does not exist on {HostDisplayName}.");
    }

    /// <summary>
    /// Gets the resource settings of a virtual machine, of one class and optionally one subtype.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="className">The resource class, for example Msvm_StorageAllocationSettingData.</param>
    /// <param name="subType">The ResourceSubType to keep, or null to keep all.</param>
    /// <returns>The resource settings.</returns>
    private static List<ManagementObject> GetResources(ManagementObject settings, string className, string? subType)
    {
        return settings.GetRelated(className)
            .Cast<ManagementObject>()
            .Where(r => subType is null || IsSubType(r, subType))
            .ToList();
    }

    /// <summary>
    /// Gives true when a resource has a ResourceSubType.
    /// </summary>
    /// <param name="resource">The resource settings.</param>
    /// <param name="subType">The subtype to compare.</param>
    /// <returns>True when the subtypes are equal.</returns>
    private static bool IsSubType(ManagementBaseObject resource, string subType) =>
        string.Equals(resource["ResourceSubType"] as string, subType, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives the comparison key of the parent of a resource.
    /// </summary>
    /// <param name="resource">The resource settings.</param>
    /// <returns>The key, or an empty string when the resource has no parent.</returns>
    private static string ParentKey(ManagementBaseObject resource) =>
        resource["Parent"] is string parent && parent.Length > 0 ? WmiHost.PathKey(parent) : string.Empty;

    /// <summary>
    /// Runs a WMI operation and changes WMI errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">A short text for error messages.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The result of the operation.</returns>
    private T Run<T>(string action, Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException($"{action} failed on {HostDisplayName}: {ex.Message}", ex);
        }
    }
}
