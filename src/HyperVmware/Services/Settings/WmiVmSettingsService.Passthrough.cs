using System.Management;
using HyperVmware.Models.Settings;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// This part of the class reads and changes the passthrough devices: GPU partition adapters (GPU-P)
/// and host PCI Express devices with Discrete Device Assignment (DDA).
/// </summary>
public sealed partial class WmiVmSettingsService
{
    private const string GpuPartitionClass = "Msvm_GpuPartitionSettingData";
    private const string PciExpressClass = "Msvm_PciExpressSettingData";

    /// <summary>
    /// Runs a query on a class that an older host does not have. The method gives an empty list for an unknown class.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results. The caller must release them.</returns>
    private static List<ManagementObject> QueryOptional(ManagementScope scope, string wql)
    {
        try
        {
            return Query(scope, wql);
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.NotFound or ManagementStatus.NotSupported)
        {
            return new List<ManagementObject>();
        }
    }

    /// <summary>
    /// Reads an unsigned number property.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The number, or zero.</returns>
    private static ulong ReadULong(ManagementBaseObject item, string name) =>
        Read(item, name) is { } value ? Convert.ToUInt64(value) : 0;

    /// <summary>
    /// Reads the four resource ranges of a GPU or a GPU partition. Both classes use the same property names,
    /// for example MinPartitionVRAM, MaxPartitionVRAM and OptimalPartitionVRAM.
    /// </summary>
    /// <param name="item">The Msvm_PartitionableGpu or Msvm_GpuPartitionSettingData object.</param>
    /// <returns>The resources.</returns>
    private static GpuPartitionResources ReadGpuResources(ManagementBaseObject item)
    {
        GpuResourceRange Range(string name) => new(
            ReadULong(item, "MinPartition" + name), ReadULong(item, "MaxPartition" + name), ReadULong(item, "OptimalPartition" + name));

        return new GpuPartitionResources(Range("VRAM"), Range("Encode"), Range("Decode"), Range("Compute"));
    }

    /// <summary>
    /// Writes the four resource ranges into a GPU partition object.
    /// </summary>
    /// <param name="item">The Msvm_GpuPartitionSettingData object.</param>
    /// <param name="resources">The resources.</param>
    private static void WriteGpuResources(ManagementBaseObject item, GpuPartitionResources resources)
    {
        // The names of Items() are the same as the parts of the property names.
        foreach ((string name, GpuResourceRange range) in resources.Items())
        {
            Write(item, "MinPartition" + name, range.Minimum);
            Write(item, "MaxPartition" + name, range.Maximum);
            Write(item, "OptimalPartition" + name, range.Optimal);
        }
    }

    /// <summary>
    /// Reads the GPUs of the host that Hyper-V can partition.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The GPUs. Empty when the host has none or does not support GPU partitioning.</returns>
    private static List<HostGpu> ReadHostGpus(ManagementScope scope)
    {
        var gpus = new List<HostGpu>();
        foreach (ManagementObject gpu in QueryOptional(scope, "SELECT * FROM Msvm_PartitionableGpu"))
        {
            using (gpu)
            {
                string name = ReadString(gpu, "ElementName");
                gpus.Add(new HostGpu(
                    gpu.Path.Path,
                    name.Length > 0 ? name : ReadString(gpu, "Name"),
                    (int)ReadLong(gpu, "PartitionCount"),
                    ReadGpuResources(gpu)));
            }
        }

        return gpus;
    }

    /// <summary>
    /// Reads the PCI Express devices that are dismounted from the host and that no other virtual machine uses.
    /// A device of a virtual machine has the virtual machine GUID as SystemName, so the method keeps only the devices of the host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="vmId">The GUID of the virtual machine of the dialog. Its own devices stay in the list.</param>
    /// <returns>The devices. Empty when no device is dismounted.</returns>
    private static List<HostPciDevice> ReadHostPciDevices(ManagementScope scope, string vmId)
    {
        List<ManagementObject> found = QueryOptional(scope, "SELECT * FROM Msvm_PciExpress");
        if (found.Count == 0)
        {
            return new List<HostPciDevice>();
        }

        // The devices that other virtual machines (or their snapshots) use. Hyper-V cannot assign a device two times.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject assignment in QueryOptional(scope, $"SELECT InstanceID, HostResource FROM {PciExpressClass}"))
        {
            using (assignment)
            {
                string host = ReadFirst(assignment, "HostResource");
                if (host.Length > 0 && !ReadString(assignment, "InstanceID").Contains(vmId, StringComparison.OrdinalIgnoreCase))
                {
                    used.Add(SafeRelativePath(host));
                }
            }
        }

        var devices = new List<HostPciDevice>();
        foreach (ManagementObject device in found)
        {
            using (device)
            {
                if (Guid.TryParse(ReadString(device, "SystemName"), out _) || used.Contains(device.Path.RelativePath))
                {
                    continue;
                }

                devices.Add(new HostPciDevice(
                    device.Path.Path,
                    ReadString(device, "ElementName"),
                    ReadString(device, "LocationPath"),
                    ReadString(device, "DeviceInstancePath")));
            }
        }

        return devices;
    }

    /// <summary>
    /// Makes the GPU partition records of a virtual machine.
    /// </summary>
    /// <param name="items">The Msvm_GpuPartitionSettingData objects.</param>
    /// <param name="gpus">The GPUs of the host.</param>
    /// <returns>The GPU partitions.</returns>
    private static List<GpuPartitionSettings> BuildGpuPartitions(IEnumerable<ManagementObject> items, IReadOnlyList<HostGpu> gpus) =>
        items.Select(item =>
        {
            string host = ReadFirst(item, "HostResource");
            return new GpuPartitionSettings(item.Path.Path, MatchGpu(host, gpus), ReadGpuResources(item));
        }).ToList();

    /// <summary>
    /// Finds the host GPU for the HostResource value of a GPU partition. The value can be a WMI path or a device instance path.
    /// </summary>
    /// <param name="hostResource">The HostResource value. Empty when Hyper-V selects the GPU.</param>
    /// <param name="gpus">The GPUs of the host.</param>
    /// <returns>The WMI path of the GPU, or the value itself when no GPU agrees.</returns>
    internal static string MatchGpu(string hostResource, IReadOnlyList<HostGpu> gpus)
    {
        if (hostResource.Length == 0)
        {
            return string.Empty;
        }

        string relative = SafeRelativePath(hostResource);
        HostGpu? match = gpus.FirstOrDefault(g => string.Equals(SafeRelativePath(g.Path), relative, StringComparison.OrdinalIgnoreCase))
            ?? gpus.FirstOrDefault(g => g.Path.Contains(hostResource, StringComparison.OrdinalIgnoreCase)
                || string.Equals(g.Name, hostResource, StringComparison.OrdinalIgnoreCase));
        return match?.Path ?? hostResource;
    }

    /// <summary>
    /// Gives the relative WMI path of a text. A text that is not a WMI path stays the same.
    /// </summary>
    /// <param name="path">The text.</param>
    /// <returns>The relative path, or the text.</returns>
    private static string SafeRelativePath(string path)
    {
        try
        {
            string relative = RelativePath(path);
            return relative.Length > 0 ? relative : path;
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    /// <summary>
    /// Makes the assigned device records of a virtual machine. The location path comes from the host device list,
    /// or from the device object when the list does not have the device.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="items">The Msvm_PciExpressSettingData objects.</param>
    /// <param name="devices">The dismounted devices of the host.</param>
    /// <returns>The assigned devices.</returns>
    private static List<AssignedDeviceSettings> BuildAssignedDevices(
        ManagementScope scope, IEnumerable<ManagementObject> items, IReadOnlyList<HostPciDevice> devices)
    {
        var byPath = new Dictionary<string, HostPciDevice>(StringComparer.OrdinalIgnoreCase);
        foreach (HostPciDevice device in devices)
        {
            byPath[SafeRelativePath(device.Path)] = device;
        }

        var result = new List<AssignedDeviceSettings>();
        foreach (ManagementObject item in items)
        {
            string host = ReadFirst(item, "HostResource");
            string location = string.Empty;
            if (byPath.TryGetValue(SafeRelativePath(host), out HostPciDevice? known))
            {
                location = known.LocationPath;
            }
            else if (host.Length > 0)
            {
                try
                {
                    using ManagementObject device = Get(scope, host);
                    location = ReadString(device, "LocationPath");
                }
                catch (ManagementException)
                {
                    // The device is not on the host now. The page shows the WMI path.
                }
            }

            result.Add(new AssignedDeviceSettings(item.Path.Path, host, location.Length > 0 ? location : host));
        }

        return result;
    }

    /// <summary>
    /// This part of the apply run adds, changes and removes the passthrough devices.
    /// </summary>
    private sealed partial class ApplyRun
    {
        /// <summary>
        /// Removes the GPU partitions and the assigned devices that the user removed. An assigned device stays dismounted
        /// from the host, so that the user can assign it to a different virtual machine.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void RemovePassthrough(ManagementObject service)
        {
            Remove(service, _plan.RemovedGpuPartitions.Select(g => g.Id), "Remove the GPU partition adapters");
            Remove(service, _plan.RemovedAssignedDevices.Select(d => d.Id), "Remove the assigned PCI devices");
        }

        /// <summary>
        /// Adds the new GPU partitions and assigned devices, and changes the GPU partitions that exist.
        /// The system settings (MMIO space and stop action) are already applied, because Hyper-V needs them first.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ApplyPassthrough(ManagementObject service)
        {
            foreach (GpuPartitionSettings gpu in _plan.AddedGpuPartitions)
            {
                using ManagementObject template = GetDefault(_scope, GpuPartitionClass, null);
                FillGpuPartition(template, gpu);
                AddResource(service, template, "Add the GPU partition adapter");
            }

            ModifyEach(service, _plan.ChangedGpuPartitions.Select(p => p.New).ToList(), g => g.Id, FillGpuPartition, "Change the GPU partition adapters");

            foreach (AssignedDeviceSettings device in _plan.AddedAssignedDevices)
            {
                using ManagementObject template = GetDefault(_scope, PciExpressClass, null);
                Write(template, "HostResource", new[] { device.DevicePath });
                try
                {
                    AddResource(service, template, $"Assign the PCI device {device.LocationPath}");
                }
                catch (HyperVServiceException ex)
                {
                    throw new HyperVServiceException(
                        ex.Message + " Make sure that the device is dismounted from the host and is not assigned to a different virtual machine. "
                        + $"On the host, run: Dismount-VMHostAssignableDevice -LocationPath '{device.LocationPath}'",
                        ex);
                }
            }
        }

        /// <summary>
        /// Puts the values of a GPU partition record into its settings object.
        /// </summary>
        /// <param name="item">The Msvm_GpuPartitionSettingData object.</param>
        /// <param name="gpu">The GPU partition.</param>
        private static void FillGpuPartition(ManagementBaseObject item, GpuPartitionSettings gpu)
        {
            Write(item, "HostResource", gpu.GpuPath.Length > 0 ? new[] { gpu.GpuPath } : null);
            if (gpu.Resources is { } resources)
            {
                WriteGpuResources(item, resources);
            }
        }
    }
}
