namespace HyperVmware.Performance;

/// <summary>
/// Finds the Hyper-V performance counter instances that belong to a virtual machine.
/// </summary>
/// <remarks>
/// The instance of a "Hyper-V Virtual Storage Device" is the path of the virtual disk file,
/// with each path separator changed to a dash, for example "D:-VMs-web-web.vhdx".
/// The instance of a "Hyper-V Virtual Network Adapter" has the form
/// "&lt;VM name&gt;_&lt;adapter name&gt;_&lt;VM GUID&gt;--&lt;adapter GUID&gt;".
/// </remarks>
public static class PerfInstanceNames
{
    /// <summary>
    /// Changes a virtual disk path to the name of its storage device counter instance.
    /// </summary>
    /// <param name="path">The full path of the virtual disk file.</param>
    /// <returns>The instance name.</returns>
    public static string DiskInstance(string path) => path.Trim().Replace('\\', '-').Replace('/', '-');

    /// <summary>
    /// Gives true when a storage device counter instance is one of the disks of a virtual machine.
    /// </summary>
    /// <param name="instance">The counter instance name.</param>
    /// <param name="diskPaths">The paths of the virtual disk files of the virtual machine.</param>
    /// <returns>True when the instance is one of the disks.</returns>
    public static bool IsDiskOf(string instance, IEnumerable<string> diskPaths)
    {
        foreach (string path in diskPaths)
        {
            if (string.Equals(instance, DiskInstance(path), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives true when a network adapter counter instance belongs to a virtual machine.
    /// The GUID of the virtual machine identifies the adapter. The name is used only for old hosts,
    /// whose instance names have no GUID.
    /// </summary>
    /// <param name="instance">The counter instance name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The display name of the virtual machine.</param>
    /// <returns>True when the adapter belongs to the virtual machine.</returns>
    public static bool IsAdapterOf(string instance, string vmId, string vmName)
    {
        if (instance.Contains(vmId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !instance.Contains("--", StringComparison.Ordinal)
            && vmName.Length > 0
            && instance.StartsWith(vmName + "_", StringComparison.OrdinalIgnoreCase);
    }
}
