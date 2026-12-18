using HyperVmware.Services;

namespace HyperVmware.Models.Settings;

/// <summary>
/// The changes of the VM > Removable Devices menu: insert or eject the disc image of a DVD drive or the floppy disk, and
/// connect or disconnect a network adapter, as the Media menu of Virtual Machine Connection and the
/// Removable Devices menu of VMware Workstation do. Hyper-V accepts these changes while the virtual machine runs.
/// Each method gives a changed copy of the settings, for <see cref="Services.Settings.IVmSettingsService.ApplyAsync"/>.
/// </summary>
public static class RemovableDevices
{
    /// <summary>The menu text of an empty DVD drive.</summary>
    public const string EmptyText = "Empty";

    /// <summary>The menu text of a network adapter that has no switch.</summary>
    public const string NotConnectedText = "Not connected";

    /// <summary>
    /// Gives the DVD drives, in the order of their controllers and locations.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <returns>The DVD drives.</returns>
    public static IReadOnlyList<DriveSettings> DvdDrives(VmHardwareSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Drives
            .Where(d => d.Kind == DriveKind.Dvd)
            .OrderBy(d => ControllerOf(settings, d)?.Kind)
            .ThenBy(d => ControllerOf(settings, d)?.Number)
            .ThenBy(d => d.Location)
            .ToArray();
    }

    /// <summary>
    /// Gives the menu text of a DVD drive, for example "CD/DVD (IDE 1:0): ubuntu.iso".
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="drive">The DVD drive.</param>
    /// <returns>The text.</returns>
    public static string DriveText(VmHardwareSettings settings, DriveSettings drive)
    {
        ArgumentNullException.ThrowIfNull(drive);
        string place = ControllerOf(settings, drive) is { } controller ? $" ({controller.DisplayName}:{drive.Location})" : string.Empty;
        string media = drive.MediaPath.Length == 0 ? EmptyText : HostPaths.FileName(drive.MediaPath);
        return $"CD/DVD{place}: {media}";
    }

    /// <summary>
    /// Gives the menu text of the floppy drive, for example "Floppy: drivers.vfd".
    /// </summary>
    /// <param name="drive">The floppy drive.</param>
    /// <returns>The text.</returns>
    public static string FloppyText(FloppyDriveSettings drive)
    {
        ArgumentNullException.ThrowIfNull(drive);
        return $"Floppy: {(drive.MediaPath.Length == 0 ? EmptyText : HostPaths.FileName(drive.MediaPath))}";
    }

    /// <summary>
    /// Gives the menu text of a network adapter, for example "Network Adapter: Default Switch".
    /// </summary>
    /// <param name="adapter">The network adapter.</param>
    /// <returns>The text.</returns>
    public static string AdapterText(NetworkAdapterSettings adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return $"{adapter.Name}: {(adapter.SwitchName.Length == 0 ? NotConnectedText : adapter.SwitchName)}";
    }

    /// <summary>
    /// Gives settings where a DVD drive has another disc image, or no disc image.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="driveId">The identifier of the DVD drive.</param>
    /// <param name="isoPath">The path of the ISO file on the host. Empty to eject the disc.</param>
    /// <returns>The changed settings.</returns>
    /// <exception cref="ArgumentException">The drive is not a DVD drive of the virtual machine.</exception>
    public static VmHardwareSettings WithDvdMedia(VmHardwareSettings settings, string driveId, string isoPath)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(isoPath);
        int index = IndexOf(settings.Drives, d => d.Id == driveId && d.Kind == DriveKind.Dvd, "DVD drive");
        var drives = settings.Drives.ToArray();
        drives[index] = drives[index] with { MediaPath = isoPath.Trim() };
        return settings with { Drives = drives };
    }

    /// <summary>
    /// Gives settings where the floppy drive has another virtual floppy disk, a new blank disk, or no disk.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="vfdPath">The path of the .vfd file on the host. Empty to eject the disk.</param>
    /// <param name="createNew">True to make a new blank floppy disk file at the path first.</param>
    /// <returns>The changed settings.</returns>
    /// <exception cref="ArgumentException">The virtual machine has no floppy drive (generation 2).</exception>
    public static VmHardwareSettings WithFloppyMedia(VmHardwareSettings settings, string vfdPath, bool createNew = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(vfdPath);
        FloppyDriveSettings drive = settings.Floppy
            ?? throw new ArgumentException("The floppy drive is not in the settings of the virtual machine.", nameof(settings));
        string path = vfdPath.Trim();
        return settings with { Floppy = drive with { MediaPath = path, CreateNew = createNew && path.Length > 0 } };
    }

    /// <summary>
    /// Gives settings where a network adapter connects to another switch, or to no switch.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="adapterId">The identifier of the network adapter.</param>
    /// <param name="switchName">The name of the virtual switch. Empty to disconnect the adapter.</param>
    /// <returns>The changed settings.</returns>
    /// <exception cref="ArgumentException">The adapter is not a network adapter of the virtual machine.</exception>
    public static VmHardwareSettings WithSwitch(VmHardwareSettings settings, string adapterId, string switchName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(switchName);
        int index = IndexOf(settings.NetworkAdapters, a => a.Id == adapterId, "network adapter");
        var adapters = settings.NetworkAdapters.ToArray();
        adapters[index] = adapters[index] with { SwitchName = switchName };
        return settings with { NetworkAdapters = adapters };
    }

    /// <summary>
    /// Finds the controller of a drive.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="drive">The drive.</param>
    /// <returns>The controller, or null when it is not in the settings.</returns>
    private static StorageControllerSettings? ControllerOf(VmHardwareSettings settings, DriveSettings drive)
        => settings.Controllers.FirstOrDefault(c => c.Id == drive.ControllerId);

    /// <summary>
    /// Finds the index of the first item that matches.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="match">The test.</param>
    /// <param name="what">The name of the item type for the error message.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentException">No item matches.</exception>
    private static int IndexOf<T>(IReadOnlyList<T> items, Func<T, bool> match, string what)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (match(items[i]))
            {
                return i;
            }
        }

        throw new ArgumentException($"The {what} is not in the settings of the virtual machine.");
    }
}
