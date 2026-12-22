using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Networking.FibreChannel;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Gives sample settings for the virtual machines of the demo mode.
/// The service keeps the changes in memory while the application runs. Hyper-V is not necessary.
/// </summary>
public sealed class DemoVmSettingsService : IVmSettingsService
{
    private static readonly string[] Switches = { "Default Switch", "External (Intel I225-V)", "Lab Internal" };

    /// <summary>A sample GPU that Hyper-V can partition.</summary>
    private static readonly HostGpu[] Gpus =
    {
        new(
            @"demo:gpu:PCI\VEN_10DE&DEV_27B8",
            "NVIDIA L4",
            4,
            new GpuPartitionResources(
                new GpuResourceRange(1_000_000_000, 5_000_000_000, 5_000_000_000),
                new GpuResourceRange(0, 1, 1),
                new GpuResourceRange(0, 1, 1),
                new GpuResourceRange(1_000_000_000, 5_000_000_000, 5_000_000_000))),
    };

    /// <summary>Sample host devices that are dismounted, so that they can be assigned.</summary>
    private static readonly HostPciDevice[] PciDevices =
    {
        new("demo:pci:nvme", "Samsung SSD 990 PRO", "PCIROOT(0)#PCI(0100)#PCI(0000)", @"PCI\VEN_144D&DEV_A80C\4&1A2B3C4D&0&0008"),
        new("demo:pci:gpu", "NVIDIA RTX A2000", "PCIROOT(0)#PCI(0300)#PCI(0000)", @"PCI\VEN_10DE&DEV_2531\4&2B3C4D5E&0&0018"),
    };

    /// <summary>The virtual NUMA topology of the sample host: one socket with 16 logical processors and 64 GB of memory.</summary>
    private static readonly NumaTopology HostNuma = new(16, 1, 65536);

    /// <summary>The offline physical disks of the sample host: two SAN disks that a virtual machine can use as pass-through disks.</summary>
    private static readonly HostPhysicalDisk[] PhysicalDisks =
    {
        new("demo:host-disk-2", 2, "Disk 2 2.00 TB Bus 0 Lun 1 Target 0"),
        new("demo:host-disk-3", 3, "Disk 3 500.00 GB Bus 0 Lun 2 Target 0"),
    };

    private readonly object _lock = new();
    private readonly Dictionary<string, VmHardwareSettings> _store = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<CancellationToken, Task<IReadOnlyList<VirtualMachine>>> _source;
    private int _nextId;

    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="source">Gives the sample virtual machines, for example DemoHyperVService.GetVirtualMachinesAsync.</param>
    public DemoVmSettingsService(Func<CancellationToken, Task<IReadOnlyList<VirtualMachine>>> source)
    {
        _source = source;
    }

    /// <inheritdoc />
    public async Task<VmHardwareSettings> GetSettingsAsync(string vmId, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_store.TryGetValue(vmId, out VmHardwareSettings? stored))
            {
                // The SANs can change in the Virtual SAN Manager while the settings are stored.
                return stored with { HostFibreChannel = DemoHostFibreChannel() };
            }
        }

        IReadOnlyList<VirtualMachine> list = await _source(cancellationToken).ConfigureAwait(false);
        VirtualMachine vm = list.FirstOrDefault(v => string.Equals(v.Id, vmId, StringComparison.OrdinalIgnoreCase))
            ?? throw new HyperVServiceException($"The virtual machine {vmId} was not found.");

        VmHardwareSettings settings = Build(vm);
        lock (_lock)
        {
            _store.TryAdd(vmId, settings);
            return _store[vmId];
        }
    }

    /// <inheritdoc />
    /// <remarks>The demo mode does not keep the settings of each checkpoint, so it gives the current settings.</remarks>
    public async Task<VmHardwareSettings> GetSnapshotSettingsAsync(string vmId, VmSnapshotInfo snapshot, CancellationToken cancellationToken = default)
    {
        VmHardwareSettings settings = await GetSettingsAsync(vmId, cancellationToken).ConfigureAwait(false);
        return settings with { SnapshotName = snapshot.Name, State = VmState.Off };
    }

    /// <inheritdoc />
    public async Task ApplyAsync(VmHardwareSettings original, VmHardwareSettings edited, CancellationToken cancellationToken = default)
    {
        VmSettingsChangePlan plan = VmSettingsChangePlan.Create(original, edited);
        if (plan.IsEmpty)
        {
            return;
        }

        // A short delay, so that the busy state of the dialog is visible.
        await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        CheckSecurity(edited.Security);

        lock (_lock)
        {
            _store[edited.VmId] = Realize(edited);
        }
    }

    /// <summary>
    /// Refuses the security changes that Hyper-V refuses: a TPM or shielding without a key protector.
    /// </summary>
    /// <param name="security">The edited security settings.</param>
    /// <exception cref="HyperVServiceException">The change needs a key protector.</exception>
    private static void CheckSecurity(SecuritySettings security)
    {
        if ((security.TpmEnabled || security.Shielded) && !security.HasKeyProtector)
        {
            throw new HyperVServiceException("Change the security settings failed: the virtual machine has no key protector.");
        }
    }

    /// <summary>
    /// Adds the requested local key protector, as the host does.
    /// </summary>
    /// <param name="security">The edited security settings.</param>
    /// <returns>The security settings as the host keeps them.</returns>
    private static SecuritySettings RealizeSecurity(SecuritySettings security) =>
        security.CreateLocalKeyProtector
            ? security with { KeyProtector = KeyProtectorInfo.NewLocal, CreateLocalKeyProtector = false }
            : security;

    /// <summary>
    /// Changes the temporary identifiers of new devices to permanent identifiers, as the host does.
    /// New disks get their capacity, and expanded disks get their new size.
    /// </summary>
    /// <param name="edited">The settings after the edit.</param>
    /// <returns>The settings as the host keeps them.</returns>
    private VmHardwareSettings Realize(VmHardwareSettings edited)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        string Fix(string id)
        {
            if (!DeviceIds.IsNew(id))
            {
                return id;
            }

            if (!map.TryGetValue(id, out string? real))
            {
                real = $"demo:{Interlocked.Increment(ref _nextId)}";
                map[id] = real;
            }

            return real;
        }

        return edited with
        {
            Security = RealizeSecurity(edited.Security),
            Controllers = edited.Controllers.Select(c => c with { Id = Fix(c.Id) }).ToList(),
            Drives = edited.Drives.Select(d => d with
            {
                Id = Fix(d.Id),
                ControllerId = Fix(d.ControllerId),
                // Only hard disks and DVD drives have a media object. A physical disk drive points to the host disk directly.
                MediaId = d.Kind is not (DriveKind.HardDisk or DriveKind.Dvd) || string.IsNullOrEmpty(d.MediaPath)
                    ? null
                    : d.MediaId ?? $"demo:{Interlocked.Increment(ref _nextId)}",
                CapacityBytes = d.ExpandToBytes > 0 ? d.ExpandToBytes : d.NewDiskBytes > 0 ? d.NewDiskBytes : d.CapacityBytes,
                NewDiskBytes = 0,
                ExpandToBytes = 0,
            }).ToList(),
            NetworkAdapters = edited.NetworkAdapters.Select(n => n with
            {
                Id = Fix(n.Id),
                ConnectionId = n.ConnectionId ?? $"demo:{Interlocked.Increment(ref _nextId)}",
                MacAddress = n.MacAddress.Length == 0 ? $"00155D01{_nextId:X4}" : n.MacAddress,
            }).ToList(),

            // The host fills the resources of a new partition from the GPU, as Hyper-V does.
            GpuPartitions = edited.GpuPartitions.Select(g => g with
            {
                Id = Fix(g.Id),
                Resources = g.Resources ?? (Gpus.FirstOrDefault(h => h.Path == g.GpuPath) ?? Gpus[0]).Defaults,
            }).ToList(),
            AssignedDevices = edited.AssignedDevices.Select(d => d with { Id = Fix(d.Id) }).ToList(),
            FibreChannelAdapters = RealizeFibreChannel(edited.FibreChannelAdapters, Fix),

            // The host gives a path to a new battery, and removes the path of a removed battery.
            Battery = edited.Battery is { } battery
                ? battery with { Id = battery.Enabled ? battery.Id ?? $"demo:{Interlocked.Increment(ref _nextId)}" : null }
                : null,

            // The host makes the new .vfd file, then keeps only the path.
            Floppy = edited.Floppy is { } floppy
                ? floppy with
                {
                    MediaId = floppy.MediaPath.Length == 0 ? null : floppy.MediaId ?? $"demo:{Interlocked.Increment(ref _nextId)}",
                    CreateNew = false,
                }
                : null,
        };
    }

    /// <summary>
    /// Gives the Fibre Channel values of the demo host: the SANs of the demo Virtual SAN Manager and the port names that the stored settings use.
    /// </summary>
    /// <returns>The values.</returns>
    private HostFibreChannel DemoHostFibreChannel()
    {
        List<string> used;
        lock (_lock)
        {
            used = _store.Values.SelectMany(v => v.FibreChannelAdapters).SelectMany(a => new[] { a.Addresses.PortA, a.Addresses.PortB }).ToList();
        }

        return new HostFibreChannel(DemoVirtualSanService.SanNames, DemoVirtualSanService.Range, used);
    }

    /// <summary>
    /// Gives the Fibre Channel adapters as the host keeps them: a new adapter gets a permanent identifier, a SAN connection
    /// gets an identifier, and an automatic address set gets the next free names of the demo range.
    /// </summary>
    /// <param name="adapters">The adapters after the edit.</param>
    /// <param name="fix">Changes a temporary identifier to a permanent identifier.</param>
    /// <returns>The adapters.</returns>
    private List<FibreChannelAdapterSettings> RealizeFibreChannel(IReadOnlyList<FibreChannelAdapterSettings> adapters, Func<string, string> fix)
    {
        var used = adapters.SelectMany(a => new[] { a.Addresses.PortA, a.Addresses.PortB }).ToList();
        var result = new List<FibreChannelAdapterSettings>(adapters.Count);
        foreach (FibreChannelAdapterSettings adapter in adapters)
        {
            FcAddressSet addresses = adapter.Addresses;
            if (addresses.IsAutomatic && DemoVirtualSanService.Range.Next(used) is { } next)
            {
                addresses = next;
                used.Add(next.PortA);
                used.Add(next.PortB);
            }

            result.Add(adapter with
            {
                Id = fix(adapter.Id),
                ConnectionId = adapter.SanName.Length == 0 ? null : adapter.ConnectionId ?? $"demo:{Interlocked.Increment(ref _nextId)}",
                Addresses = addresses.Normalized(),
            });
        }

        return result;
    }

    /// <summary>
    /// Makes sample settings that agree with a demo virtual machine.
    /// </summary>
    /// <param name="vm">The demo virtual machine.</param>
    /// <returns>The sample settings.</returns>
    private VmHardwareSettings Build(VirtualMachine vm)
    {
        bool gen2 = vm.Generation == 2;
        string root = $@"C:\ProgramData\Microsoft\Windows\Hyper-V\{vm.Name}";
        string disks = @"C:\ProgramData\Microsoft\Windows\Virtual Hard Disks";
        string Id(string part) => $"demo:{vm.Id}:{part}";

        var controllers = new List<StorageControllerSettings>();
        var drives = new List<DriveSettings>();
        if (gen2)
        {
            controllers.Add(new StorageControllerSettings(Id("scsi0"), ControllerKind.Scsi, 0));
            drives.Add(new DriveSettings(Id("disk0"), DriveKind.HardDisk, Id("scsi0"), 0, Id("vhd0"), $@"{disks}\{vm.Name}.vhdx") { CapacityBytes = 127L << 30 });
            drives.Add(new DriveSettings(Id("dvd0"), DriveKind.Dvd, Id("scsi0"), 1, null, string.Empty));
        }
        else
        {
            controllers.Add(new StorageControllerSettings(Id("ide0"), ControllerKind.Ide, 0));
            controllers.Add(new StorageControllerSettings(Id("ide1"), ControllerKind.Ide, 1));
            drives.Add(new DriveSettings(Id("disk0"), DriveKind.HardDisk, Id("ide0"), 0, Id("vhd0"), $@"{disks}\{vm.Name}.vhd") { CapacityBytes = 40L << 30 });
            drives.Add(new DriveSettings(Id("dvd0"), DriveKind.Dvd, Id("ide1"), 0, Id("iso0"), @"D:\ISO\setup.iso"));
        }

        IReadOnlyList<BootEntry> boot = gen2
            ? new[]
            {
                new BootEntry(Id("boot-disk"), "EFI SCSI Device (hard disk)"),
                new BootEntry(Id("boot-dvd"), "EFI SCSI Device (DVD drive)"),
                new BootEntry(Id("boot-net"), "EFI Network (Network Adapter)"),
            }
            : new[]
            {
                new BootEntry("1", "CD"),
                new BootEntry("2", "IDE"),
                new BootEntry("3", "Legacy Network Adapter"),
                new BootEntry("0", "Floppy"),
            };

        return new VmHardwareSettings
        {
            VmId = vm.Id,
            State = vm.State,
            Generation = gen2 ? 2 : 1,
            Version = vm.ConfigurationVersion,
            ConfigurationPath = root,
            DefaultDiskFolder = disks,
            HostIsLocal = true,
            Platform = new HostPlatform(26100, 16),
            AvailableSwitches = Switches,
            General = new GeneralSettings(vm.Name, vm.Notes, root),
            AutomaticActions = new AutomaticActionSettings(StartupAction.RestartIfPreviouslyRunning, 0, StopAction.Save),
            Checkpoints = new CheckpointSettings(CheckpointType.Production, false, root),
            Firmware = new FirmwareSettings(boot, gen2, SecureBootTemplates.MicrosoftWindows, true),
            Security = DemoSecurity(gen2, vm.Protection),
            Processor = new ProcessorSettings(vm.ProcessorCount, 0, 100, 100, false, false, 0, false)
            {
                NumaProcessorsPerNode = HostNuma.ProcessorsPerNode,
                NumaNodesPerSocket = HostNuma.NodesPerSocket,
            },
            Memory = new MemorySettings(vm.MemoryMB, vm.DynamicMemory, 512, vm.DynamicMemory ? vm.MemoryMB * 2 : 1048576, 20, 5000)
            {
                NumaMemoryPerNodeMB = HostNuma.MemoryPerNodeMB,
            },
            IntegrationServices = Enum.GetValues<IntegrationServiceKind>()
                .Select(k => new IntegrationServiceSetting(Id(k.ToString()), k, k != IntegrationServiceKind.GuestServices))
                .ToList(),
            Controllers = controllers,
            Drives = drives,
            NetworkAdapters = new[]
            {
                new NetworkAdapterSettings(Id("nic0"), Id("nic0-port"), "Network Adapter", false, Switches[0])
                {
                    MacAddress = "00155D010A" + (vm.Name.Length % 256).ToString("X2"),
                },
            },
            Floppy = gen2 ? null : new FloppyDriveSettings(Id("fdd0"), null, string.Empty),
            ComPorts = new[]
            {
                new ComPortSettings(Id("com1"), 1, string.Empty),
                new ComPortSettings(Id("com2"), 2, string.Empty),
            },
            AvailableGpus = Gpus,
            AvailablePciDevices = PciDevices,
            HostNuma = HostNuma,
            AvailablePhysicalDisks = PhysicalDisks,
            KeyStorageSupported = !gen2,
            Video = new VideoSettings(Id("video"), VideoResolutionMode.Maximum, 1920, 1080),
            Battery = new BatterySettings(null, false),
            HostFibreChannel = DemoHostFibreChannel(),
        };
    }

    /// <summary>
    /// Makes the sample security settings. The host is in local mode, as on Windows 11.
    /// An encrypted or shielded sample has a local key protector.
    /// </summary>
    /// <param name="gen2">True for a generation 2 virtual machine.</param>
    /// <param name="protection">The protection level of the sample.</param>
    /// <returns>The security settings.</returns>
    private static SecuritySettings DemoSecurity(bool gen2, VmProtection protection)
    {
        bool encrypted = gen2 && protection != VmProtection.None;
        return new SecuritySettings(encrypted, encrypted)
        {
            Shielded = gen2 && protection == VmProtection.Shielded,
            KeyProtector = encrypted ? KeyProtectorInfo.NewLocal : KeyProtectorInfo.None,
            Host = gen2 ? HostGuardianInfo.LocalMode : HostGuardianInfo.Unavailable,
        };
    }
}
