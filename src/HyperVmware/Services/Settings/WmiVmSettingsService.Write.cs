using System.Management;
using HyperVmware.Conversion.Floppy;
using HyperVmware.Conversion.Model;
using HyperVmware.Models.Settings;
using HyperVmware.Networking;
using HyperVmware.SettingsRules;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// This part of the class sends the changes to the host.
/// </summary>
public sealed partial class WmiVmSettingsService
{
    private const string IdeControllerType = "Microsoft:Hyper-V:Emulated IDE Controller";
    private const string ScsiControllerType = "Microsoft:Hyper-V:Synthetic SCSI Controller";
    private const string DiskDriveType = "Microsoft:Hyper-V:Synthetic Disk Drive";
    private const string DvdDriveType = "Microsoft:Hyper-V:Synthetic DVD Drive";
    private const string HardDiskMediaType = "Microsoft:Hyper-V:Virtual Hard Disk";
    private const string DvdMediaType = "Microsoft:Hyper-V:Virtual CD/DVD Disk";
    private const string FloppyDriveType = "Microsoft:Hyper-V:Synthetic Diskette Drive";
    private const string FloppyMediaType = "Microsoft:Hyper-V:Virtual Floppy Disk";
    private const string SyntheticPortType = "Microsoft:Hyper-V:Synthetic Ethernet Port";
    private const string EmulatedPortType = "Microsoft:Hyper-V:Emulated Ethernet Port";
    private const string ConnectionType = "Microsoft:Hyper-V:Ethernet Connection";
    private const string VlanClass = "Msvm_EthernetSwitchPortVlanSettingData";
    private const string BandwidthClass = "Msvm_EthernetSwitchPortBandwidthSettingData";
    private const string SecurityClass = "Msvm_EthernetSwitchPortSecuritySettingData";
    private const string OffloadClass = "Msvm_EthernetSwitchPortOffloadSettingData";
    private const long BitsPerMegabit = 1_000_000;
    private const ushort EnabledStateOn = 2;
    private const ushort EnabledStateOff = 3;

    /// <summary>
    /// The switch port features that the dialog can change. Each feature tells when the adapter needs it,
    /// when it changed, and how to fill its settings object. One code path adds, changes and removes all the features.
    /// </summary>
    private static readonly PortFeature[] PortFeatures =
    {
        new(
            VlanClass,
            n => n.HasVlan,
            (a, b) => a.VlanMode != b.VlanMode || a.VlanId != b.VlanId || a.NativeVlanId != b.NativeVlanId || a.TrunkVlanIds != b.TrunkVlanIds
                || a.PrivateVlanMode != b.PrivateVlanMode || a.PrimaryVlanId != b.PrimaryVlanId || a.SecondaryVlanId != b.SecondaryVlanId
                || a.SecondaryVlanIds != b.SecondaryVlanIds,
            FillVlan),
        new(
            BandwidthClass,
            n => n.MinimumBandwidthMbps > 0 || n.MaximumBandwidthMbps > 0 || n.BandwidthWeight > 0,
            (a, b) => a.MinimumBandwidthMbps != b.MinimumBandwidthMbps || a.MaximumBandwidthMbps != b.MaximumBandwidthMbps
                || a.BandwidthWeight != b.BandwidthWeight,
            (o, n) =>
            {
                Write(o, "Reservation", n.MinimumBandwidthMbps * BitsPerMegabit);
                Write(o, "Limit", n.MaximumBandwidthMbps * BitsPerMegabit);
                TryWrite(o, "Weight", n.BandwidthWeight);
            }),
        new(
            SecurityClass,
            n => n.MacSpoofing || n.DhcpGuard || n.RouterGuard || n.AllowTeaming || n.Mirroring != PortMirroringMode.None,
            (a, b) => a.MacSpoofing != b.MacSpoofing || a.DhcpGuard != b.DhcpGuard || a.RouterGuard != b.RouterGuard
                || a.AllowTeaming != b.AllowTeaming || a.Mirroring != b.Mirroring,
            (o, n) =>
            {
                Write(o, "AllowMacSpoofing", n.MacSpoofing);
                Write(o, "EnableDhcpGuard", n.DhcpGuard);
                Write(o, "EnableRouterGuard", n.RouterGuard);
                Write(o, "AllowTeaming", n.AllowTeaming);
                Write(o, "MonitorMode", (byte)n.Mirroring);
            }),
        new(
            OffloadClass,
            n => !n.VmqEnabled || n.SriovEnabled,
            (a, b) => a.VmqEnabled != b.VmqEnabled || a.SriovEnabled != b.SriovEnabled,
            (o, n) =>
            {
                Write(o, "VMQOffloadWeight", n.VmqEnabled ? 100 : 0);
                Write(o, "IOVOffloadWeight", n.SriovEnabled ? 100 : 0);
            }),
    };

    /// <inheritdoc />
    public Task ApplyAsync(VmHardwareSettings original, VmHardwareSettings edited, CancellationToken cancellationToken = default)
    {
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(original, edited);
        if (plan.IsEmpty)
        {
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            ManagementScope scope = RequireScope();
            string id = RequireGuid(edited.VmId);
            try
            {
                new ApplyRun(scope, id, plan, original, edited, _floppyDisks, cancellationToken).Run();
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
            {
                throw new HyperVServiceException($"Cannot change the settings on {_hostName}: {ex.Message}", ex);
            }
            catch (ConversionException ex)
            {
                throw new HyperVServiceException(ex.Message, ex);
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Puts the VLAN values of an adapter into a VLAN feature object. Each mode writes only its own values,
    /// and the values of the other modes go back to zero, so that Hyper-V does not refuse the object.
    /// </summary>
    /// <param name="feature">The Msvm_EthernetSwitchPortVlanSettingData object.</param>
    /// <param name="adapter">The adapter settings.</param>
    private static void FillVlan(ManagementBaseObject feature, NetworkAdapterSettings adapter)
    {
        VlanMode mode = adapter.VlanMode;
        Write(feature, "OperationMode", (uint)mode);
        Write(feature, "AccessVlanId", (ushort)(mode == VlanMode.Access ? adapter.VlanId : 0));
        Write(feature, "NativeVlanId", (ushort)(mode == VlanMode.Trunk ? adapter.NativeVlanId : 0));
        Write(feature, "TrunkVlanIdArray", mode == VlanMode.Trunk ? VlanIds(adapter.TrunkVlanIds) : Array.Empty<ushort>());

        bool isPrivate = mode == VlanMode.Private;
        bool promiscuous = isPrivate && adapter.PrivateVlanMode == PrivateVlanMode.Promiscuous;
        Write(feature, "PvlanMode", isPrivate ? (uint)adapter.PrivateVlanMode : 0u);
        Write(feature, "PrimaryVlanId", (ushort)(isPrivate ? adapter.PrimaryVlanId : 0));
        Write(feature, "SecondaryVlanId", (ushort)(isPrivate && !promiscuous ? adapter.SecondaryVlanId : 0));
        Write(feature, "SecondaryVlanIdArray", promiscuous ? VlanIds(adapter.SecondaryVlanIds) : Array.Empty<ushort>());
    }

    /// <summary>
    /// Reads a VLAN list text that the dialog validated.
    /// </summary>
    /// <param name="text">The list text, for example "10,20,30-40".</param>
    /// <returns>The identifiers.</returns>
    /// <exception cref="HyperVServiceException">The text is not a correct list.</exception>
    private static ushort[] VlanIds(string text) =>
        SettingsRules.VlanIdList.TryParse(text, out ushort[] ids) is { } error ? throw new HyperVServiceException(error) : ids;

    /// <summary>
    /// Puts the Storage QoS values and the shared disk value of a hard disk into its media object.
    /// </summary>
    /// <param name="media">The Msvm_StorageAllocationSettingData object.</param>
    /// <param name="drive">The drive settings.</param>
    private static void FillDiskMedia(ManagementBaseObject media, DriveSettings drive)
    {
        Write(media, "IOPSReservation", (ulong)drive.MinimumIops);
        Write(media, "IOPSLimit", (ulong)drive.MaximumIops);
        TryWrite(media, "PersistentReservationsSupported", drive.SharedDisk);
    }

    /// <summary>
    /// Tells if the media object of a hard disk needs values that are not the defaults: Storage QoS or a shared disk.
    /// </summary>
    /// <param name="drive">The drive settings.</param>
    /// <returns>True when <see cref="FillDiskMedia"/> must run.</returns>
    private static bool HasDiskMediaValues(DriveSettings drive) =>
        drive.Kind == DriveKind.HardDisk && (drive.MinimumIops > 0 || drive.MaximumIops > 0 || drive.SharedDisk);

    /// <summary>
    /// Tells if the media values of a hard disk changed: Storage QoS or the shared disk value.
    /// </summary>
    /// <param name="old">The drive before the change.</param>
    /// <param name="now">The drive after the change.</param>
    /// <returns>True when the media object must change.</returns>
    private static bool DiskMediaValuesChanged(DriveSettings old, DriveSettings now) =>
        now.Kind == DriveKind.HardDisk
        && (old.MinimumIops != now.MinimumIops || old.MaximumIops != now.MaximumIops || old.SharedDisk != now.SharedDisk);

    /// <summary>
    /// One switch port feature that the dialog can change.
    /// </summary>
    /// <param name="ClassName">The WMI class of the feature settings.</param>
    /// <param name="IsNeeded">Tells if the adapter needs a feature object. When not needed, the host default applies.</param>
    /// <param name="HasChanged">Tells if the feature values are different between two adapters.</param>
    /// <param name="Fill">Puts the adapter values into the feature object.</param>
    private sealed record PortFeature(
        string ClassName,
        Func<NetworkAdapterSettings, bool> IsNeeded,
        Func<NetworkAdapterSettings, NetworkAdapterSettings, bool> HasChanged,
        Action<ManagementBaseObject, NetworkAdapterSettings> Fill);

    /// <summary>
    /// Does the steps of one apply operation. The class keeps the management services
    /// and the map from temporary identifiers to the paths that the host gives.
    /// </summary>
    private sealed partial class ApplyRun
    {
        private readonly ManagementScope _scope;
        private readonly string _vmId;
        private readonly VmSettingsChangePlan _plan;
        private readonly VmHardwareSettings _original;
        private readonly VmHardwareSettings _edited;
        private readonly VirtualFloppyDisk _floppyDisks;
        private readonly Dictionary<string, string> _newPaths = new(StringComparer.Ordinal);

        /// <summary>The path of the .vfd file that the floppy drive gets. <see cref="PrepareFloppy"/> sets it.</summary>
        private string _floppyPath = string.Empty;

        /// <summary>The token to stop the run. <see cref="MoveDrives"/> replaces it while drives are not attached.</summary>
        private CancellationToken _token;

        /// <summary>
        /// Makes the run.
        /// </summary>
        /// <param name="scope">The connected WMI scope.</param>
        /// <param name="vmId">The virtual machine GUID.</param>
        /// <param name="plan">The changes.</param>
        /// <param name="original">The settings before the edit.</param>
        /// <param name="edited">The settings after the edit.</param>
        /// <param name="floppyDisks">Converts a floppy disk image of another format to a .vfd file.</param>
        /// <param name="token">Token to stop the operation.</param>
        public ApplyRun(
            ManagementScope scope, string vmId, VmSettingsChangePlan plan, VmHardwareSettings original, VmHardwareSettings edited,
            VirtualFloppyDisk floppyDisks, CancellationToken token)
        {
            _floppyDisks = floppyDisks;
            _scope = scope;
            _vmId = vmId;
            _plan = plan;
            _original = original;
            _edited = edited;
            _token = token;
        }

        /// <summary>
        /// Does all the steps: first the floppy disk conversion, then the removals, the new controllers and the moved drives,
        /// then the system, processor, memory and security settings, then the integration services, then the new and changed devices.
        /// The conversion goes first, so that a file that the converter cannot read stops the run before Hyper-V changes.
        /// </summary>
        public void Run()
        {
            PrepareFloppy();
            using ManagementObject service = Single(_scope, "SELECT * FROM Msvm_VirtualSystemManagementService", "the management service");

            RemoveDevices(service);

            // A moved drive needs its new controller, and a controller that lost its drives to a move can go only after the move.
            AddControllers(service);
            MoveDrives(service);
            Remove(service, _plan.RemovedControllers.Where(HadMovedDrive).Select(c => c.Id), "Remove the controllers");

            if (_plan.SystemChanged || _plan.MmioChanged || _replacedBootEntries.Count > 0)
            {
                ApplySystem(service);
            }

            ApplyProcessorAndMemory(service);
            if (_plan.SecurityChanged)
            {
                ApplySecurity();
            }

            ModifyEach(service, _plan.ChangedIntegrationServices, s => s.Id, (o, s) => Write(o, "EnabledState", s.Enabled ? EnabledStateOn : EnabledStateOff), "Change the integration services");
            ModifyEach(service, _plan.ChangedComPorts, p => p.Id, (o, p) => Write(o, "Connection", new[] { p.PipePath }), "Change the COM ports");

            ApplyDisplayAndBattery(service);
            AddDrives(service);
            ChangeDrives(service);
            ChangeFloppy(service);
            AddAdapters(service);
            ChangeAdapters(service);
            ApplyPassthrough(service);
            ApplyFibreChannel(service);
        }

        /// <summary>
        /// Removes the devices that the user removed. Media go first, then drives, then controllers,
        /// because Hyper-V does not remove a parent that has children.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void RemoveDevices(ManagementObject service)
        {
            Remove(service, _plan.RemovedDrives.Where(d => d.MediaId is not null).Select(d => d.MediaId!), "Remove the disk media");
            Remove(service, _plan.RemovedDrives.Select(d => d.Id), "Remove the drives");
            Remove(service, _plan.RemovedControllers.Where(c => !HadMovedDrive(c)).Select(c => c.Id), "Remove the controllers");
            Remove(service, _plan.RemovedAdapters.Where(n => n.ConnectionId is not null).Select(n => n.ConnectionId!), "Disconnect the network adapters");
            Remove(service, _plan.RemovedAdapters.Select(n => n.Id), "Remove the network adapters");
            RemovePassthrough(service);
            RemoveFibreChannel(service);
        }

        /// <summary>
        /// Tells if a drive moves away from a controller.
        /// </summary>
        /// <param name="controller">The controller.</param>
        /// <returns>True when the controller has a drive that moves.</returns>
        private bool HadMovedDrive(StorageControllerSettings controller) =>
            _plan.MovedDrives.Any(m => string.Equals(m.Old.ControllerId, controller.Id, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Writes the values of Msvm_VirtualSystemSettingData: name, notes, file locations, automatic actions, checkpoints and firmware.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ApplySystem(ManagementObject service)
        {
            using ManagementObject vssd = GetSystemSettings(_scope, _vmId);
            GeneralSettings general = _edited.General;
            Write(vssd, "ElementName", general.Name);
            Write(vssd, "Notes", new[] { general.Notes });
            Write(vssd, "SwapFileDataRoot", general.SmartPagingPath);

            AutomaticActionSettings actions = _edited.AutomaticActions;
            Write(vssd, "AutomaticStartupAction", (ushort)actions.StartAction);
            Write(vssd, "AutomaticStartupActionDelay", ManagementDateTimeConverter.ToDmtfTimeInterval(TimeSpan.FromSeconds(actions.StartDelaySeconds)));
            Write(vssd, "AutomaticShutdownAction", (ushort)actions.StopAction);

            CheckpointSettings checkpoints = _edited.Checkpoints;
            Write(vssd, "UserSnapshotType", (ushort)checkpoints.Type);
            Write(vssd, "SnapshotDataRoot", checkpoints.CheckpointPath);
            if (checkpoints.AutomaticCheckpoints is bool automatic)
            {
                TryWrite(vssd, "AutomaticSnapshotsEnabled", automatic);
            }

            FirmwareSettings firmware = _edited.Firmware;
            if (_edited.Generation == 1)
            {
                Write(vssd, "BootOrder", firmware.BootOrder.Select(b => ushort.Parse(b.Id, System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                TryWrite(vssd, "BIOSNumLock", firmware.NumLock);
            }
            else
            {
                // The removed and moved drives changed the entries that the host has.
                string[] current = Read(vssd, "BootSourceOrder") as string[] ?? Array.Empty<string>();
                Write(vssd, "BootSourceOrder", BootOrderRules.Rebuild(firmware.BootOrder.Select(b => b.Id), _replacedBootEntries, current));
                Write(vssd, "SecureBootEnabled", firmware.SecureBoot);
                if (firmware.SecureBootTemplateId.Length > 0)
                {
                    TryWrite(vssd, "SecureBootTemplateId", firmware.SecureBootTemplateId);
                }
            }

            // GPU partitions and assigned devices need these values. Older hosts do not have them.
            MmioSettings mmio = _edited.Mmio;
            TryWrite(vssd, "GuestControlledCacheTypes", mmio.GuestControlledCacheTypes);
            TryWrite(vssd, "LowMmioGapSize", mmio.LowMmioGapMB);
            TryWrite(vssd, "HighMmioGapSize", mmio.HighMmioGapMB);

            Call(_scope, service, "ModifySystemSettings", p => p["SystemSettings"] = Text(vssd), "Change the virtual machine options", _token);
        }

        /// <summary>
        /// Writes the processor and the memory settings in one call.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ApplyProcessorAndMemory(ManagementObject service)
        {
            var texts = new List<string>(2);
            if (_plan.ProcessorChanged)
            {
                ProcessorSettings cpu = _edited.Processor;
                using ManagementObject item = Single(_scope, $"SELECT * FROM Msvm_ProcessorSettingData WHERE InstanceID LIKE 'Microsoft:{_vmId}%'", "the processor settings");
                Write(item, "VirtualQuantity", cpu.Count);
                Write(item, "Reservation", (long)Math.Round(cpu.ReservePercent * 1000));
                Write(item, "Limit", (long)Math.Round(cpu.LimitPercent * 1000));
                Write(item, "Weight", cpu.Weight);
                Write(item, "LimitProcessorFeatures", cpu.CompatibilityForMigration);
                TryWrite(item, "LimitCPUID", cpu.CompatibilityForOlderOperatingSystems);
                TryWrite(item, "ExposeVirtualizationExtensions", cpu.NestedVirtualization);
                TryWrite(item, "HwThreadsPerCore", cpu.ThreadsPerCore);
                TryWrite(item, "EnableHostResourceProtection", cpu.HostResourceProtection);
                if (cpu.NumaProcessorsPerNode > 0 && cpu.NumaNodesPerSocket > 0)
                {
                    TryWrite(item, "MaxProcessorsPerNumaNode", (ulong)cpu.NumaProcessorsPerNode);
                    TryWrite(item, "MaxNumaNodesPerSocket", (ulong)cpu.NumaNodesPerSocket);
                }

                texts.Add(Text(item));
            }

            if (_plan.MemoryChanged)
            {
                MemorySettings mem = _edited.Memory;
                using ManagementObject item = Single(_scope, $"SELECT * FROM Msvm_MemorySettingData WHERE InstanceID LIKE 'Microsoft:{_vmId}%'", "the memory settings");
                Write(item, "VirtualQuantity", mem.StartupMB);
                Write(item, "DynamicMemoryEnabled", mem.DynamicMemory);

                // With static memory, Hyper-V needs the minimum and the maximum to be the startup value.
                Write(item, "Reservation", mem.DynamicMemory ? mem.MinimumMB : mem.StartupMB);
                Write(item, "Limit", mem.DynamicMemory ? mem.MaximumMB : mem.StartupMB);
                Write(item, "TargetMemoryBuffer", mem.BufferPercent);
                Write(item, "Weight", mem.Weight);
                if (mem.NumaMemoryPerNodeMB > 0)
                {
                    TryWrite(item, "MaxMemoryBlocksPerNumaNode", (ulong)mem.NumaMemoryPerNodeMB);
                }

                texts.Add(Text(item));
            }

            if (texts.Count > 0)
            {
                Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = texts.ToArray(), "Change the processor and memory", _token);
            }
        }

        /// <summary>
        /// Writes the security settings through the security service. First the method adds a new local key protector,
        /// if the user asked for one. Then it writes the TPM, the encryption and the shielding values, if they changed.
        /// Hyper-V needs the key protector before the TPM or shielding can go on.
        /// </summary>
        /// <exception cref="HyperVServiceException">A step failed. The message tells the cause when it is known.</exception>
        private void ApplySecurity()
        {
            SecuritySettings wanted = _edited.Security;
            using ManagementObject vssd = GetSystemSettings(_scope, _vmId);
            if (wanted.CreateLocalKeyProtector)
            {
                WmiVmSecurity.AddLocalKeyProtector(_scope, vssd, _token);
            }

            if (!wanted.PolicyDiffers(_original.Security))
            {
                return;
            }

            try
            {
                WmiVmSecurity.Modify(
                    _scope,
                    vssd,
                    s =>
                    {
                        Write(s, "TpmEnabled", wanted.TpmEnabled);
                        Write(s, "EncryptStateAndVmMigrationTraffic", wanted.EncryptStateAndMigration);
                        TryWrite(s, "ShieldingRequested", wanted.Shielded);
                    },
                    _token);
            }
            catch (HyperVServiceException ex) when ((wanted.TpmEnabled || wanted.Shielded) && !wanted.HasKeyProtector)
            {
                throw new HyperVServiceException(
                    ex.Message + " The TPM and shielding need a key protector. On the Access Control page, click \"Add Key Protector\".", ex);
            }
            catch (HyperVServiceException ex) when (wanted.Shielded != _original.Security.Shielded)
            {
                throw new HyperVServiceException(
                    ex.Message + " To change shielding, the virtual machine must be off and secure boot must be on. You can also run on the host: "
                    + $"Set-VMSecurityPolicy -VMName '{_edited.General.Name}' -Shielded ${(wanted.Shielded ? "true" : "false")}",
                    ex);
            }
        }

        /// <summary>
        /// Changes the video resolution, and adds or removes the virtual battery. Both changes need a virtual machine that is off.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ApplyDisplayAndBattery(ManagementObject service)
        {
            if (_plan.ChangedVideo is { } video)
            {
                ModifyEach(
                    service,
                    new[] { video },
                    v => v.Id,
                    (o, v) =>
                    {
                        TryWrite(o, "ResolutionType", (byte)v.Mode);
                        Write(o, "HorizontalResolution", (ushort)v.Width);
                        Write(o, "VerticalResolution", (ushort)v.Height);
                    },
                    "Change the video resolution");
            }

            if (_plan.ChangedBattery is not { } battery)
            {
                return;
            }

            if (battery.Enabled)
            {
                using ManagementObject template = GetDefault(_scope, "Msvm_BatterySettingData", null);
                AddResource(service, template, "Add the battery");
            }
            else if (_original.Battery?.Id is { } id)
            {
                Remove(service, new[] { id }, "Remove the battery");
            }
        }

        /// <summary>
        /// Adds the new SCSI controllers and keeps the paths that the host gives.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void AddControllers(ManagementObject service)
        {
            foreach (StorageControllerSettings controller in _plan.AddedControllers)
            {
                using ManagementObject template = GetDefault(_scope, "Msvm_ResourceAllocationSettingData", ScsiControllerType);
                _newPaths[controller.Id] = AddResource(service, template, "Add a SCSI controller");
            }
        }

        /// <summary>
        /// Adds the new drives. For a new virtual disk, the method makes the file first.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void AddDrives(ManagementObject service)
        {
            foreach (DriveSettings drive in _plan.AddedDrives)
            {
                if (drive.Kind == DriveKind.HardDisk && drive.NewDiskBytes > 0)
                {
                    CreateDisk(drive);
                }

                AttachDrive(service, drive);
            }
        }

        /// <summary>
        /// Adds a drive at its location, and then its media (the disk or ISO file). A physical disk drive points to the host disk
        /// directly and has no media. The key storage drive has no media.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="drive">The drive with its controller and its location.</param>
        /// <param name="mediaValues">More values for the media object, keyed by property name. Null when there are none.</param>
        private void AttachDrive(ManagementObject service, DriveSettings drive, IReadOnlyDictionary<string, object?>? mediaValues = null)
        {
            using ManagementObject template = DriveTemplate(drive.Kind);
            Write(template, "Parent", Resolve(drive.ControllerId));
            Write(template, "AddressOnParent", drive.Location.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (drive.Kind == DriveKind.PhysicalDisk)
            {
                Write(template, "HostResource", new[] { drive.MediaPath });
            }

            string drivePath = AddResource(service, template, $"Add the {DriveName(drive.Kind)}");
            _newPaths[drive.Id] = drivePath;
            InsertMedia(service, drive, drivePath, mediaValues);
        }

        /// <summary>
        /// Puts the media of a drive into the drive. The method does nothing for a drive without media.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="drive">The drive.</param>
        /// <param name="drivePath">The WMI path of the drive.</param>
        /// <param name="mediaValues">More values for the media object, keyed by property name. Null when there are none.</param>
        private void InsertMedia(ManagementObject service, DriveSettings drive, string drivePath, IReadOnlyDictionary<string, object?>? mediaValues)
        {
            if (drive.Kind is not (DriveKind.HardDisk or DriveKind.Dvd) || drive.MediaPath.Length == 0)
            {
                return;
            }

            AddMedia(service, Media.Of(drive.Kind), drivePath, drive.MediaPath, media =>
            {
                foreach ((string name, object? value) in mediaValues ?? new Dictionary<string, object?>())
                {
                    if (value is not null)
                    {
                        TryWrite(media, name, value);
                    }
                }

                if (HasDiskMediaValues(drive))
                {
                    FillDiskMedia(media, drive);
                }
            });
        }

        /// <summary>
        /// Gets the default settings object of a drive type from the host.
        /// </summary>
        /// <param name="kind">The drive type.</param>
        /// <returns>The template. The caller disposes it.</returns>
        private ManagementObject DriveTemplate(DriveKind kind) => kind switch
        {
            DriveKind.Dvd => GetDefault(_scope, "Msvm_ResourceAllocationSettingData", DvdDriveType),
            DriveKind.PhysicalDisk => GetDefault(_scope, "Msvm_ResourceAllocationSettingData", PhysicalDiskType),
            DriveKind.KeyStorage => Single(_scope, KeyStorageDefaultQuery, "the default settings for a key storage drive"),
            _ => GetDefault(_scope, "Msvm_ResourceAllocationSettingData", DiskDriveType),
        };

        /// <summary>
        /// Gives the name of a drive type for the step texts of error messages.
        /// </summary>
        /// <param name="kind">The drive type.</param>
        /// <returns>The name, for example "DVD drive".</returns>
        private static string DriveName(DriveKind kind) => kind switch
        {
            DriveKind.Dvd => "DVD drive",
            DriveKind.PhysicalDisk => "physical disk",
            DriveKind.KeyStorage => "key storage drive",
            _ => "hard disk",
        };

        /// <summary>
        /// Changes the drives that exist: the media of hard disks and DVD drives, the Storage QoS and shared disk values,
        /// the host disk of a physical disk drive, and the size of a virtual disk.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ChangeDrives(ManagementObject service)
        {
            foreach ((DriveSettings old, DriveSettings now) in _plan.ChangedDrives)
            {
                if (VmSettingsChangePlan.IsMove(old, now))
                {
                    // MoveDrives attached the drive again with its new media and values.
                    ExpandDisk(now);
                    continue;
                }

                if (now.Kind == DriveKind.PhysicalDisk)
                {
                    ChangePhysicalDisk(service, old, now);
                    continue;
                }

                if (now.Kind == DriveKind.KeyStorage)
                {
                    continue;
                }

                ChangeMedia(
                    service, Media.Of(now.Kind), now.Id, old.MediaId, old.MediaPath, now.MediaPath,
                    DiskMediaValuesChanged(old, now) ? m => FillDiskMedia(m, now) : null);

                ExpandDisk(now);
            }
        }

        /// <summary>
        /// Expands the virtual disk of a drive. The method does nothing when the user did not ask for a larger size.
        /// </summary>
        /// <param name="drive">The drive after the change.</param>
        private void ExpandDisk(DriveSettings drive)
        {
            if (drive.Kind != DriveKind.HardDisk || drive.ExpandToBytes <= 0 || drive.MediaPath.Length == 0)
            {
                return;
            }

            using ManagementObject images = Single(_scope, "SELECT * FROM Msvm_ImageManagementService", "the image management service");
            Call(
                _scope,
                images,
                "ResizeVirtualHardDisk",
                p =>
                {
                    p["Path"] = drive.MediaPath;
                    p["MaxInternalSize"] = (ulong)drive.ExpandToBytes;
                },
                "Expand the virtual disk",
                _token);
        }

        /// <summary>
        /// Points a physical disk drive to another host disk. The method does nothing when the host disk did not change.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="old">The drive before the change.</param>
        /// <param name="now">The drive after the change.</param>
        private void ChangePhysicalDisk(ManagementObject service, DriveSettings old, DriveSettings now)
        {
            if (string.Equals(RelativePath(old.MediaPath), RelativePath(now.MediaPath), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            using ManagementObject drive = Get(_scope, now.Id);
            Write(drive, "HostResource", new[] { now.MediaPath });
            Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = new[] { Text(drive) }, "Change the physical disk", _token);
        }

        /// <summary>
        /// Gets the .vfd file for the new floppy media. An image of another format (.img, .imz or .imd, for example)
        /// becomes a .vfd file next to the image, because Hyper-V accepts only .vfd files.
        /// </summary>
        private void PrepareFloppy()
        {
            if (_plan.ChangedFloppy is { } change)
            {
                _floppyPath = change.New.CreateNew ? change.New.MediaPath : _floppyDisks.Prepare(change.New.MediaPath);
            }
        }

        /// <summary>
        /// Changes the virtual floppy disk of the floppy drive. For a new disk, the method makes the .vfd file first.
        /// Hyper-V accepts this change while the virtual machine runs.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ChangeFloppy(ManagementObject service)
        {
            if (_plan.ChangedFloppy is not { } change)
            {
                return;
            }

            (FloppyDriveSettings old, FloppyDriveSettings now) = change;

            if (now.CreateNew && now.MediaPath.Length > 0)
            {
                using ManagementObject images = Single(_scope, "SELECT * FROM Msvm_ImageManagementService", "the image management service");
                Call(_scope, images, "CreateVirtualFloppyDisk", p => p["Path"] = now.MediaPath, "Create the virtual floppy disk", _token);
            }

            ChangeMedia(service, Media.Floppy, now.Id, old.MediaId, old.MediaPath, _floppyPath);
        }

        /// <summary>
        /// Inserts, replaces or removes the media of one drive. The DVD drives, the hard disks and the floppy drive use this method.
        /// The method does nothing when the path did not change.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="kind">The media type.</param>
        /// <param name="drivePath">The WMI path of the drive.</param>
        /// <param name="oldMediaId">The WMI path of the media settings now. Null when the drive is empty.</param>
        /// <param name="oldPath">The file path now. Empty when the drive is empty.</param>
        /// <param name="newPath">The new file path. Empty to make the drive empty.</param>
        /// <param name="fill">Puts more values into the media object, for example the Storage QoS values. Null when there are none.</param>
        private void ChangeMedia(
            ManagementObject service, Media kind, string drivePath, string? oldMediaId, string oldPath, string newPath, Action<ManagementBaseObject>? fill = null)
        {
            bool samePath = string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase);
            if (samePath && fill is null)
            {
                return;
            }

            if (oldMediaId is null)
            {
                if (newPath.Length > 0)
                {
                    AddMedia(service, kind, drivePath, newPath, fill);
                }
            }
            else if (newPath.Length == 0)
            {
                Remove(service, new[] { oldMediaId }, "Remove the media");
            }
            else
            {
                using ManagementObject media = Get(_scope, oldMediaId);
                if (!samePath)
                {
                    Write(media, "HostResource", new[] { newPath });
                }

                fill?.Invoke(media);
                Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = new[] { Text(media) }, "Change the media", _token);
            }
        }

        /// <summary>
        /// Adds the new network adapters, connects them to their switch and sets their port features.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void AddAdapters(ManagementObject service)
        {
            foreach (NetworkAdapterSettings adapter in _plan.AddedAdapters)
            {
                using ManagementObject template = adapter.Legacy
                    ? GetDefault(_scope, "Msvm_EmulatedEthernetPortSettingData", EmulatedPortType)
                    : GetDefault(_scope, "Msvm_SyntheticEthernetPortSettingData", SyntheticPortType);
                Write(template, "ElementName", adapter.Name);
                if (!adapter.Legacy)
                {
                    Write(template, "VirtualSystemIdentifiers", new[] { "{" + Guid.NewGuid().ToString("D") + "}" });
                }

                FillPort(template, adapter);
                string portPath = AddResource(service, template, "Add the network adapter");

                if (adapter.SwitchName.Length > 0)
                {
                    string connection = Connect(service, portPath, adapter.SwitchName);
                    ApplyFeatures(service, connection, null, adapter);
                }
            }
        }

        /// <summary>
        /// Changes the network adapters that exist: the port values, the switch connection and the port features.
        /// </summary>
        /// <param name="service">The management service.</param>
        private void ChangeAdapters(ManagementObject service)
        {
            foreach ((NetworkAdapterSettings old, NetworkAdapterSettings now) in _plan.ChangedAdapters)
            {
                if (old.Name != now.Name || old.StaticMac != now.StaticMac || !string.Equals(old.MacAddress, now.MacAddress, StringComparison.OrdinalIgnoreCase)
                    || old.DeviceNaming != now.DeviceNaming || old.ProtectedNetwork != now.ProtectedNetwork)
                {
                    using ManagementObject port = Get(_scope, now.Id);
                    Write(port, "ElementName", now.Name);
                    FillPort(port, now);
                    Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = new[] { Text(port) }, "Change the network adapter", _token);
                }

                string? connection = old.ConnectionId;
                if (old.SwitchName != now.SwitchName)
                {
                    if (connection is null)
                    {
                        connection = Connect(service, now.Id, now.SwitchName);
                    }
                    else
                    {
                        using ManagementObject item = Get(_scope, connection);
                        if (now.SwitchName.Length == 0)
                        {
                            // Disconnect, but keep the connection object, so that the port features stay.
                            Write(item, "EnabledState", EnabledStateOff);
                        }
                        else
                        {
                            Write(item, "HostResource", new[] { SwitchPath(now.SwitchName) });
                            Write(item, "EnabledState", EnabledStateOn);
                        }

                        Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = new[] { Text(item) }, "Change the switch connection", _token);
                    }
                }

                if (connection is not null)
                {
                    ApplyFeatures(service, connection, old, now);
                }
            }
        }

        /// <summary>
        /// Adds, changes or removes the switch port features of one connection, as necessary.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="connectionPath">The WMI path of the Msvm_EthernetPortAllocationSettingData.</param>
        /// <param name="old">The adapter before the edit, or null for a new adapter.</param>
        /// <param name="now">The adapter after the edit.</param>
        private void ApplyFeatures(ManagementObject service, string connectionPath, NetworkAdapterSettings? old, NetworkAdapterSettings now)
        {
            PortFeature[] changed = PortFeatures.Where(f => old is null ? f.IsNeeded(now) : f.HasChanged(old, now)).ToArray();
            if (changed.Length == 0)
            {
                return;
            }

            // The feature objects that the connection has now, keyed by class.
            var existing = new Dictionary<string, ManagementObject>(StringComparer.OrdinalIgnoreCase);
            using ManagementObject connection = Get(_scope, connectionPath);
            using ManagementObjectCollection related = connection.GetRelated();
            foreach (ManagementObject item in related)
            {
                if (PortFeatures.Any(f => f.ClassName == item.ClassPath.ClassName))
                {
                    existing[item.ClassPath.ClassName] = item;
                }
                else
                {
                    item.Dispose();
                }
            }

            try
            {
                foreach (PortFeature feature in changed)
                {
                    existing.TryGetValue(feature.ClassName, out ManagementObject? current);
                    bool needed = feature.IsNeeded(now);
                    if (current is null && needed)
                    {
                        using ManagementObject template = GetDefault(_scope, feature.ClassName, null);
                        feature.Fill(template, now);
                        Call(
                            _scope,
                            service,
                            "AddFeatureSettings",
                            p =>
                            {
                                p["AffectedConfiguration"] = connectionPath;
                                p["FeatureSettings"] = new[] { Text(template) };
                            },
                            "Add a network adapter feature",
                            _token);
                    }
                    else if (current is not null && needed)
                    {
                        feature.Fill(current, now);
                        Call(_scope, service, "ModifyFeatureSettings", p => p["FeatureSettings"] = new[] { Text(current) }, "Change a network adapter feature", _token);
                    }
                    else if (current is not null)
                    {
                        Call(_scope, service, "RemoveFeatureSettings", p => p["FeatureSettings"] = new[] { current.Path.Path }, "Remove a network adapter feature", _token);
                    }
                }
            }
            finally
            {
                foreach (ManagementObject item in existing.Values)
                {
                    item.Dispose();
                }
            }
        }

        /// <summary>
        /// Makes a new VHD, VHDX or VHD Set file. The file name extension selects the format.
        /// </summary>
        /// <param name="drive">The new drive with the path and the size.</param>
        private void CreateDisk(DriveSettings drive)
        {
            using ManagementObject images = Single(_scope, "SELECT * FROM Msvm_ImageManagementService", "the image management service");
            using var diskClass = new ManagementClass(_scope, new ManagementPath("Msvm_VirtualHardDiskSettingData"), null);
            using ManagementObject disk = diskClass.CreateInstance();
            VirtualDiskFormat format = VirtualDiskRules.FormatOf(drive.MediaPath);
            Write(disk, "Type", drive.NewDiskDynamic ? 3 : 2);
            Write(disk, "Format", (int)(format == VirtualDiskFormat.Unknown ? VirtualDiskFormat.Vhdx : format));
            Write(disk, "Path", drive.MediaPath);
            Write(disk, "MaxInternalSize", drive.NewDiskBytes);
            Write(disk, "BlockSize", 0);
            Write(disk, "LogicalSectorSize", 0);
            Write(disk, "PhysicalSectorSize", 0);

            Call(_scope, images, "CreateVirtualHardDisk", p => p["VirtualDiskSettingData"] = Text(disk), "Create the virtual disk", _token);
        }

        /// <summary>
        /// Puts the disk, ISO or floppy file into a drive.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="kind">The media type.</param>
        /// <param name="drivePath">The WMI path of the drive.</param>
        /// <param name="mediaPath">The file path on the host.</param>
        /// <param name="fill">Puts more values into the media object, for example the Storage QoS values. Null when there are none.</param>
        private void AddMedia(ManagementObject service, Media kind, string drivePath, string mediaPath, Action<ManagementBaseObject>? fill = null)
        {
            using ManagementObject media = GetDefault(_scope, "Msvm_StorageAllocationSettingData", kind.SubType);
            Write(media, "Parent", drivePath);
            Write(media, "HostResource", new[] { mediaPath });
            fill?.Invoke(media);
            AddResource(service, media, kind.InsertAction);
        }

        /// <summary>
        /// Connects a network adapter port to a virtual switch.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="portPath">The WMI path of the adapter port.</param>
        /// <param name="switchName">The switch name.</param>
        /// <returns>The WMI path of the new connection.</returns>
        private string Connect(ManagementObject service, string portPath, string switchName)
        {
            using ManagementObject connection = GetDefault(_scope, "Msvm_EthernetPortAllocationSettingData", ConnectionType);
            Write(connection, "Parent", portPath);
            Write(connection, "HostResource", new[] { SwitchPath(switchName) });
            return AddResource(service, connection, "Connect the network adapter");
        }

        /// <summary>
        /// Sets the MAC address values of an adapter port. Hyper-V keeps the address as 12 hexadecimal digits.
        /// A synthetic adapter also gets device naming and the protected network value. Older hosts do not have them.
        /// </summary>
        /// <param name="port">The port object.</param>
        /// <param name="adapter">The adapter settings.</param>
        private static void FillPort(ManagementBaseObject port, NetworkAdapterSettings adapter)
        {
            Write(port, "StaticMacAddress", adapter.StaticMac);
            if (adapter.StaticMac)
            {
                Write(port, "Address", MacAddress.Normalize(adapter.MacAddress));
            }

            if (!adapter.Legacy)
            {
                TryWrite(port, "DeviceNamingEnabled", adapter.DeviceNaming);
                TryWrite(port, "ClusterMonitored", adapter.ProtectedNetwork);
            }
        }

        /// <summary>
        /// Gets the WMI path of a virtual switch from its name.
        /// </summary>
        /// <param name="name">The switch name.</param>
        /// <returns>The WMI path.</returns>
        /// <exception cref="HyperVServiceException">The switch does not exist.</exception>
        private string SwitchPath(string name)
        {
            foreach (ManagementObject sw in Query(_scope, "SELECT * FROM Msvm_VirtualEthernetSwitch"))
            {
                using (sw)
                {
                    if (string.Equals(ReadString(sw, "ElementName"), name, StringComparison.Ordinal))
                    {
                        return sw.Path.Path;
                    }
                }
            }

            throw new HyperVServiceException($"The virtual switch \"{name}\" does not exist.");
        }

        /// <summary>
        /// Gives the host path of a device. For a device that this run added, the method gives the path that the host gave.
        /// </summary>
        /// <param name="id">The device identifier.</param>
        /// <returns>The WMI path.</returns>
        private string Resolve(string id) => _newPaths.TryGetValue(id, out string? path) ? path : id;

        /// <summary>
        /// Adds one resource to the virtual machine.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="settings">The filled settings object.</param>
        /// <param name="step">A short description of the step, for the error message.</param>
        /// <returns>The WMI path of the new resource.</returns>
        private string AddResource(ManagementObject service, ManagementBaseObject settings, string step)
        {
            using ManagementObject vssd = GetSystemSettings(_scope, _vmId);
            using ManagementBaseObject output = Invoke(
                _scope,
                service,
                "AddResourceSettings",
                p =>
                {
                    p["AffectedConfiguration"] = vssd.Path.Path;
                    p["ResourceSettings"] = new[] { Text(settings) };
                },
                step,
                _token);

            return output["ResultingResourceSettings"] is string[] { Length: > 0 } paths
                ? paths[0]
                : throw new HyperVServiceException($"{step} failed: the host did not give the new device.");
        }

        /// <summary>
        /// Modifies a list of resources. Each item gets its object from the host, the caller fills it, and one call sends all the items.
        /// </summary>
        /// <typeparam name="T">The settings record type.</typeparam>
        /// <param name="service">The management service.</param>
        /// <param name="items">The changed items.</param>
        /// <param name="path">Gives the WMI path of an item.</param>
        /// <param name="fill">Puts the item values into the object.</param>
        /// <param name="step">A short description of the step, for the error message.</param>
        private void ModifyEach<T>(
            ManagementObject service, IReadOnlyList<T> items, Func<T, string> path, Action<ManagementBaseObject, T> fill, string step)
        {
            if (items.Count == 0)
            {
                return;
            }

            var texts = new string[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                using ManagementObject item = Get(_scope, path(items[i]));
                fill(item, items[i]);
                texts[i] = Text(item);
            }

            Call(_scope, service, "ModifyResourceSettings", p => p["ResourceSettings"] = texts, step, _token);
        }

        /// <summary>
        /// Removes a list of resources in one call. The method does nothing when the list is empty.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="paths">The WMI paths of the resources.</param>
        /// <param name="step">A short description of the step, for the error message.</param>
        private void Remove(ManagementObject service, IEnumerable<string> paths, string step)
        {
            string[] list = paths.ToArray();
            if (list.Length > 0)
            {
                Call(_scope, service, "RemoveResourceSettings", p => p["ResourceSettings"] = list, step, _token);
            }
        }
    }

    /// <summary>
    /// A type of media file: the WMI resource subtype and the name of the insert step for error messages.
    /// </summary>
    /// <param name="SubType">The ResourceSubType of the Msvm_StorageAllocationSettingData object.</param>
    /// <param name="InsertAction">The text of the insert step, for example "Insert the ISO file".</param>
    private sealed record Media(string SubType, string InsertAction)
    {
        /// <summary>A VHD or VHDX file in a hard disk drive.</summary>
        public static readonly Media HardDisk = new(HardDiskMediaType, "Attach the virtual disk");

        /// <summary>An ISO file in a DVD drive.</summary>
        public static readonly Media Dvd = new(DvdMediaType, "Insert the ISO file");

        /// <summary>A .vfd file in the floppy drive.</summary>
        public static readonly Media Floppy = new(FloppyMediaType, "Insert the virtual floppy disk");

        /// <summary>
        /// Gives the media type of a drive type.
        /// </summary>
        /// <param name="kind">The drive type.</param>
        /// <returns>The media type.</returns>
        public static Media Of(DriveKind kind) => kind == DriveKind.HardDisk ? HardDisk : Dvd;
    }
}
