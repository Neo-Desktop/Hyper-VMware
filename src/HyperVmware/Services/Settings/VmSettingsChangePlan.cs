using HyperVmware.Models.Settings;

namespace HyperVmware.Services.Settings;

/// <summary>
/// The list of changes between the settings that a service read and the settings that the user edited.
/// A settings service uses the plan to send only the changes to the host.
/// </summary>
public sealed class VmSettingsChangePlan
{
    /// <summary>True when one or more values of Msvm_VirtualSystemSettingData changed (general, automatic actions, checkpoints, firmware).</summary>
    public bool SystemChanged { get; private init; }

    /// <summary>True when the memory-mapped I/O settings changed. They are values of Msvm_VirtualSystemSettingData too.</summary>
    public bool MmioChanged { get; private init; }

    /// <summary>True when the processor settings changed.</summary>
    public bool ProcessorChanged { get; private init; }

    /// <summary>True when the memory settings changed.</summary>
    public bool MemoryChanged { get; private init; }

    /// <summary>True when the security settings changed.</summary>
    public bool SecurityChanged { get; private init; }

    /// <summary>The integration services with a changed state.</summary>
    public IReadOnlyList<IntegrationServiceSetting> ChangedIntegrationServices { get; private init; } = Array.Empty<IntegrationServiceSetting>();

    /// <summary>The controllers to remove.</summary>
    public IReadOnlyList<StorageControllerSettings> RemovedControllers { get; private init; } = Array.Empty<StorageControllerSettings>();

    /// <summary>The controllers to add.</summary>
    public IReadOnlyList<StorageControllerSettings> AddedControllers { get; private init; } = Array.Empty<StorageControllerSettings>();

    /// <summary>The drives to remove, with their media.</summary>
    public IReadOnlyList<DriveSettings> RemovedDrives { get; private init; } = Array.Empty<DriveSettings>();

    /// <summary>The drives to add.</summary>
    public IReadOnlyList<DriveSettings> AddedDrives { get; private init; } = Array.Empty<DriveSettings>();

    /// <summary>The drives that exist and have changes, as pairs of the old and the new value.</summary>
    public IReadOnlyList<(DriveSettings Old, DriveSettings New)> ChangedDrives { get; private init; } = Array.Empty<(DriveSettings, DriveSettings)>();

    /// <summary>The changed drives that go to another controller or location. They are also in <see cref="ChangedDrives"/>.</summary>
    public IReadOnlyList<(DriveSettings Old, DriveSettings New)> MovedDrives { get; private init; } = Array.Empty<(DriveSettings, DriveSettings)>();

    /// <summary>The network adapters to remove.</summary>
    public IReadOnlyList<NetworkAdapterSettings> RemovedAdapters { get; private init; } = Array.Empty<NetworkAdapterSettings>();

    /// <summary>The network adapters to add.</summary>
    public IReadOnlyList<NetworkAdapterSettings> AddedAdapters { get; private init; } = Array.Empty<NetworkAdapterSettings>();

    /// <summary>The network adapters that exist and have changes, as pairs of the old and the new value.</summary>
    public IReadOnlyList<(NetworkAdapterSettings Old, NetworkAdapterSettings New)> ChangedAdapters { get; private init; } = Array.Empty<(NetworkAdapterSettings, NetworkAdapterSettings)>();

    /// <summary>The GPU partition adapters to remove.</summary>
    public IReadOnlyList<GpuPartitionSettings> RemovedGpuPartitions { get; private init; } = Array.Empty<GpuPartitionSettings>();

    /// <summary>The GPU partition adapters to add.</summary>
    public IReadOnlyList<GpuPartitionSettings> AddedGpuPartitions { get; private init; } = Array.Empty<GpuPartitionSettings>();

    /// <summary>The GPU partition adapters that exist and have changes, as pairs of the old and the new value.</summary>
    public IReadOnlyList<(GpuPartitionSettings Old, GpuPartitionSettings New)> ChangedGpuPartitions { get; private init; } = Array.Empty<(GpuPartitionSettings, GpuPartitionSettings)>();

    /// <summary>The assigned PCI Express devices to remove from the virtual machine. They stay dismounted from the host.</summary>
    public IReadOnlyList<AssignedDeviceSettings> RemovedAssignedDevices { get; private init; } = Array.Empty<AssignedDeviceSettings>();

    /// <summary>The PCI Express devices to assign to the virtual machine.</summary>
    public IReadOnlyList<AssignedDeviceSettings> AddedAssignedDevices { get; private init; } = Array.Empty<AssignedDeviceSettings>();

    /// <summary>The virtual Fibre Channel adapters to remove.</summary>
    public IReadOnlyList<FibreChannelAdapterSettings> RemovedFibreChannelAdapters { get; private init; } = Array.Empty<FibreChannelAdapterSettings>();

    /// <summary>The virtual Fibre Channel adapters to add.</summary>
    public IReadOnlyList<FibreChannelAdapterSettings> AddedFibreChannelAdapters { get; private init; } = Array.Empty<FibreChannelAdapterSettings>();

    /// <summary>The virtual Fibre Channel adapters that exist and have changes, as pairs of the old and the new value.</summary>
    public IReadOnlyList<(FibreChannelAdapterSettings Old, FibreChannelAdapterSettings New)> ChangedFibreChannelAdapters { get; private init; } =
        Array.Empty<(FibreChannelAdapterSettings, FibreChannelAdapterSettings)>();

    /// <summary>The floppy drive before and after the edit. Null when the floppy drive did not change.</summary>
    public (FloppyDriveSettings Old, FloppyDriveSettings New)? ChangedFloppy { get; private init; }

    /// <summary>The display settings after the edit. Null when the video resolution did not change.</summary>
    public VideoSettings? ChangedVideo { get; private init; }

    /// <summary>The battery settings after the edit. Null when the battery pass-through did not change.</summary>
    public BatterySettings? ChangedBattery { get; private init; }

    /// <summary>The COM ports with a changed pipe path.</summary>
    public IReadOnlyList<ComPortSettings> ChangedComPorts { get; private init; } = Array.Empty<ComPortSettings>();

    /// <summary>True when the plan has no changes.</summary>
    public bool IsEmpty =>
        !SystemChanged && !MmioChanged && !ProcessorChanged && !MemoryChanged && !SecurityChanged
        && ChangedIntegrationServices.Count == 0
        && RemovedControllers.Count == 0 && AddedControllers.Count == 0
        && RemovedDrives.Count == 0 && AddedDrives.Count == 0 && ChangedDrives.Count == 0
        && RemovedAdapters.Count == 0 && AddedAdapters.Count == 0 && ChangedAdapters.Count == 0
        && ChangedComPorts.Count == 0 && ChangedFloppy is null && ChangedVideo is null && ChangedBattery is null
        && RemovedGpuPartitions.Count == 0 && AddedGpuPartitions.Count == 0 && ChangedGpuPartitions.Count == 0
        && RemovedAssignedDevices.Count == 0 && AddedAssignedDevices.Count == 0
        && RemovedFibreChannelAdapters.Count == 0 && AddedFibreChannelAdapters.Count == 0 && ChangedFibreChannelAdapters.Count == 0;

    /// <summary>
    /// Compares two copies of the settings and makes the plan.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    /// <param name="edited">The settings that the user edited.</param>
    /// <returns>The changes.</returns>
    /// <exception cref="ArgumentException">The two copies are for different virtual machines.</exception>
    public static VmSettingsChangePlan Create(VmHardwareSettings original, VmHardwareSettings edited)
    {
        if (!string.Equals(original.VmId, edited.VmId, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The settings are for different virtual machines.", nameof(edited));
        }

        var (removedControllers, addedControllers, _) = Compare(original.Controllers, edited.Controllers, c => c.Id);
        var (removedDrives, addedDrives, changedDrives) = Compare(original.Drives, edited.Drives, d => d.Id);
        var (removedAdapters, addedAdapters, changedAdapters) = Compare(original.NetworkAdapters, edited.NetworkAdapters, n => n.Id);
        var (_, _, changedServices) = Compare(original.IntegrationServices, edited.IntegrationServices, s => s.Id);
        var (_, _, changedPorts) = Compare(original.ComPorts, edited.ComPorts, p => p.Id);
        var (removedGpus, addedGpus, changedGpus) = Compare(original.GpuPartitions, edited.GpuPartitions, g => g.Id);
        var (removedFc, addedFc, changedFc) = Compare(original.FibreChannelAdapters, edited.FibreChannelAdapters, a => a.Id);

        // An assignment that exists cannot change. A changed assignment is a removal and an addition.
        var (removedDevices, addedDevices, changedDevices) = Compare(original.AssignedDevices, edited.AssignedDevices, d => d.Id);
        removedDevices.AddRange(changedDevices.Select(p => p.Old));
        addedDevices.AddRange(changedDevices.Select(p => p.New with { Id = DeviceIds.NewId() }));

        return new VmSettingsChangePlan
        {
            SystemChanged = original.General != edited.General
                || original.AutomaticActions != edited.AutomaticActions
                || original.Checkpoints != edited.Checkpoints
                || !original.Firmware.Equals(edited.Firmware),
            MmioChanged = original.Mmio != edited.Mmio,
            ProcessorChanged = original.Processor != edited.Processor,
            MemoryChanged = original.Memory != edited.Memory,
            SecurityChanged = original.Security != edited.Security,
            ChangedIntegrationServices = changedServices.Select(p => p.New).ToList(),
            RemovedControllers = removedControllers,
            AddedControllers = addedControllers,
            RemovedDrives = removedDrives,
            AddedDrives = addedDrives,
            ChangedDrives = changedDrives,
            MovedDrives = changedDrives.Where(d => IsMove(d.Old, d.New)).ToList(),
            RemovedAdapters = removedAdapters,
            AddedAdapters = addedAdapters,
            ChangedAdapters = changedAdapters,
            ChangedComPorts = changedPorts.Select(p => p.New).ToList(),
            ChangedFloppy = CompareFloppy(original.Floppy, edited.Floppy),
            ChangedVideo = original.Video is not null && edited.Video is not null && original.Video != edited.Video ? edited.Video : null,
            ChangedBattery = original.Battery is not null && edited.Battery is not null && original.Battery.Enabled != edited.Battery.Enabled
                ? edited.Battery
                : null,
            RemovedGpuPartitions = removedGpus,
            AddedGpuPartitions = addedGpus,
            ChangedGpuPartitions = changedGpus,
            RemovedAssignedDevices = removedDevices,
            AddedAssignedDevices = addedDevices,
            RemovedFibreChannelAdapters = removedFc,
            AddedFibreChannelAdapters = addedFc,
            ChangedFibreChannelAdapters = changedFc,
        };
    }

    /// <summary>
    /// Tells if a drive goes to another controller or location.
    /// </summary>
    /// <param name="before">The drive before the edit.</param>
    /// <param name="after">The drive after the edit.</param>
    /// <returns>True when the location changed.</returns>
    public static bool IsMove(DriveSettings before, DriveSettings after) =>
        before.Location != after.Location || !string.Equals(before.ControllerId, after.ControllerId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Compares the floppy drive before and after the edit. The drive is fixed hardware, so only a change of the
    /// media or a request for a new disk file is a change. A drive that is not in both copies cannot change.
    /// </summary>
    /// <param name="before">The floppy drive that the service read.</param>
    /// <param name="after">The floppy drive after the edit.</param>
    /// <returns>The old and the new value, or null when there is no change.</returns>
    private static (FloppyDriveSettings Old, FloppyDriveSettings New)? CompareFloppy(FloppyDriveSettings? before, FloppyDriveSettings? after)
        => before is not null && after is not null && string.Equals(before.Id, after.Id, StringComparison.OrdinalIgnoreCase)
            && (after.CreateNew || !string.Equals(before.MediaPath, after.MediaPath, StringComparison.OrdinalIgnoreCase))
            ? (before, after)
            : null;

    /// <summary>
    /// Compares two lists of devices by identifier. The method uses a dictionary, so the time is linear.
    /// </summary>
    /// <typeparam name="T">The device record type.</typeparam>
    /// <param name="before">The devices that the service read.</param>
    /// <param name="after">The devices after the edit.</param>
    /// <param name="key">Gives the identifier of a device.</param>
    /// <returns>The removed devices, the added devices and the changed devices.</returns>
    private static (List<T> Removed, List<T> Added, List<(T Old, T New)> Changed) Compare<T>(
        IReadOnlyList<T> before, IReadOnlyList<T> after, Func<T, string> key)
        where T : class
    {
        var old = new Dictionary<string, T>(before.Count, StringComparer.OrdinalIgnoreCase);
        foreach (T item in before)
        {
            old[key(item)] = item;
        }

        var added = new List<T>();
        var changed = new List<(T, T)>();
        foreach (T item in after)
        {
            if (old.Remove(key(item), out T? previous))
            {
                if (!previous.Equals(item))
                {
                    changed.Add((previous, item));
                }
            }
            else
            {
                added.Add(item);
            }
        }

        // The items that are still in the dictionary are not in the new list.
        var removed = before.Where(b => old.ContainsKey(key(b))).ToList();
        return (removed, added, changed);
    }
}
