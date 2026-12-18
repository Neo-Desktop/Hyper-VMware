using System.Globalization;
using System.Text.RegularExpressions;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Vmware;

/// <summary>
/// Reads a VMware Workstation, Fusion, Player or ESXi virtual machine configuration file (.vmx).
/// </summary>
/// <remarks>
/// The reader uses these keys: displayName, firmware, uefi.secureBoot.enabled, guestOS, memsize, numvcpus, annotation,
/// &lt;bus&gt;&lt;n&gt;:&lt;unit&gt;.fileName and .deviceType for the disks, ethernet&lt;n&gt;.* for the network adapters,
/// and bios.hddOrder for the boot disk. It tells the user about the devices that Hyper-V cannot copy.
/// </remarks>
public sealed partial class VmxReader : ForeignVmReader
{
    /// <summary>The prefixes of the disk controller keys, with the matching bus.</summary>
    private static readonly (string Prefix, ForeignBus Bus)[] Buses =
    {
        ("ide", ForeignBus.Ide), ("sata", ForeignBus.Sata), ("scsi", ForeignBus.Scsi), ("nvme", ForeignBus.Nvme),
    };

    /// <summary>The optional devices that the import does not copy, with the text for the user.</summary>
    private static readonly (string Device, string Text)[] SkippedDevices =
    {
        ("usb", "USB controller"), ("ehci", "USB 2.0 controller"), ("usb_xhci", "USB 3 controller"), ("sound", "sound card"),
        ("serial0", "serial port 1"), ("serial1", "serial port 2"), ("parallel0", "parallel port"), ("floppy0", "floppy drive"),
        ("tpm", "TPM"), ("vmci0", "VMCI device"),
    };

    /// <summary>
    /// Makes the reader.
    /// </summary>
    /// <param name="files">Opens the files on the host.</param>
    public VmxReader(HostFileMap files)
        : base(files)
    {
    }

    /// <inheritdoc />
    public override ForeignVm Read(string hostPath)
    {
        byte[] data;
        using (Stream stream = Files.OpenRead(hostPath))
        {
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            data = memory.ToArray();
        }

        return Read(hostPath, VmxDocument.Parse(data));
    }

    /// <summary>
    /// Makes the virtual machine from a parsed configuration.
    /// </summary>
    /// <param name="hostPath">The path of the .vmx file on the host.</param>
    /// <param name="vmx">The configuration.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="ConversionException">The virtual machine is encrypted, or a disk cannot be opened.</exception>
    public ForeignVm Read(string hostPath, VmxDocument vmx)
    {
        if (vmx.Get("encryption.keySafe") is not null || vmx.Get("encryption.data") is not null)
        {
            throw new ConversionException("The virtual machine is encrypted. Remove the encryption in VMware, then import it again.");
        }

        string folder = HostPath.GetFolder(hostPath);
        var warnings = new List<string>();
        string guestOs = vmx.Get("guestOS") ?? string.Empty;

        ForeignVm vm = new()
        {
            Name = CleanName(vmx.Get("displayName"), HostPath.GetFileNameWithoutExtension(hostPath)),
            SourcePath = hostPath,
            Kind = ForeignSourceKind.Vmx,
            Uefi = string.Equals(vmx.Get("firmware"), "efi", StringComparison.OrdinalIgnoreCase),
            SecureBoot = vmx.GetBool("uefi.secureBoot.enabled"),
            GuestOsId = guestOs,
            GuestOsFamily = VmwareGuestOs.Family(guestOs),
            MemoryMB = Math.Max(4, vmx.GetLong("memsize", 1024)),
            Processors = (int)Math.Clamp(vmx.GetLong("numvcpus", 1), 1, 1024),
            Disks = ReadDisks(vmx, folder, warnings),
            NetworkAdapters = ReadAdapters(vmx),
            BootDiskLabel = vmx.Get("bios.hddOrder")?.Split(',')[0].Trim(),
            Notes = vmx.Get("annotation") ?? string.Empty,
        };

        if (vmx.GetBool("vhv.enable"))
        {
            warnings.Add("Nested virtualization is on in VMware. To turn it on in Hyper-V, run Set-VMProcessor -ExposeVirtualizationExtensions $true when the virtual machine is off.");
        }

        if (Enumerable.Range(0, 8).Any(i => vmx.IsPresent($"sharedFolder{i}") || vmx.Get($"sharedFolder{i}.hostPath") is not null))
        {
            warnings.Add("The shared folders are not copied. Use VM > Shared Folders after the import.");
        }

        string[] skipped = SkippedDevices.Where(d => vmx.IsPresent(d.Device)).Select(d => d.Text).ToArray();
        if (skipped.Length > 0)
        {
            warnings.Add("These devices are not copied: " + string.Join(", ", skipped) + ".");
        }

        return vm with { Warnings = warnings };
    }

    /// <summary>
    /// Reads the disks: each present device with a .vmdk file that is not a CD/DVD drive.
    /// </summary>
    /// <param name="vmx">The configuration.</param>
    /// <param name="folder">The folder of the .vmx file on the host.</param>
    /// <param name="warnings">Gets the texts about the parts that are not copied.</param>
    /// <returns>The disks.</returns>
    private List<ForeignDisk> ReadDisks(VmxDocument vmx, string folder, List<string> warnings)
    {
        var disks = new List<ForeignDisk>();
        foreach (string key in vmx.Keys.Order(StringComparer.OrdinalIgnoreCase))
        {
            Match match = DeviceFileKey().Match(key);
            if (!match.Success)
            {
                continue;
            }

            string prefix = match.Groups[1].Value.ToLowerInvariant();
            int controller = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            int unit = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            string device = $"{prefix}{controller}:{unit}";

            // The controller and the device must be present. VMware does not always write "present" for a device of an old file.
            if (!vmx.GetBool($"{prefix}{controller}.present", true) || !vmx.GetBool(device + ".present", true))
            {
                continue;
            }

            string fileName = vmx.Get(key) ?? string.Empty;
            string deviceType = vmx.Get(device + ".deviceType") ?? string.Empty;
            if (deviceType.Contains("cdrom", StringComparison.OrdinalIgnoreCase))
            {
                if (deviceType.Equals("cdrom-image", StringComparison.OrdinalIgnoreCase) && fileName.Length > 0)
                {
                    warnings.Add($"The CD/DVD drive {device} used \"{HostPath.GetFileName(fileName)}\". The new virtual machine has an empty DVD drive.");
                }

                continue;
            }

            if (deviceType.Equals("rawDisk", StringComparison.OrdinalIgnoreCase) || deviceType.Equals("plainDisk", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"The physical disk {device} is not copied.");
                continue;
            }

            if (!fileName.EndsWith(".vmdk", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string diskPath = ResolveDiskPath(folder, fileName, device, warnings);
            ForeignBus bus = Buses.First(b => b.Prefix == prefix).Bus;
            disks.Add(Probe(device, new VmdkFileSource(diskPath, Files.ToLocal), bus, controller, unit));
            if (SnapshotDisk().IsMatch(fileName))
            {
                warnings.Add($"The disk {device} has snapshots. The import copies the current state into one disk. The snapshots are not copied.");
            }
        }

        return disks;
    }

    /// <summary>
    /// Gives the host path of a disk file. A relative name is in the folder of the .vmx file.
    /// An ESXi path (/vmfs/volumes/...) is not a path on the host, so the method uses its file name in the folder of the .vmx file.
    /// </summary>
    /// <param name="folder">The folder of the .vmx file.</param>
    /// <param name="fileName">The file name from the configuration.</param>
    /// <param name="device">The device, for the warning text.</param>
    /// <param name="warnings">Gets the texts about changed paths.</param>
    /// <returns>The full path on the host.</returns>
    private static string ResolveDiskPath(string folder, string fileName, string device, List<string> warnings)
    {
        if (HostPath.IsFullPath(fileName))
        {
            return fileName;
        }

        if (fileName.StartsWith('/'))
        {
            warnings.Add($"The disk {device} has the ESXi path \"{fileName}\". The import uses \"{HostPath.GetFileName(fileName)}\" in the folder of the .vmx file.");
            return HostPath.Combine(folder, HostPath.GetFileName(fileName));
        }

        return HostPath.Combine(folder, fileName);
    }

    /// <summary>
    /// Reads the network adapters: each present "ethernet&lt;n&gt;" device.
    /// </summary>
    /// <param name="vmx">The configuration.</param>
    /// <returns>The adapters, in the order of their numbers.</returns>
    private static List<ForeignNetworkAdapter> ReadAdapters(VmxDocument vmx)
    {
        var adapters = new List<ForeignNetworkAdapter>();
        IEnumerable<int> numbers = vmx.Keys
            .Select(k => EthernetKey().Match(k))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .Distinct()
            .Order();

        foreach (int n in numbers)
        {
            string device = "ethernet" + n.ToString(CultureInfo.InvariantCulture);
            if (!vmx.IsPresent(device))
            {
                continue;
            }

            string addressType = vmx.Get(device + ".addressType") ?? string.Empty;
            string? mac = addressType.Equals("static", StringComparison.OrdinalIgnoreCase)
                ? vmx.Get(device + ".address")
                : vmx.Get(device + ".generatedAddress") ?? vmx.Get(device + ".address");

            adapters.Add(new ForeignNetworkAdapter(device, NetworkName(vmx, device), PlannedNetworkAdapter.NormalizeMac(mac)));
        }

        return adapters;
    }

    /// <summary>
    /// Gives the network of an adapter: the ESXi port group, the Workstation virtual network, or the connection type.
    /// </summary>
    /// <param name="vmx">The configuration.</param>
    /// <param name="device">The adapter, for example "ethernet0".</param>
    /// <returns>The network name for the switch mapping.</returns>
    private static string NetworkName(VmxDocument vmx, string device)
    {
        if (vmx.Get(device + ".networkName") is { Length: > 0 } portGroup)
        {
            return portGroup;
        }

        string type = vmx.Get(device + ".connectionType") ?? "bridged";
        return type.ToLowerInvariant() switch
        {
            "nat" => "NAT",
            "hostonly" => "Host-only",
            "custom" => vmx.Get(device + ".vnet") is { Length: > 0 } vnet ? vnet : "Custom",
            "pvn" => "LAN segment",
            _ => "Bridged",
        };
    }

    /// <summary>Matches the file key of a disk device, for example "scsi0:1.fileName".</summary>
    [GeneratedRegex(@"^(ide|sata|scsi|nvme)(\d+):(\d+)\.fileName$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceFileKey();

    /// <summary>Matches a key of a network adapter, for example "ethernet0.present".</summary>
    [GeneratedRegex(@"^ethernet(\d+)\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EthernetKey();

    /// <summary>Matches the file name of a VMware snapshot disk, for example "web01-000002.vmdk".</summary>
    [GeneratedRegex(@"-\d{6}\.vmdk$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SnapshotDisk();
}
