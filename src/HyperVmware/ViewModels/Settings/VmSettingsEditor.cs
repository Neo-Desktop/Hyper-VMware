using System.Collections.ObjectModel;
using HyperVmware.Models.Settings;
using HyperVmware.Networking.FibreChannel;

namespace HyperVmware.ViewModels.Settings;

/// <summary>
/// Holds the pages of the settings dialog for one copy of the settings. It adds and removes devices,
/// finds free drive locations, validates all the pages and makes the edited settings.
/// The class does not use WPF, so unit tests can use it.
/// </summary>
public sealed class VmSettingsEditor : ObservableObject
{
    /// <summary>The most SCSI controllers that a virtual machine can have.</summary>
    public const int MaxScsiControllers = 4;

    /// <summary>The most network adapters (synthetic and legacy together) that a virtual machine can have.</summary>
    public const int MaxNetworkAdapters = 12;

    /// <summary>The most legacy network adapters that a generation 1 virtual machine can have.</summary>
    public const int MaxLegacyNetworkAdapters = 4;

    /// <summary>The most virtual Fibre Channel adapters that Hyper-V gives to one virtual machine.</summary>
    public const int MaxFibreChannelAdapters = 4;

    private SettingsPageViewModel? _selectedPage;

    /// <summary>
    /// Makes the pages for a copy of the settings.
    /// </summary>
    /// <param name="original">The settings that the service read.</param>
    public VmSettingsEditor(VmHardwareSettings original)
    {
        Original = original;

        HardwarePages.Add(new MemoryPageViewModel(original));
        HardwarePages.Add(new ProcessorPageViewModel(original));

        var controllers = original.Controllers.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        foreach (StorageControllerSettings controller in original.Controllers.Where(c => c.Kind == ControllerKind.Scsi))
        {
            HardwarePages.Add(new ScsiControllerPageViewModel(original, controller, DriveCount));
        }

        foreach (DriveSettings drive in original.Drives)
        {
            if (controllers.TryGetValue(drive.ControllerId, out StorageControllerSettings? controller))
            {
                HardwarePages.Add(MakeDrivePage(drive, controller, createNew: false));
            }
        }

        if (original.Floppy is { } floppy)
        {
            HardwarePages.Add(new FloppyDrivePageViewModel(original, floppy));
        }

        foreach (NetworkAdapterSettings adapter in original.NetworkAdapters)
        {
            HardwarePages.Add(new NetworkAdapterPageViewModel(original, adapter));
        }

        foreach (ComPortSettings port in original.ComPorts)
        {
            HardwarePages.Add(new ComPortPageViewModel(original, port));
        }

        if (original.Video is { } video)
        {
            HardwarePages.Add(new DisplayPageViewModel(original, video));
        }

        if (original.Battery is { } battery)
        {
            HardwarePages.Add(new BatteryPageViewModel(original, battery));
        }

        foreach (GpuPartitionSettings gpu in original.GpuPartitions)
        {
            HardwarePages.Add(new GpuPartitionPageViewModel(original, gpu));
        }

        foreach (AssignedDeviceSettings device in original.AssignedDevices)
        {
            HardwarePages.Add(new PciDevicePageViewModel(original, device, FreePciDevices));
        }

        foreach (FibreChannelAdapterSettings adapter in original.FibreChannelAdapters)
        {
            HardwarePages.Add(new FibreChannelAdapterPageViewModel(original, adapter, OtherFcPortNames));
        }

        OptionsPages.Add(new GeneralPageViewModel(original));
        OptionsPages.Add(new AutomaticActionsPageViewModel(original));
        OptionsPages.Add(new CheckpointsPageViewModel(original));
        if (!original.IsSnapshot)
        {
            // AutoProtect is a setting of the virtual machine. A snapshot does not keep it.
            OptionsPages.Add(new AutoProtectPageViewModel(original));
        }

        OptionsPages.Add(new IntegrationServicesPageViewModel(original));
        OptionsPages.Add(new FirmwarePageViewModel(original));
        if (original.Generation != 1)
        {
            OptionsPages.Add(new SecurityPageViewModel(original));
        }

        Sort(HardwarePages);
        foreach (SettingsPageViewModel page in AllPages)
        {
            page.Refresh();
        }

        _selectedPage = HardwarePages.FirstOrDefault();
    }

    /// <summary>The settings that the service read.</summary>
    public VmHardwareSettings Original { get; }

    /// <summary>The items of the Hardware tab.</summary>
    public ObservableCollection<SettingsPageViewModel> HardwarePages { get; } = new();

    /// <summary>The items of the Options tab.</summary>
    public ObservableCollection<SettingsPageViewModel> OptionsPages { get; } = new();

    /// <summary>All the pages: hardware first, then options.</summary>
    public IEnumerable<SettingsPageViewModel> AllPages => HardwarePages.Concat(OptionsPages);

    /// <summary>The page that the dialog shows.</summary>
    public SettingsPageViewModel? SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (!SetProperty(ref _selectedPage, value))
            {
                return;
            }

            if (value is PhysicalDiskPageViewModel disk)
            {
                disk.RefreshNodes();
                disk.RefreshChoices();
            }
            else if (value is DrivePageViewModel drive)
            {
                drive.RefreshNodes();
            }
            else if (value is PciDevicePageViewModel device)
            {
                device.RefreshChoices();
            }
        }
    }

    /// <summary>True when the virtual machine was not off when the settings were read.</summary>
    public bool IsRunning => Original.State != Models.VmState.Off;

    /// <summary>
    /// Tells if the user can add a device of a type now.
    /// </summary>
    /// <param name="kind">The device type.</param>
    /// <returns>True when the device can be added.</returns>
    public bool CanAdd(AddableDevice kind) => !Original.IsSnapshot && kind switch
    {
        AddableDevice.ScsiController => !IsRunning && ScsiControllers().Count() < MaxScsiControllers,
        AddableDevice.GpuPartition => !IsRunning && Original.AvailableGpus.Count > 0,
        AddableDevice.PciDevice => !IsRunning && FreePciDevices(null).Count > 0,
        AddableDevice.FibreChannelAdapter => !IsRunning && Original.HostFibreChannel.SanNames.Count > 0
            && HardwarePages.OfType<FibreChannelAdapterPageViewModel>().Count() < MaxFibreChannelAdapters,
        AddableDevice.NetworkAdapter => HardwarePages.OfType<NetworkAdapterPageViewModel>().Count() < MaxNetworkAdapters
            && (!IsRunning || Original.Generation == 2),
        AddableDevice.LegacyNetworkAdapter => !IsRunning && Original.Generation == 1
            && HardwarePages.OfType<NetworkAdapterPageViewModel>().Count() < MaxNetworkAdapters
            && HardwarePages.OfType<NetworkAdapterPageViewModel>().Count(a => a.IsLegacy) < MaxLegacyNetworkAdapters,
        AddableDevice.DvdDrive => FindFreeNode(preferIde: true, forRunning: IsRunning, DriveKind.Dvd) is not null
            || (!IsRunning && ScsiControllers().Count() < MaxScsiControllers && Original.Generation == 2),
        AddableDevice.KeyStorageDrive => !IsRunning && Original.Generation == 1 && Original.KeyStorageSupported
            && !HardwarePages.OfType<KeyStorageDrivePageViewModel>().Any()
            && FindFreeNode(preferIde: true, forRunning: false, DriveKind.KeyStorage) is not null,
        AddableDevice.PhysicalDisk => FreePhysicalDisks(null).Count > 0 && CanAddDisk(),
        _ => CanAddDisk(),
    };

    /// <summary>
    /// Tells if a hard disk or a physical disk can be added: a free location exists, or the dialog can add a SCSI controller for it.
    /// </summary>
    /// <returns>True when a disk can be added.</returns>
    private bool CanAddDisk() =>
        FindFreeNode(preferIde: true, forRunning: IsRunning, DriveKind.HardDisk) is not null
        || (!IsRunning && ScsiControllers().Count() < MaxScsiControllers);

    /// <summary>
    /// Adds a new device and selects its page. For a drive without a free location, the method also adds a SCSI controller.
    /// </summary>
    /// <param name="kind">The device type.</param>
    /// <returns>The page of the new device.</returns>
    /// <exception cref="InvalidOperationException">The device cannot be added now. Call <see cref="CanAdd"/> first.</exception>
    public SettingsPageViewModel Add(AddableDevice kind)
    {
        if (!CanAdd(kind))
        {
            throw new InvalidOperationException("This device cannot be added now.");
        }

        SettingsPageViewModel page = kind switch
        {
            AddableDevice.ScsiController => AddController(),
            AddableDevice.GpuPartition => new GpuPartitionPageViewModel(
                Original, new GpuPartitionSettings(DeviceIds.NewId(), GpuPartitionPageViewModel.AnyGpu, null)),
            AddableDevice.PciDevice => AddPciDevice(),
            AddableDevice.FibreChannelAdapter => AddFibreChannelAdapter(),
            AddableDevice.NetworkAdapter => NewAdapter("Network Adapter", legacy: false),
            AddableDevice.LegacyNetworkAdapter => NewAdapter("Legacy Network Adapter", legacy: true),
            _ => AddDrive(kind),
        };

        Insert(page);
        page.Refresh();
        RefreshDevicePages();
        SelectedPage = page;
        return page;
    }

    /// <summary>
    /// Removes a device page. The page must be a device that <see cref="DevicePageViewModel.CanRemove"/> allows.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>True when the page was removed.</returns>
    public bool Remove(SettingsPageViewModel? page)
    {
        if (page is not DevicePageViewModel { CanRemove: true } device || !HardwarePages.Contains(device))
        {
            return false;
        }

        int index = HardwarePages.IndexOf(device);
        HardwarePages.Remove(device);
        RefreshDevicePages();
        SelectedPage = HardwarePages.Count == 0 ? null : HardwarePages[Math.Min(index, HardwarePages.Count - 1)];
        return true;
    }

    /// <summary>
    /// Validates all the pages.
    /// </summary>
    /// <returns>The errors, each with the title of its page. Empty when all the values are correct.</returns>
    public IReadOnlyList<string> Validate() => SettingsPageBase.ValidateAll(AllPages);

    /// <summary>
    /// Makes the edited settings from the values of all the pages.
    /// </summary>
    /// <returns>The edited settings.</returns>
    public VmHardwareSettings Build()
    {
        var builder = new VmSettingsBuilder(Original);
        foreach (SettingsPageViewModel page in AllPages)
        {
            page.Contribute(builder);
        }

        return builder.Build();
    }

    /// <summary>
    /// Gives the number of drive pages on a controller.
    /// </summary>
    /// <param name="controller">The controller.</param>
    /// <returns>The number of drives.</returns>
    private int DriveCount(StorageControllerSettings controller) =>
        HardwarePages.OfType<DrivePageViewModel>().Count(d => d.Node.Controller.Id == controller.Id);

    /// <summary>
    /// Makes the page of a new network adapter that is connected to the first virtual switch.
    /// </summary>
    /// <param name="name">The adapter name.</param>
    /// <param name="legacy">True for a legacy (emulated) adapter.</param>
    /// <returns>The page.</returns>
    private NetworkAdapterPageViewModel NewAdapter(string name, bool legacy) => new(
        Original,
        new NetworkAdapterSettings(DeviceIds.NewId(), null, name, legacy, Original.AvailableSwitches.FirstOrDefault() ?? string.Empty));

    /// <summary>
    /// Gives the offline host disks that no physical disk page uses.
    /// </summary>
    /// <param name="except">A page to ignore, so that its own disk counts as free. Null to ignore none.</param>
    /// <returns>The free disks, in disk number order.</returns>
    private IReadOnlyList<HostPhysicalDisk> FreePhysicalDisks(PhysicalDiskPageViewModel? except)
    {
        var used = HardwarePages.OfType<PhysicalDiskPageViewModel>()
            .Where(p => p != except)
            .Select(p => p.MediaPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Original.AvailablePhysicalDisks.Where(d => !used.Contains(d.Path)).ToList();
    }

    /// <summary>
    /// Gives the dismounted host devices that no PCI device page uses.
    /// </summary>
    /// <param name="except">A page to ignore, so that its own device counts as free. Null to ignore none.</param>
    /// <returns>The free devices, in host order.</returns>
    private IReadOnlyList<HostPciDevice> FreePciDevices(PciDevicePageViewModel? except)
    {
        var used = HardwarePages.OfType<PciDevicePageViewModel>()
            .Where(p => p != except)
            .Select(p => p.DevicePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Original.AvailablePciDevices.Where(d => !used.Contains(d.Path)).ToList();
    }

    /// <summary>
    /// Makes the page of a new PCI device assignment with the first free host device.
    /// </summary>
    /// <returns>The page.</returns>
    private PciDevicePageViewModel AddPciDevice()
    {
        HostPciDevice device = FreePciDevices(null)[0];
        return new PciDevicePageViewModel(
            Original, new AssignedDeviceSettings(DeviceIds.NewId(), device.Path, device.LocationPath), FreePciDevices);
    }

    /// <summary>
    /// Gives the port names that the Fibre Channel pages use.
    /// </summary>
    /// <param name="except">A page to ignore, so that its own names do not count. Null to ignore none.</param>
    /// <returns>The WWPN values of the other pages.</returns>
    private IEnumerable<string> OtherFcPortNames(FibreChannelAdapterPageViewModel? except) =>
        HardwarePages.OfType<FibreChannelAdapterPageViewModel>().Where(p => p != except).SelectMany(p => p.PortNames()).ToList();

    /// <summary>
    /// Makes the page of a new Fibre Channel adapter on the first SAN, with new addresses from the range of the host.
    /// Without a range, the addresses stay empty and the host makes them when the user applies.
    /// </summary>
    /// <returns>The page.</returns>
    private FibreChannelAdapterPageViewModel AddFibreChannelAdapter()
    {
        var page = new FibreChannelAdapterPageViewModel(
            Original,
            new FibreChannelAdapterSettings(DeviceIds.NewId(), null, Original.HostFibreChannel.SanNames[0], FcAddressSet.Automatic),
            OtherFcPortNames);
        page.CreateAddresses();
        return page;
    }

    /// <summary>
    /// Gives the SCSI controllers that are in the dialog now, with the new ones.
    /// </summary>
    /// <returns>The controllers.</returns>
    private IEnumerable<StorageControllerSettings> ScsiControllers() =>
        HardwarePages.OfType<ScsiControllerPageViewModel>().Select(p => p.Controller);

    /// <summary>
    /// Gives the controllers that can take drives: the IDE controllers of the original settings and the SCSI controllers in the dialog.
    /// </summary>
    /// <returns>The controllers, IDE first.</returns>
    private IEnumerable<StorageControllerSettings> AllControllers() =>
        Original.Controllers.Where(c => c.Kind == ControllerKind.Ide).Concat(ScsiControllers());

    /// <summary>
    /// Gives the free locations on all controllers. A location is free when no drive page uses it.
    /// </summary>
    /// <param name="except">A drive page to ignore, so that its own location does not count as used. Null to ignore none.</param>
    /// <returns>The free locations, in controller order.</returns>
    private IEnumerable<DeviceNode> FreeNodes(DrivePageViewModel? except)
    {
        var used = HardwarePages.OfType<DrivePageViewModel>()
            .Where(d => d != except)
            .Select(d => (d.Node.Controller.Id, d.Node.Location))
            .ToHashSet();

        foreach (StorageControllerSettings controller in AllControllers())
        {
            for (int location = 0; location < controller.SlotCount; location++)
            {
                if (!used.Contains((controller.Id, location)))
                {
                    yield return new DeviceNode(controller, location);
                }
            }
        }
    }

    /// <summary>
    /// Gives the free locations that a drive page can move to, without its own location.
    /// </summary>
    /// <param name="page">The drive page.</param>
    /// <returns>The free locations. Only new drives can move, so this list is empty for other drives.</returns>
    private IReadOnlyList<DeviceNode> FreeNodesFor(DrivePageViewModel page) =>
        page.CanEditNode ? FreeNodes(page).Where(n => n != page.Node && IsAllowed(n, page.Kind)).ToList() : Array.Empty<DeviceNode>();

    /// <summary>
    /// Finds the first free location for a new drive.
    /// </summary>
    /// <param name="preferIde">True to use an IDE controller first, as Hyper-V Manager does.</param>
    /// <param name="forRunning">True when the virtual machine runs. Then only SCSI hard disks and SCSI physical disks can be added.</param>
    /// <param name="kind">The drive type.</param>
    /// <returns>The location, or null when all the locations are used.</returns>
    private DeviceNode? FindFreeNode(bool preferIde, bool forRunning, DriveKind kind)
    {
        IEnumerable<DeviceNode> free = FreeNodes(null).Where(n => IsAllowed(n, kind));
        if (forRunning)
        {
            free = free.Where(n => n.Controller.Kind == ControllerKind.Scsi && kind is DriveKind.HardDisk or DriveKind.PhysicalDisk);
        }

        return preferIde
            ? free.OrderBy(n => n.Controller.Kind == ControllerKind.Ide ? 0 : 1).FirstOrDefault()
            : free.FirstOrDefault();
    }

    /// <summary>
    /// Tells if a drive type can use a location. Hyper-V does not let a generation 1 virtual machine have a DVD drive on SCSI,
    /// and the key storage drive must be on an IDE controller.
    /// </summary>
    /// <param name="node">The location.</param>
    /// <param name="kind">The drive type.</param>
    /// <returns>True when the drive can use the location.</returns>
    private bool IsAllowed(DeviceNode node, DriveKind kind) => kind switch
    {
        DriveKind.Dvd => !(Original.Generation == 1 && node.Controller.Kind == ControllerKind.Scsi),
        DriveKind.KeyStorage => node.Controller.Kind == ControllerKind.Ide,
        _ => true,
    };

    /// <summary>
    /// Makes the page of a new SCSI controller.
    /// </summary>
    /// <returns>The page.</returns>
    private ScsiControllerPageViewModel AddController()
    {
        int number = ScsiControllers().Select(c => c.Number + 1).DefaultIfEmpty(0).Max();
        return new ScsiControllerPageViewModel(Original, new StorageControllerSettings(DeviceIds.NewId(), ControllerKind.Scsi, number), DriveCount);
    }

    /// <summary>
    /// Makes the page of a new drive at the first free location. If there is no free location, the method adds a SCSI controller first.
    /// The key storage drive never gets a new controller, because it must be on an IDE controller.
    /// </summary>
    /// <param name="kind">The device type: a hard disk, a DVD drive, a physical disk or the key storage drive.</param>
    /// <returns>The page.</returns>
    private DrivePageViewModel AddDrive(AddableDevice kind)
    {
        DriveKind driveKind = kind switch
        {
            AddableDevice.DvdDrive => DriveKind.Dvd,
            AddableDevice.PhysicalDisk => DriveKind.PhysicalDisk,
            AddableDevice.KeyStorageDrive => DriveKind.KeyStorage,
            _ => DriveKind.HardDisk,
        };

        DeviceNode? node = FindFreeNode(preferIde: true, forRunning: IsRunning, driveKind);
        if (node is null)
        {
            ScsiControllerPageViewModel controller = AddController();
            Insert(controller);
            node = new DeviceNode(controller.Controller, 0);
        }

        string path = kind switch
        {
            AddableDevice.NewHardDisk => NewDiskPath(),
            AddableDevice.PhysicalDisk => FreePhysicalDisks(null)[0].Path,
            _ => string.Empty,
        };

        var drive = new DriveSettings(DeviceIds.NewId(), driveKind, node.Controller.Id, node.Location, null, path)
        {
            NewDiskBytes = kind == AddableDevice.NewHardDisk ? 127L << 30 : 0,
        };
        return MakeDrivePage(drive, node.Controller, createNew: kind == AddableDevice.NewHardDisk);
    }

    /// <summary>
    /// Makes the default path of a new virtual disk file: the default disk folder of the host and the name of the virtual machine.
    /// </summary>
    /// <returns>The path, for example C:\Disks\Web_1.vhdx.</returns>
    private string NewDiskPath()
    {
        int n = HardwarePages.OfType<HardDiskPageViewModel>().Count();
        string folder = Original.DefaultDiskFolder.TrimEnd('\\');
        string name = Original.General.Name.Length > 0 ? Original.General.Name : "Disk";
        return folder.Length == 0 ? $"{name}_{n}.vhdx" : $@"{folder}\{name}_{n}.vhdx";
    }

    /// <summary>
    /// Makes the page for a drive.
    /// </summary>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The controller of the drive.</param>
    /// <param name="createNew">True to make a new virtual disk file.</param>
    /// <returns>The page.</returns>
    private DrivePageViewModel MakeDrivePage(DriveSettings drive, StorageControllerSettings controller, bool createNew)
    {
        DrivePageViewModel page = drive.Kind switch
        {
            DriveKind.HardDisk => new HardDiskPageViewModel(Original, drive, controller, FreeNodesFor, createNew),
            DriveKind.PhysicalDisk => new PhysicalDiskPageViewModel(Original, drive, controller, FreeNodesFor, FreePhysicalDisks),
            DriveKind.KeyStorage => new KeyStorageDrivePageViewModel(Original, drive, controller, FreeNodesFor),
            _ => new DvdDrivePageViewModel(Original, drive, controller, FreeNodesFor),
        };

        // A move changes the drive count of two controllers.
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DrivePageViewModel.Node))
            {
                RefreshDevicePages();
            }
        };
        return page;
    }

    /// <summary>
    /// Puts a page into the hardware list at the position of its rank.
    /// </summary>
    /// <param name="page">The page.</param>
    private void Insert(SettingsPageViewModel page)
    {
        int index = 0;
        while (index < HardwarePages.Count && HardwarePages[index].SortRank <= page.SortRank)
        {
            index++;
        }

        HardwarePages.Insert(index, page);
    }

    /// <summary>
    /// Sends change events for the summaries of the controllers, because their drive count can change,
    /// and for the device lists of the PCI device and physical disk pages, because the free devices can change.
    /// </summary>
    private void RefreshDevicePages()
    {
        foreach (ScsiControllerPageViewModel controller in HardwarePages.OfType<ScsiControllerPageViewModel>())
        {
            controller.Refresh();
        }

        foreach (PciDevicePageViewModel device in HardwarePages.OfType<PciDevicePageViewModel>())
        {
            device.RefreshChoices();
        }

        foreach (PhysicalDiskPageViewModel disk in HardwarePages.OfType<PhysicalDiskPageViewModel>())
        {
            disk.RefreshChoices();
        }
    }

    /// <summary>
    /// Sorts a list of pages by rank. The sort is stable, so pages with the same rank keep their order.
    /// </summary>
    /// <param name="pages">The pages.</param>
    private static void Sort(ObservableCollection<SettingsPageViewModel> pages)
    {
        var sorted = pages.OrderBy(p => p.SortRank).ToList();
        pages.Clear();
        foreach (SettingsPageViewModel page in sorted)
        {
            pages.Add(page);
        }
    }
}
