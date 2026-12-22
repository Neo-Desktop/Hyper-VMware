using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Conversion.Floppy;
using HyperVmware.Conversion.Import;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Snapshots;
using HyperVmware.Services.Wmi;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Reads and changes virtual machine settings through the Hyper-V WMI namespace root\virtualization\v2.
/// This part of the class reads the settings.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class WmiVmSettingsService : IVmSettingsService
{
    private const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";

    /// <summary>The WMI class of each integration service.</summary>
    private static readonly Dictionary<string, IntegrationServiceKind> IntegrationClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Msvm_ShutdownComponentSettingData"] = IntegrationServiceKind.Shutdown,
        ["Msvm_TimeSyncComponentSettingData"] = IntegrationServiceKind.TimeSync,
        ["Msvm_KvpExchangeComponentSettingData"] = IntegrationServiceKind.DataExchange,
        ["Msvm_HeartbeatComponentSettingData"] = IntegrationServiceKind.Heartbeat,
        ["Msvm_VssComponentSettingData"] = IntegrationServiceKind.Backup,
        ["Msvm_GuestServiceInterfaceComponentSettingData"] = IntegrationServiceKind.GuestServices,
    };

    /// <summary>The names of the generation 1 BIOS boot devices, keyed by BootOrder value.</summary>
    private static readonly string[] BiosBootNames = { "Floppy", "CD", "IDE", "Legacy Network Adapter" };

    private readonly Func<ManagementScope?> _scope;
    private readonly string _hostName;
    private readonly bool _hostIsLocal;
    private readonly VirtualFloppyDisk _floppyDisks;
    private HostPlatform _platform = HostPlatform.Unknown;

    /// <summary>
    /// Makes the service. It uses the WMI connection of a <see cref="WmiHyperVService"/>.
    /// </summary>
    /// <param name="scope">Gives the connected WMI scope, or null when there is no connection.</param>
    /// <param name="hostName">The host name, for error messages.</param>
    /// <param name="hostIsLocal">True when the host is this computer.</param>
    /// <param name="hostFiles">Opens the files on the host. The service uses it to convert floppy disk images to .vfd files.</param>
    public WmiVmSettingsService(Func<ManagementScope?> scope, string hostName, bool hostIsLocal, HostFileMap hostFiles)
    {
        _scope = scope;
        _hostName = hostName;
        _hostIsLocal = hostIsLocal;
        _floppyDisks = new VirtualFloppyDisk(hostFiles);
    }

    /// <inheritdoc />
    public Task<VmHardwareSettings> GetSettingsAsync(string vmId, CancellationToken cancellationToken = default) =>
        ReadAsync(vmId, GetSystemSettings, cancellationToken);

    /// <inheritdoc />
    public async Task<VmHardwareSettings> GetSnapshotSettingsAsync(
        string vmId, VmSnapshotInfo snapshot, CancellationToken cancellationToken = default)
    {
        VmHardwareSettings settings = await ReadAsync(vmId, (scope, id) => GetSnapshot(scope, id, snapshot.Id), cancellationToken).ConfigureAwait(false);

        // A checkpoint does not run. The state of the virtual machine has no effect on its settings.
        return settings with { SnapshotName = snapshot.Name, State = VmState.Off };
    }

    /// <summary>
    /// Reads the settings on a worker thread and gives WMI errors a clear text.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="find">Gets the Msvm_VirtualSystemSettingData to read, from the scope and the virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    private Task<VmHardwareSettings> ReadAsync(
        string vmId, Func<ManagementScope, string, ManagementObject> find, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            ManagementScope scope = RequireScope();
            string id = RequireGuid(vmId);
            try
            {
                using ManagementObject vssd = find(scope, id);
                return ReadSettings(scope, id, vssd, cancellationToken);
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
            {
                throw new HyperVServiceException($"Cannot read the settings from {_hostName}: {ex.Message}", ex);
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Gives the connected scope.
    /// </summary>
    /// <returns>The scope.</returns>
    /// <exception cref="HyperVServiceException">There is no connection.</exception>
    private ManagementScope RequireScope() =>
        _scope() ?? throw new HyperVServiceException("The service is not connected. Connect to a host first.");

    /// <summary>
    /// Makes sure that a virtual machine identifier is a GUID, so that it is safe in a WQL query.
    /// </summary>
    /// <param name="vmId">The identifier.</param>
    /// <returns>The GUID in upper case.</returns>
    /// <exception cref="HyperVServiceException">The identifier is not a GUID.</exception>
    private static string RequireGuid(string vmId) =>
        Guid.TryParse(vmId, out Guid guid)
            ? guid.ToString("D").ToUpperInvariant()
            : throw new HyperVServiceException($"\"{vmId}\" is not a virtual machine identifier.");

    /// <summary>
    /// Gets the realized system settings (not a snapshot) of a virtual machine.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="id">The virtual machine GUID.</param>
    /// <returns>The Msvm_VirtualSystemSettingData object.</returns>
    private static ManagementObject GetSystemSettings(ManagementScope scope, string id) =>
        Single(
            scope,
            $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = '{RealizedSystemType}' AND VirtualSystemIdentifier = '{id}'",
            "the settings of the virtual machine");

    /// <summary>
    /// Gets the system settings of a checkpoint.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="instanceId">The InstanceID of the checkpoint, "Microsoft:" and a GUID.</param>
    /// <returns>The Msvm_VirtualSystemSettingData object.</returns>
    /// <exception cref="HyperVServiceException">The InstanceID is not correct, or the checkpoint does not exist.</exception>
    private static ManagementObject GetSnapshot(ManagementScope scope, string vmId, string instanceId)
    {
        // The GUID check makes the text safe in a WQL query.
        string id = SnapshotWmiText.FromInstanceId(instanceId)
            ?? throw new HyperVServiceException($"\"{instanceId}\" is not a snapshot identifier.");
        return Single(
            scope,
            $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE InstanceID = '{SnapshotWmiText.ToInstanceId(id)}' AND VirtualSystemIdentifier = '{vmId}'",
            "the snapshot");
    }

    /// <summary>
    /// Reads all the settings. The method reads the device settings with one association query,
    /// so that the number of calls to the host stays small also for a remote host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="id">The virtual machine GUID.</param>
    /// <param name="vssd">The Msvm_VirtualSystemSettingData to read: the current settings or a checkpoint.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    private VmHardwareSettings ReadSettings(ManagementScope scope, string id, ManagementObject vssd, CancellationToken cancellationToken)
    {
        using ManagementObject system = Single(scope, $"SELECT * FROM Msvm_ComputerSystem WHERE Name = '{id}'", "the virtual machine");

        var state = (VmState)Convert.ToUInt16(system["EnabledState"]);
        int generation = ReadString(vssd, "VirtualSystemSubType").EndsWith(":1", StringComparison.Ordinal) ? 1 : 2;

        // The virtual switches, keyed by relative path.
        var switches = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject sw in Query(scope, "SELECT * FROM Msvm_VirtualEthernetSwitch"))
        {
            using (sw)
            {
                switches[sw.Path.RelativePath] = ReadString(sw, "ElementName");
            }
        }

        var parts = new DeviceParts();
        using (ManagementObjectCollection related = vssd.GetRelated(null, "Msvm_VirtualSystemSettingDataComponent", null, null, null, null, false, null))
        {
            foreach (ManagementObject item in related)
            {
                cancellationToken.ThrowIfCancellationRequested();
                parts.Add(item);
            }
        }

        try
        {
            ProcessorSettings processor = parts.Processor is { } cpu ? ReadProcessor(cpu) : new ProcessorSettings(1, 0, 100, 100, false, false, 0, false);
            MemorySettings memory = parts.Memory is { } mem ? ReadMemory(mem) : new MemorySettings(1024, false, 512, 1048576, 20, 5000);

            var controllers = BuildControllers(parts);
            var drives = BuildDrives(scope, parts, controllers, cancellationToken);
            var adapters = parts.Adapters.Select(a => BuildAdapter(a, parts, switches)).ToList();
            List<HostGpu> gpus = ReadHostGpus(scope);
            List<HostPciDevice> pciDevices = ReadHostPciDevices(scope, id);
            List<HostPhysicalDisk> physicalDisks = ReadHostPhysicalDisks(scope, id);

            using ManagementObject? defaults = First(scope, "SELECT * FROM Msvm_VirtualSystemManagementServiceSettingData");

            return new VmHardwareSettings
            {
                VmId = id,
                State = Enum.IsDefined(state) ? state : VmState.Other,
                Generation = generation,
                Version = ReadString(vssd, "Version"),
                ConfigurationPath = ReadString(vssd, "ConfigurationDataRoot"),
                DefaultDiskFolder = defaults is null ? string.Empty : ReadString(defaults, "DefaultVirtualHardDiskPath"),
                HostIsLocal = _hostIsLocal,
                Platform = ReadPlatform(scope),
                AvailableSwitches = switches.Values.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList(),
                General = new GeneralSettings(
                    ReadString(vssd, "ElementName"),
                    Read(vssd, "Notes") is string[] notes ? string.Join(Environment.NewLine, notes) : string.Empty,
                    ReadString(vssd, "SwapFileDataRoot")),
                AutomaticActions = new AutomaticActionSettings(
                    (StartupAction)ReadLong(vssd, "AutomaticStartupAction"),
                    ReadDelaySeconds(vssd),
                    (StopAction)ReadLong(vssd, "AutomaticShutdownAction")),
                Checkpoints = new CheckpointSettings(
                    (CheckpointType)ReadLong(vssd, "UserSnapshotType"),
                    Read(vssd, "AutomaticSnapshotsEnabled") as bool?,
                    ReadString(vssd, "SnapshotDataRoot")),
                Firmware = new FirmwareSettings(
                    generation == 1 ? ReadBiosBootOrder(vssd) : ReadUefiBootOrder(scope, vssd),
                    ReadBool(vssd, "SecureBootEnabled"),
                    ReadString(vssd, "SecureBootTemplateId"),
                    ReadBool(vssd, "BIOSNumLock")),
                Security = ReadSecurity(scope, vssd, generation),
                Processor = processor,
                Memory = memory,
                IntegrationServices = parts.IntegrationServices.OrderBy(s => s.Kind).ToList(),
                Controllers = controllers.Select(c => c.Settings).ToList(),
                Drives = drives,
                NetworkAdapters = adapters,
                Floppy = BuildFloppy(parts),
                ComPorts = parts.ComPorts.OrderBy(p => p.Number).ToList(),
                Mmio = new MmioSettings(
                    ReadBool(vssd, "GuestControlledCacheTypes"),
                    Read(vssd, "LowMmioGapSize") is null ? MmioSettings.Default.LowMmioGapMB : ReadLong(vssd, "LowMmioGapSize"),
                    Read(vssd, "HighMmioGapSize") is null ? MmioSettings.Default.HighMmioGapMB : ReadLong(vssd, "HighMmioGapSize")),
                GpuPartitions = BuildGpuPartitions(parts.GpuPartitions, gpus),
                AssignedDevices = BuildAssignedDevices(scope, parts.PciDevices, pciDevices),
                FibreChannelAdapters = BuildFibreChannelAdapters(parts.FcPorts, parts.FcConnections),
                HostFibreChannel = ReadHostFibreChannel(scope),
                AvailableGpus = gpus,
                AvailablePciDevices = pciDevices,
                HostNuma = ReadHostNuma(scope),
                AvailablePhysicalDisks = physicalDisks,
                KeyStorageSupported = ReadKeyStorageSupport(scope, generation),
                Video = parts.Display is { } display ? ReadVideo(display) : null,
                Battery = parts.Battery is { } battery ? new BatterySettings(battery.Path.Path, true) : ReadBatterySupport(scope),
            };
        }
        finally
        {
            parts.Dispose();
        }
    }

    /// <summary>
    /// Gives the Windows version and the processors of the host. They do not change, so the service reads them one time.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The values, or <see cref="HostPlatform.Unknown"/> when the host does not give them.</returns>
    private HostPlatform ReadPlatform(ManagementScope scope)
    {
        if (_platform == HostPlatform.Unknown)
        {
            _platform = WmiHostPlatform.Read(scope);
        }

        return _platform;
    }

    /// <summary>
    /// Reads the processor settings. Hyper-V keeps the reserve and the limit in thousandths of a percent.
    /// </summary>
    /// <param name="cpu">The Msvm_ProcessorSettingData object.</param>
    /// <returns>The processor settings.</returns>
    private static ProcessorSettings ReadProcessor(ManagementBaseObject cpu) => new(
        (int)ReadLong(cpu, "VirtualQuantity"),
        ReadLong(cpu, "Reservation") / 1000.0,
        ReadLong(cpu, "Limit") / 1000.0,
        (int)ReadLong(cpu, "Weight"),
        ReadBool(cpu, "LimitProcessorFeatures"),
        ReadBool(cpu, "ExposeVirtualizationExtensions"),
        (int)ReadLong(cpu, "HwThreadsPerCore"),
        ReadBool(cpu, "EnableHostResourceProtection"))
    {
        CompatibilityForOlderOperatingSystems = ReadBool(cpu, "LimitCPUID"),
        NumaProcessorsPerNode = (int)ReadLong(cpu, "MaxProcessorsPerNumaNode"),
        NumaNodesPerSocket = (int)ReadLong(cpu, "MaxNumaNodesPerSocket"),
    };

    /// <summary>
    /// Reads the memory settings.
    /// </summary>
    /// <param name="mem">The Msvm_MemorySettingData object.</param>
    /// <returns>The memory settings.</returns>
    private static MemorySettings ReadMemory(ManagementBaseObject mem) => new(
        ReadLong(mem, "VirtualQuantity"),
        ReadBool(mem, "DynamicMemoryEnabled"),
        ReadLong(mem, "Reservation"),
        ReadLong(mem, "Limit"),
        (int)ReadLong(mem, "TargetMemoryBuffer"),
        (int)ReadLong(mem, "Weight"))
    {
        NumaMemoryPerNodeMB = ReadLong(mem, "MaxMemoryBlocksPerNumaNode"),
    };

    /// <summary>
    /// Reads the virtual NUMA topology that matches the hardware of the host. Hyper-V puts these values into the default
    /// processor and memory settings. The "Use Hardware Topology" buttons of the dialog use them.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The topology, or null when the host does not give it.</returns>
    private static NumaTopology? ReadHostNuma(ManagementScope scope)
    {
        try
        {
            using ManagementObject? cpu = First(scope, "SELECT * FROM Msvm_ProcessorSettingData WHERE InstanceID LIKE '%Default'");
            using ManagementObject? mem = First(scope, "SELECT * FROM Msvm_MemorySettingData WHERE InstanceID LIKE '%Default'");
            if (cpu is null || mem is null)
            {
                return null;
            }

            var topology = new NumaTopology(
                (int)ReadLong(cpu, "MaxProcessorsPerNumaNode"),
                (int)ReadLong(cpu, "MaxNumaNodesPerSocket"),
                ReadLong(mem, "MaxMemoryBlocksPerNumaNode"));
            return topology.ProcessorsPerNode > 0 && topology.NodesPerSocket > 0 && topology.MemoryPerNodeMB > 0 ? topology : null;
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the screen resolution of the synthetic display controller.
    /// </summary>
    /// <param name="display">The Msvm_SyntheticDisplayControllerSettingData object.</param>
    /// <returns>The display settings.</returns>
    private static VideoSettings ReadVideo(ManagementObject display)
    {
        long type = ReadLong(display, "ResolutionType");
        var mode = Enum.IsDefined(typeof(VideoResolutionMode), (byte)type) ? (VideoResolutionMode)type : VideoResolutionMode.Maximum;
        int width = (int)ReadLong(display, "HorizontalResolution");
        int height = (int)ReadLong(display, "VerticalResolution");
        return new VideoSettings(display.Path.Path, mode, width > 0 ? width : 1024, height > 0 ? height : 768);
    }

    /// <summary>
    /// Tells if the host can give a virtual battery to a virtual machine. Windows 10 version 1709 and later have the
    /// Msvm_BatterySettingData class with a default object.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>A battery that is off when the host supports it, or null when it does not.</returns>
    private static BatterySettings? ReadBatterySupport(ManagementScope scope)
    {
        try
        {
            using ManagementObject? template = First(scope, "SELECT * FROM Msvm_BatterySettingData WHERE InstanceID LIKE '%Default'");
            return template is null ? null : new BatterySettings(null, false);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the automatic start delay. Hyper-V keeps it as a DMTF time interval.
    /// </summary>
    /// <param name="vssd">The system settings.</param>
    /// <returns>The delay in seconds.</returns>
    private static int ReadDelaySeconds(ManagementBaseObject vssd)
    {
        string text = ReadString(vssd, "AutomaticStartupActionDelay");
        if (text.Length == 0)
        {
            return 0;
        }

        try
        {
            return (int)ManagementDateTimeConverter.ToTimeSpan(text).TotalSeconds;
        }
        catch (ArgumentOutOfRangeException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Reads the generation 1 BIOS boot order.
    /// </summary>
    /// <param name="vssd">The system settings.</param>
    /// <returns>The boot entries.</returns>
    private static List<BootEntry> ReadBiosBootOrder(ManagementBaseObject vssd)
    {
        ushort[] order = Read(vssd, "BootOrder") as ushort[] ?? new ushort[] { 1, 2, 3, 0 };
        return order
            .Where(v => v < BiosBootNames.Length)
            .Select(v => new BootEntry(v.ToString(System.Globalization.CultureInfo.InvariantCulture), BiosBootNames[v]))
            .ToList();
    }

    /// <summary>
    /// Reads the generation 2 UEFI boot order. Each entry is an Msvm_BootSourceSettingData object.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="vssd">The system settings.</param>
    /// <returns>The boot entries.</returns>
    private static List<BootEntry> ReadUefiBootOrder(ManagementScope scope, ManagementBaseObject vssd)
    {
        var result = new List<BootEntry>();
        if (Read(vssd, "BootSourceOrder") is not string[] paths)
        {
            return result;
        }

        foreach (string path in paths)
        {
            try
            {
                using ManagementObject source = Get(scope, path);
                string text = ReadString(source, "BootSourceDescription");
                result.Add(new BootEntry(path, text.Length > 0 ? text : ReadString(source, "ElementName")));
            }
            catch (ManagementException)
            {
                result.Add(new BootEntry(path, "Unknown boot device"));
            }
        }

        return result;
    }

    /// <summary>
    /// Reads the security settings: TPM, encryption, shielding, the key protector and the HGS client state of the host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="vssd">The system settings.</param>
    /// <param name="generation">The generation. Generation 1 has no security settings.</param>
    /// <returns>The security settings. All values are false when the host has no security settings.</returns>
    private static SecuritySettings ReadSecurity(ManagementScope scope, ManagementObject vssd, int generation)
    {
        using ManagementObjectCollection items = vssd.GetRelated("Msvm_SecuritySettingData");
        foreach (ManagementObject item in items)
        {
            using (item)
            {
                var security = new SecuritySettings(ReadBool(item, "TpmEnabled"), ReadBool(item, "EncryptStateAndVmMigrationTraffic"))
                {
                    Shielded = ReadBool(item, "ShieldingRequested"),
                };

                // The key protector and the HGS client are only necessary for the Security page of generation 2.
                return generation == 1 ? security : security with
                {
                    KeyProtector = WmiHostGuardian.Describe(scope, ReadKeyProtector(scope, item)),
                    Host = WmiHostGuardian.ReadHost(scope),
                };
            }
        }

        return new SecuritySettings(false, false);
    }

    /// <summary>
    /// Reads the raw key protector of a virtual machine. Errors give null (no key protector).
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="securitySettings">The Msvm_SecuritySettingData object of the virtual machine.</param>
    /// <returns>The raw bytes, or null.</returns>
    private static byte[]? ReadKeyProtector(ManagementScope scope, ManagementBaseObject securitySettings)
    {
        try
        {
            using ManagementObject service = Single(scope, "SELECT * FROM Msvm_SecurityService", "the security service");
            using ManagementBaseObject output = Invoke(
                scope, service, "GetKeyProtector", p => p["SecuritySettingData"] = Text(securitySettings), "Read the key protector", CancellationToken.None);
            return output["KeyProtector"] as byte[];
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or HyperVServiceException)
        {
            return null;
        }
    }

    /// <summary>
    /// Makes the controller list. IDE controllers get their number from their address.
    /// SCSI controllers get their number from their order.
    /// </summary>
    /// <param name="parts">The device objects.</param>
    /// <returns>The controllers with their relative paths.</returns>
    private static List<(string RelativePath, StorageControllerSettings Settings)> BuildControllers(DeviceParts parts)
    {
        var result = new List<(string, StorageControllerSettings)>();
        foreach (ManagementObject ide in parts.IdeControllers)
        {
            int number = int.TryParse(ReadString(ide, "Address"), out int n) ? n : result.Count;
            result.Add((ide.Path.RelativePath, new StorageControllerSettings(ide.Path.Path, ControllerKind.Ide, number)));
        }

        int scsi = 0;
        foreach (ManagementObject controller in parts.ScsiControllers.OrderBy(c => ReadString(c, "InstanceID"), StringComparer.OrdinalIgnoreCase))
        {
            result.Add((controller.Path.RelativePath, new StorageControllerSettings(controller.Path.Path, ControllerKind.Scsi, scsi++)));
        }

        return result.OrderBy(r => r.Item2.Kind).ThenBy(r => r.Item2.Number).ToList();
    }

    /// <summary>
    /// Makes the drive list. Each drive gets its controller and its media (VHD, VHDX or ISO file).
    /// The method also reads the size of each virtual hard disk.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="parts">The device objects.</param>
    /// <param name="controllers">The controllers with their relative paths.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The drives, sorted by controller and location.</returns>
    private List<DriveSettings> BuildDrives(
        ManagementScope scope,
        DeviceParts parts,
        List<(string RelativePath, StorageControllerSettings Settings)> controllers,
        CancellationToken cancellationToken)
    {
        var controllerByPath = controllers.ToDictionary(c => c.RelativePath, c => c.Settings, StringComparer.OrdinalIgnoreCase);
        var mediaByDrive = new Dictionary<string, ManagementObject>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject media in parts.Media)
        {
            mediaByDrive.TryAdd(RelativePath(ReadString(media, "Parent")), media);
        }

        using ManagementObject? images = First(scope, "SELECT * FROM Msvm_ImageManagementService");
        var result = new List<(StorageControllerSettings Controller, DriveSettings Drive)>();
        foreach ((ManagementObject drive, DriveKind kind) in parts.Drives)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!controllerByPath.TryGetValue(RelativePath(ReadString(drive, "Parent")), out StorageControllerSettings? controller))
            {
                // A drive on a controller that the dialog does not show as a controller.
                continue;
            }

            mediaByDrive.TryGetValue(drive.Path.RelativePath, out ManagementObject? media);

            // A physical disk has no media object: the drive itself points to the host disk.
            string path = kind == DriveKind.PhysicalDisk
                ? ReadFirst(drive, "HostResource")
                : media is null ? string.Empty : ReadFirst(media, "HostResource");
            int location = int.TryParse(ReadString(drive, "AddressOnParent"), out int l) ? l : 0;

            bool disk = kind == DriveKind.HardDisk;
            var settings = new DriveSettings(drive.Path.Path, kind, controller.Id, location, media?.Path.Path, path)
            {
                CapacityBytes = disk && images is not null && path.Length > 0
                    ? ReadDiskCapacity(scope, images, path, cancellationToken)
                    : 0,
                MinimumIops = disk && media is not null ? ReadLong(media, "IOPSReservation") : 0,
                MaximumIops = disk && media is not null ? ReadLong(media, "IOPSLimit") : 0,
                SharedDisk = disk && media is not null && ReadBool(media, "PersistentReservationsSupported"),
            };
            result.Add((controller, settings));
        }

        return result
            .OrderBy(r => r.Controller.Kind).ThenBy(r => r.Controller.Number).ThenBy(r => r.Drive.Location)
            .Select(r => r.Drive)
            .ToList();
    }

    /// <summary>
    /// Makes the floppy drive settings from the diskette drive object and its media.
    /// </summary>
    /// <param name="parts">The device objects.</param>
    /// <returns>The floppy drive, or null when the virtual machine has no floppy drive (generation 2).</returns>
    private static FloppyDriveSettings? BuildFloppy(DeviceParts parts)
    {
        if (parts.FloppyDrive is not { } drive)
        {
            return null;
        }

        string drivePath = drive.Path.RelativePath;
        ManagementObject? media = parts.Media.FirstOrDefault(m =>
            ReadString(m, "ResourceSubType") == FloppyMediaType
            && string.Equals(RelativePath(ReadString(m, "Parent")), drivePath, StringComparison.OrdinalIgnoreCase));
        return new FloppyDriveSettings(drive.Path.Path, media?.Path.Path, media is null ? string.Empty : ReadFirst(media, "HostResource"));
    }

    /// <summary>
    /// Reads the virtual size of a VHD or VHDX file. The method gives zero when the host cannot read the file.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="images">The Msvm_ImageManagementService object.</param>
    /// <param name="path">The file path on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The size in bytes, or zero.</returns>
    private static long ReadDiskCapacity(ManagementScope scope, ManagementObject images, string path, CancellationToken cancellationToken)
    {
        try
        {
            using ManagementBaseObject output = Invoke(
                scope, images, "GetVirtualHardDiskSettingData", p => p["Path"] = path, "Read the disk size", cancellationToken);
            return CimXml.ReadNumber(output["SettingData"] as string, "MaxInternalSize");
        }
        catch (Exception ex) when (ex is HyperVServiceException or ManagementException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Makes the settings of one network adapter from its port object, its connection object and the port features.
    /// </summary>
    /// <param name="adapter">The port object and the legacy flag.</param>
    /// <param name="parts">The device objects.</param>
    /// <param name="switches">The virtual switch names, keyed by relative path.</param>
    /// <returns>The adapter settings.</returns>
    private static NetworkAdapterSettings BuildAdapter(
        (ManagementObject Port, bool Legacy) adapter, DeviceParts parts, Dictionary<string, string> switches)
    {
        ManagementObject port = adapter.Port;
        parts.Connections.TryGetValue(port.Path.RelativePath, out ManagementObject? connection);

        string switchName = string.Empty;
        if (connection is not null && ReadLong(connection, "EnabledState") != 3)
        {
            switches.TryGetValue(RelativePath(ReadFirst(connection, "HostResource")), out string? name);
            switchName = name ?? string.Empty;
        }

        var result = new NetworkAdapterSettings(port.Path.Path, connection?.Path.Path, ReadString(port, "ElementName"), adapter.Legacy, switchName)
        {
            StaticMac = ReadBool(port, "StaticMacAddress"),
            MacAddress = ReadString(port, "Address"),
            DeviceNaming = !adapter.Legacy && ReadBool(port, "DeviceNamingEnabled"),
            ProtectedNetwork = adapter.Legacy || Read(port, "ClusterMonitored") is not false,
        };

        return connection is null ? result : ReadPortFeatures(connection, result);
    }

    /// <summary>
    /// Reads the switch port features (VLAN, bandwidth, security and offload) of a connection.
    /// </summary>
    /// <param name="connection">The Msvm_EthernetPortAllocationSettingData object.</param>
    /// <param name="adapter">The adapter settings without features.</param>
    /// <returns>The adapter settings with features.</returns>
    private static NetworkAdapterSettings ReadPortFeatures(ManagementObject connection, NetworkAdapterSettings adapter)
    {
        using ManagementObjectCollection related = connection.GetRelated();
        foreach (ManagementObject feature in related)
        {
            using (feature)
            {
                adapter = feature.ClassPath.ClassName switch
                {
                    VlanClass => ReadVlan(feature, adapter),
                    BandwidthClass => adapter with
                    {
                        MinimumBandwidthMbps = ReadLong(feature, "Reservation") / BitsPerMegabit,
                        MaximumBandwidthMbps = ReadLong(feature, "Limit") / BitsPerMegabit,
                        BandwidthWeight = (int)ReadLong(feature, "Weight"),
                    },
                    SecurityClass => adapter with
                    {
                        MacSpoofing = ReadBool(feature, "AllowMacSpoofing"),
                        DhcpGuard = ReadBool(feature, "EnableDhcpGuard"),
                        RouterGuard = ReadBool(feature, "EnableRouterGuard"),
                        AllowTeaming = ReadBool(feature, "AllowTeaming"),
                        Mirroring = (PortMirroringMode)ReadLong(feature, "MonitorMode"),
                    },
                    OffloadClass => adapter with
                    {
                        VmqEnabled = ReadLong(feature, "VMQOffloadWeight") > 0,
                        SriovEnabled = ReadLong(feature, "IOVOffloadWeight") > 0,
                    },
                    _ => adapter,
                };
            }
        }

        return adapter;
    }

    /// <summary>
    /// Reads the VLAN feature of a switch port: access, trunk or private mode.
    /// </summary>
    /// <param name="feature">The Msvm_EthernetSwitchPortVlanSettingData object.</param>
    /// <param name="adapter">The adapter settings without the VLAN values.</param>
    /// <returns>The adapter settings with the VLAN values.</returns>
    private static NetworkAdapterSettings ReadVlan(ManagementBaseObject feature, NetworkAdapterSettings adapter)
    {
        var mode = (VlanMode)ReadLong(feature, "OperationMode");
        var privateMode = (PrivateVlanMode)ReadLong(feature, "PvlanMode");
        return adapter with
        {
            VlanMode = Enum.IsDefined(mode) ? mode : VlanMode.Access,
            VlanId = mode == VlanMode.Access ? (int)ReadLong(feature, "AccessVlanId") : 0,
            NativeVlanId = (int)ReadLong(feature, "NativeVlanId"),
            TrunkVlanIds = SettingsRules.VlanIdList.Format(Read(feature, "TrunkVlanIdArray") as ushort[]),
            PrivateVlanMode = Enum.IsDefined(privateMode) ? privateMode : PrivateVlanMode.Isolated,
            PrimaryVlanId = (int)ReadLong(feature, "PrimaryVlanId"),
            SecondaryVlanId = (int)ReadLong(feature, "SecondaryVlanId"),
            SecondaryVlanIds = SettingsRules.VlanIdList.Format(Read(feature, "SecondaryVlanIdArray") as ushort[]),
        };
    }

    /// <summary>
    /// Sorts the device objects of a virtual machine by type. The class keeps the objects that it needs and releases the others.
    /// </summary>
    private sealed class DeviceParts : IDisposable
    {
        private readonly List<ManagementObject> _kept = new();

        /// <summary>The processor settings.</summary>
        public ManagementObject? Processor { get; private set; }

        /// <summary>The memory settings.</summary>
        public ManagementObject? Memory { get; private set; }

        /// <summary>The IDE controllers.</summary>
        public List<ManagementObject> IdeControllers { get; } = new();

        /// <summary>The SCSI controllers.</summary>
        public List<ManagementObject> ScsiControllers { get; } = new();

        /// <summary>The hard disk drives, DVD drives, physical disk drives and the key storage drive.</summary>
        public List<(ManagementObject Drive, DriveKind Kind)> Drives { get; } = new();

        /// <summary>The disk and ISO media.</summary>
        public List<ManagementObject> Media { get; } = new();

        /// <summary>The network adapter ports. Legacy is true for an emulated adapter.</summary>
        public List<(ManagementObject Port, bool Legacy)> Adapters { get; } = new();

        /// <summary>The switch connections, keyed by the relative path of their port.</summary>
        public Dictionary<string, ManagementObject> Connections { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The integration services.</summary>
        public List<IntegrationServiceSetting> IntegrationServices { get; } = new();

        /// <summary>The COM ports.</summary>
        public List<ComPortSettings> ComPorts { get; } = new();

        /// <summary>The diskette (floppy) drive. Null when the virtual machine has none.</summary>
        public ManagementObject? FloppyDrive { get; private set; }

        /// <summary>The GPU partition adapters.</summary>
        public List<ManagementObject> GpuPartitions { get; } = new();

        /// <summary>The assigned PCI Express devices.</summary>
        public List<ManagementObject> PciDevices { get; } = new();

        /// <summary>The virtual Fibre Channel adapters.</summary>
        public List<ManagementObject> FcPorts { get; } = new();

        /// <summary>The SAN connections of the Fibre Channel adapters, keyed by the relative path of their adapter.</summary>
        public Dictionary<string, ManagementObject> FcConnections { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The synthetic display controller. Null when the virtual machine has none.</summary>
        public ManagementObject? Display { get; private set; }

        /// <summary>The virtual battery. Null when the virtual machine has none.</summary>
        public ManagementObject? Battery { get; private set; }

        /// <summary>
        /// Sorts one object into the correct list, or releases it when the dialog does not use it.
        /// </summary>
        /// <param name="item">The object.</param>
        public void Add(ManagementObject item)
        {
            string className = item.ClassPath.ClassName;
            if (IntegrationClasses.TryGetValue(className, out IntegrationServiceKind kind))
            {
                IntegrationServices.Add(new IntegrationServiceSetting(item.Path.Path, kind, ReadLong(item, "EnabledState") == 2));
                item.Dispose();
                return;
            }

            if (IsKeyStorageType(ReadString(item, "ResourceSubType")))
            {
                Drives.Add((Keep(item), DriveKind.KeyStorage));
                return;
            }

            switch (className)
            {
                case "Msvm_ProcessorSettingData":
                    Processor = Keep(item);
                    return;
                case "Msvm_MemorySettingData":
                    Memory = Keep(item);
                    return;
                case "Msvm_SyntheticEthernetPortSettingData":
                    Adapters.Add((Keep(item), false));
                    return;
                case "Msvm_EmulatedEthernetPortSettingData":
                    Adapters.Add((Keep(item), true));
                    return;
                case "Msvm_EthernetPortAllocationSettingData":
                    Connections[RelativePath(ReadString(item, "Parent"))] = Keep(item);
                    return;
                case "Msvm_StorageAllocationSettingData":
                    if (ReadString(item, "ResourceSubType") is HardDiskMediaType or DvdMediaType or FloppyMediaType)
                    {
                        Media.Add(Keep(item));
                        return;
                    }

                    break;
                case GpuPartitionClass:
                    GpuPartitions.Add(Keep(item));
                    return;
                case PciExpressClass:
                    PciDevices.Add(Keep(item));
                    return;
                case WmiFibreChannel.PortClass:
                    FcPorts.Add(Keep(item));
                    return;
                case WmiFibreChannel.ConnectionClass:
                    FcConnections[SafeRelativePath(ReadString(item, "Parent"))] = Keep(item);
                    return;
                case "Msvm_SyntheticDisplayControllerSettingData" when Display is null:
                    Display = Keep(item);
                    return;
                case "Msvm_BatterySettingData" when Battery is null:
                    Battery = Keep(item);
                    return;
                case "Msvm_SerialPortSettingData":
                    string name = ReadString(item, "ElementName");
                    int number = int.TryParse(name.AsSpan(name.LastIndexOf(' ') + 1), out int n) ? n : ComPorts.Count + 1;
                    ComPorts.Add(new ComPortSettings(item.Path.Path, number, ReadFirst(item, "Connection")));
                    break;
                case "Msvm_ResourceAllocationSettingData":
                    switch (ReadString(item, "ResourceSubType"))
                    {
                        case IdeControllerType:
                            IdeControllers.Add(Keep(item));
                            return;
                        case ScsiControllerType:
                            ScsiControllers.Add(Keep(item));
                            return;
                        case DiskDriveType:
                            Drives.Add((Keep(item), DriveKind.HardDisk));
                            return;
                        case DvdDriveType:
                            Drives.Add((Keep(item), DriveKind.Dvd));
                            return;
                        case PhysicalDiskType:
                            Drives.Add((Keep(item), DriveKind.PhysicalDisk));
                            return;
                        case FloppyDriveType when FloppyDrive is null:
                            FloppyDrive = Keep(item);
                            return;
                    }

                    break;
            }

            item.Dispose();
        }

        /// <summary>
        /// Releases all the kept objects.
        /// </summary>
        public void Dispose()
        {
            foreach (ManagementObject item in _kept)
            {
                item.Dispose();
            }

            _kept.Clear();
        }

        /// <summary>
        /// Keeps an object until <see cref="Dispose"/>.
        /// </summary>
        /// <param name="item">The object.</param>
        /// <returns>The same object.</returns>
        private ManagementObject Keep(ManagementObject item)
        {
            _kept.Add(item);
            return item;
        }
    }
}
