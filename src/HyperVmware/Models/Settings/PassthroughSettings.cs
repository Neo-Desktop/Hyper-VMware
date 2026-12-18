namespace HyperVmware.Models.Settings;

/// <summary>
/// The minimum, maximum and optimal amount of one GPU resource for a GPU partition.
/// The values use the units of Hyper-V. Hyper-V does not tell the units.
/// </summary>
/// <param name="Minimum">The minimum amount.</param>
/// <param name="Maximum">The maximum amount.</param>
/// <param name="Optimal">The optimal amount.</param>
public readonly record struct GpuResourceRange(ulong Minimum, ulong Maximum, ulong Optimal)
{
    /// <summary>
    /// Tells if the values are in the correct order: minimum, then optimal, then maximum.
    /// </summary>
    /// <returns>True when minimum &lt;= optimal &lt;= maximum.</returns>
    public bool IsOrdered => Minimum <= Optimal && Optimal <= Maximum;
}

/// <summary>
/// The resources of a GPU partition: video memory (VRAM), encode engines, decode engines and compute engines.
/// The values are the same as the properties of Msvm_GpuPartitionSettingData.
/// </summary>
/// <param name="Vram">The video memory.</param>
/// <param name="Encode">The encode engines.</param>
/// <param name="Decode">The decode engines.</param>
/// <param name="Compute">The compute engines.</param>
public sealed record GpuPartitionResources(GpuResourceRange Vram, GpuResourceRange Encode, GpuResourceRange Decode, GpuResourceRange Compute)
{
    /// <summary>The resources with all values zero. Hyper-V then uses the values of the host GPU.</summary>
    public static GpuPartitionResources None { get; } = new(default, default, default, default);

    /// <summary>
    /// Gives the four resources with their names, in a fixed order.
    /// </summary>
    /// <returns>The name and the range of each resource.</returns>
    public IEnumerable<(string Name, GpuResourceRange Range)> Items()
    {
        yield return ("VRAM", Vram);
        yield return ("Encode", Encode);
        yield return ("Decode", Decode);
        yield return ("Compute", Compute);
    }
}

/// <summary>
/// A GPU partition adapter (GPU-P) of a virtual machine. Hyper-V gives the virtual machine a part of a host GPU.
/// </summary>
/// <param name="Id">The WMI path of the Msvm_GpuPartitionSettingData object, or a temporary identifier for a new adapter.</param>
/// <param name="GpuPath">The WMI path of the host GPU (Msvm_PartitionableGpu). Empty to let Hyper-V select a GPU.</param>
/// <param name="Resources">The partition resources. Null to use the values of the host GPU.</param>
public sealed record GpuPartitionSettings(string Id, string GpuPath, GpuPartitionResources? Resources);

/// <summary>
/// A host PCI Express device that is assigned to a virtual machine with Discrete Device Assignment (DDA).
/// </summary>
/// <param name="Id">The WMI path of the Msvm_PciExpressSettingData object, or a temporary identifier for a new assignment.</param>
/// <param name="DevicePath">The WMI path of the host device (Msvm_PciExpress).</param>
/// <param name="LocationPath">The PCI location path of the device, for example PCIROOT(0)#PCI(0300)#PCI(0000).</param>
public sealed record AssignedDeviceSettings(string Id, string DevicePath, string LocationPath);

/// <summary>
/// A GPU of the host that Hyper-V can partition.
/// </summary>
/// <param name="Path">The WMI path of the Msvm_PartitionableGpu object.</param>
/// <param name="Name">The text to show: the device instance path or the friendly name.</param>
/// <param name="PartitionCount">The number of partitions that the GPU has now.</param>
/// <param name="Defaults">The resource values that Hyper-V gives to one partition of this GPU.</param>
public sealed record HostGpu(string Path, string Name, int PartitionCount, GpuPartitionResources Defaults);

/// <summary>
/// A PCI Express device of the host that is dismounted from the host, so that Hyper-V can assign it to a virtual machine.
/// </summary>
/// <param name="Path">The WMI path of the Msvm_PciExpress object.</param>
/// <param name="Name">The friendly name of the device. Empty when not known.</param>
/// <param name="LocationPath">The PCI location path.</param>
/// <param name="InstancePath">The device instance path, for example PCI\VEN_10DE&amp;DEV_2236\....</param>
public sealed record HostPciDevice(string Path, string Name, string LocationPath, string InstancePath)
{
    /// <summary>The text to show: the name and the location path.</summary>
    public string DisplayName => Name.Length > 0 ? $"{Name} ({LocationPath})" : LocationPath;
}

/// <summary>
/// The memory-mapped I/O (MMIO) settings of a virtual machine. GPU partitions and assigned devices need more MMIO space
/// than the default, and they need guest-controlled cache types.
/// The values are the same as the properties of Msvm_VirtualSystemSettingData.
/// </summary>
/// <param name="GuestControlledCacheTypes">True when the guest can control the cache types (write-combining).</param>
/// <param name="LowMmioGapMB">The size of the MMIO space below 4 GB, in megabytes.</param>
/// <param name="HighMmioGapMB">The size of the MMIO space above 4 GB, in megabytes.</param>
public sealed record MmioSettings(bool GuestControlledCacheTypes, long LowMmioGapMB, long HighMmioGapMB)
{
    /// <summary>The default values of Hyper-V for a new virtual machine.</summary>
    public static MmioSettings Default { get; } = new(false, 128, 512);
}

/// <summary>
/// Applies the settings that Hyper-V needs for a GPU partition or an assigned device.
/// Microsoft gives these values in "Deploy graphics devices by using Discrete Device Assignment".
/// </summary>
public static class PassthroughRequirements
{
    /// <summary>The smallest MMIO space below 4 GB for one GPU, in megabytes (3 GB).</summary>
    public const long LowMmioGapMB = 3 * 1024;

    /// <summary>The smallest MMIO space above 4 GB for one GPU, in megabytes (33280 MB).</summary>
    public const long HighMmioGapMB = 33280;

    /// <summary>The largest MMIO space below 4 GB that Hyper-V accepts, in megabytes.</summary>
    public const long MaximumLowMmioGapMB = 3584;

    /// <summary>
    /// Tells if a virtual machine has a GPU partition or an assigned device.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>True when the virtual machine has one or more of these devices.</returns>
    public static bool HasPassthrough(VmHardwareSettings settings) =>
        settings.GpuPartitions.Count > 0 || settings.AssignedDevices.Count > 0;

    /// <summary>
    /// Gives the settings with the values that Hyper-V needs for passthrough devices: the stop action "turn off",
    /// guest-controlled cache types and sufficient MMIO space. Larger MMIO values stay. Settings without passthrough
    /// devices do not change.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The settings with the necessary values, or the same object when no change is necessary.</returns>
    public static VmHardwareSettings Apply(VmHardwareSettings settings)
    {
        if (!HasPassthrough(settings))
        {
            return settings;
        }

        MmioSettings mmio = settings.Mmio with
        {
            GuestControlledCacheTypes = true,
            LowMmioGapMB = Math.Max(settings.Mmio.LowMmioGapMB, LowMmioGapMB),
            HighMmioGapMB = Math.Max(settings.Mmio.HighMmioGapMB, HighMmioGapMB),
        };
        AutomaticActionSettings actions = settings.AutomaticActions with { StopAction = StopAction.TurnOff };
        return mmio == settings.Mmio && actions == settings.AutomaticActions
            ? settings
            : settings with { Mmio = mmio, AutomaticActions = actions };
    }
}
