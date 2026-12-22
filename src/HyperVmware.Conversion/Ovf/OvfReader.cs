using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Vmware;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Ovf;

/// <summary>
/// Reads an OVF 1.x or 2.0 package: an .ovf descriptor with its files, or an .ova archive.
/// </summary>
/// <remarks>
/// <para>The reader matches the XML elements and attributes by local name, so that OVF 1.x (rasd:Item) and OVF 2.0
/// (StorageItem, EthernetPortItem) and the namespaces of different tools give the same result.</para>
/// <para>CIM resource types: 3 processor, 4 memory, 5 IDE controller, 6 SCSI controller, 10 network adapter, 14 floppy,
/// 15 and 16 CD/DVD, 17 disk, 20 SATA controller, 23 USB controller, 35 sound card. VMware writes an NVMe controller as type 1
/// with the subtype "vmware.nvme.controller".</para>
/// </remarks>
public sealed partial class OvfReader : ForeignVmReader
{
    /// <summary>
    /// Makes the reader.
    /// </summary>
    /// <param name="files">Opens the files on the host.</param>
    public OvfReader(HostFileMap files)
        : base(files)
    {
    }

    /// <inheritdoc />
    public override ForeignVm Read(string hostPath)
    {
        OvfPackage package = hostPath.EndsWith(".ova", StringComparison.OrdinalIgnoreCase)
            ? new OvaPackage(hostPath, Files)
            : new OvfDirectoryPackage(hostPath, Files);

        XDocument descriptor;
        using (Stream stream = package.OpenDescriptor())
        {
            descriptor = XDocument.Load(stream, LoadOptions.None);
        }

        OvfManifest? manifest = null;
        if (package.ManifestName() is { } manifestName)
        {
            using var reader = new StreamReader(package.OpenFile(manifestName));
            manifest = OvfManifest.Parse(reader.ReadToEnd());
        }

        return Read(hostPath, package, descriptor) with
        {
            Manifest = manifest is { Entries.Count: > 0 } ? new ManifestCheck(package, manifest) : null,
        };
    }

    /// <summary>
    /// Makes the virtual machine from a parsed descriptor.
    /// </summary>
    /// <param name="hostPath">The path of the .ovf or .ova file on the host.</param>
    /// <param name="package">The files of the package.</param>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="ConversionException">The descriptor has no virtual system, or a disk is not supported.</exception>
    public ForeignVm Read(string hostPath, OvfPackage package, XDocument descriptor)
    {
        XElement envelope = descriptor.Root ?? throw new ConversionException("The OVF descriptor is empty.");
        var warnings = new List<string>();

        XElement[] systems = Descendants(envelope, "VirtualSystem").ToArray();
        if (systems.Length == 0)
        {
            throw new ConversionException("The OVF descriptor has no virtual system.");
        }

        XElement system = systems[0];
        if (systems.Length > 1)
        {
            warnings.Add($"The package has {systems.Length} virtual machines. The import uses only the first one, \"{Attr(system, "id")}\".");
        }

        Dictionary<string, (string Href, string? Compression, long? ChunkSize)> files = Children(Child(envelope, "References"), "File")
            .ToDictionary(f => Attr(f, "id") ?? string.Empty, f => (Attr(f, "href") ?? string.Empty, Attr(f, "compression"), (long?)LongAttr(f, "chunkSize")), StringComparer.Ordinal);
        Dictionary<string, XElement> diskSection = Descendants(envelope, "DiskSection").SelectMany(s => Children(s, "Disk"))
            .ToDictionary(d => Attr(d, "diskId") ?? string.Empty, StringComparer.Ordinal);

        XElement hardware = Child(system, "VirtualHardwareSection") ?? throw new ConversionException("The OVF virtual system has no hardware section.");
        XElement[] items = hardware.Elements().Where(e => e.Name.LocalName is "Item" or "StorageItem" or "EthernetPortItem").ToArray();
        Dictionary<string, string> config = Children(hardware, "Config").Concat(Children(hardware, "ExtraConfig"))
            .Where(c => Attr(c, "key") is not null)
            .GroupBy(c => Attr(c, "key")!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => Attr(g.Last(), "value") ?? string.Empty, StringComparer.OrdinalIgnoreCase);

        XElement? os = Child(system, "OperatingSystemSection");
        string guestOs = (os is null ? null : Attr(os, "osType")) ?? Value(os, "Description") ?? string.Empty;

        string name = CleanName(Value(system, "Name") ?? Attr(system, "id"), HostPath.GetFileNameWithoutExtension(hostPath));
        string notes = Value(Child(system, "AnnotationSection"), "Annotation") ?? Value(Child(system, "ProductSection"), "Product") ?? string.Empty;

        List<ForeignDisk> disks = ReadDisks(items, files, diskSection, package);
        var vm = new ForeignVm
        {
            Name = name,
            SourcePath = hostPath,
            Kind = hostPath.EndsWith(".ova", StringComparison.OrdinalIgnoreCase) ? ForeignSourceKind.Ova : ForeignSourceKind.Ovf,
            Uefi = config.TryGetValue("firmware", out string? firmware) && firmware.Equals("efi", StringComparison.OrdinalIgnoreCase),
            SecureBoot = IsOn(config, "bootOptions.efiSecureBootEnabled") || IsOn(config, "uefi.secureBoot.enabled"),
            GuestOsId = guestOs,
            GuestOsFamily = VmwareGuestOs.Family(guestOs),
            MemoryMB = ReadMemoryMB(items),
            Processors = (int)Math.Clamp(items.Where(i => ResourceType(i) == 3).Select(i => LongValue(i, "VirtualQuantity") ?? 1).FirstOrDefault(1), 1, 1024),
            Disks = disks,
            NetworkAdapters = ReadAdapters(items),
            Notes = notes,

            // VMware and VirtualBox write "Hard disk 1" (the boot disk) first.
            BootDiskLabel = disks.FirstOrDefault()?.Label,
        };

        string[] skipped = items.Select(i => ResourceType(i) switch
        {
            14 => "floppy drive",
            23 => "USB controller",
            35 => "sound card",
            21 => "serial port",
            _ => null,
        }).OfType<string>().Distinct().ToArray();
        if (skipped.Length > 0)
        {
            warnings.Add("These devices are not copied: " + string.Join(", ", skipped) + ".");
        }

        if (items.Any(i => ResourceType(i) is 15 or 16 && Value(i, "HostResource") is { Length: > 0 }))
        {
            warnings.Add("A CD/DVD drive of the package has a disc image. The new virtual machine has an empty DVD drive.");
        }

        if (IsOn(config, "nestedHVEnabled") || IsOn(config, "vhv.enable"))
        {
            warnings.Add("Nested virtualization is on in the package. To turn it on in Hyper-V, run Set-VMProcessor -ExposeVirtualizationExtensions $true when the virtual machine is off.");
        }

        return vm with { Warnings = warnings };
    }

    /// <summary>
    /// Tells if a VMware setting is "true".
    /// </summary>
    /// <param name="config">The settings (vmw:Config and vmw:ExtraConfig) by key.</param>
    /// <param name="key">The key.</param>
    /// <returns>True when the setting is there and is on.</returns>
    private static bool IsOn(Dictionary<string, string> config, string key) =>
        config.TryGetValue(key, out string? value) && value.Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the memory size from the memory item, with its allocation units.
    /// </summary>
    /// <param name="items">The hardware items.</param>
    /// <returns>The memory in megabytes. 1024 when the package does not tell.</returns>
    private static long ReadMemoryMB(IEnumerable<XElement> items)
    {
        XElement? memory = items.FirstOrDefault(i => ResourceType(i) == 4);
        if (memory is null || LongValue(memory, "VirtualQuantity") is not { } quantity)
        {
            return 1024;
        }

        // The default unit of memory is a megabyte.
        long units = ParseUnits(Value(memory, "AllocationUnits"), 1024 * 1024);
        return Math.Max(4, (long)((decimal)quantity * units / (1024 * 1024)));
    }

    /// <summary>
    /// Reads the disks: each disk item (type 17) with a disk of the disk section and a file of the package.
    /// </summary>
    /// <param name="items">The hardware items.</param>
    /// <param name="files">The package files by ID: name, compression and chunk size.</param>
    /// <param name="diskSection">The disks of the disk section by ID.</param>
    /// <param name="package">The files of the package.</param>
    /// <returns>The disks.</returns>
    /// <exception cref="ConversionException">A disk is compressed, split into chunks, not a VMDK or missing.</exception>
    private static List<ForeignDisk> ReadDisks(XElement[] items, Dictionary<string, (string Href, string? Compression, long? ChunkSize)> files, Dictionary<string, XElement> diskSection, OvfPackage package)
    {
        Dictionary<string, XElement> byInstance = items
            .Where(i => Value(i, "InstanceID") is not null)
            .GroupBy(i => Value(i, "InstanceID")!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var controllerNumbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var disks = new List<ForeignDisk>();
        foreach (XElement item in items.Where(i => ResourceType(i) == 17))
        {
            string label = Value(item, "ElementName") ?? $"Hard disk {disks.Count + 1}";
            string resource = Value(item, "HostResource") ?? string.Empty;
            Match match = DiskReference().Match(resource);
            if (!match.Success || !diskSection.TryGetValue(match.Groups[1].Value, out XElement? disk))
            {
                throw new ConversionException($"The disk \"{label}\" refers to \"{resource}\", which is not in the disk section.");
            }

            string? fileRef = Attr(disk, "fileRef");
            if (fileRef is null || !files.TryGetValue(fileRef, out var file))
            {
                // A disk without a file is a new empty disk. Hyper-V can add it after the import.
                throw new ConversionException($"The disk \"{label}\" has no file in the package. Add an empty disk after the import instead.");
            }

            string format = Attr(disk, "format") ?? string.Empty;
            if (format.Length > 0 && !format.Contains("vmdk", StringComparison.OrdinalIgnoreCase))
            {
                throw new ConversionException($"The disk \"{file.Href}\" has the format \"{format}\". The import converts only VMDK disks.");
            }

            if (file.Compression is { Length: > 0 } compression && !compression.Equals("identity", StringComparison.OrdinalIgnoreCase))
            {
                throw new ConversionException($"The disk \"{file.Href}\" is compressed with {compression}. Export the package again without compression.");
            }

            if (file.ChunkSize is > 0)
            {
                throw new ConversionException($"The disk \"{file.Href}\" is split into chunks. Export the package again without chunks.");
            }

            if (!package.Contains(file.Href))
            {
                throw new ConversionException($"The disk file \"{file.Href}\" is not in the package.");
            }

            (ForeignBus bus, int controller) = Controller(item, byInstance, controllerNumbers);
            int unit = (int)(LongValue(item, "AddressOnParent") ?? 0);
            disks.Add(Probe(label, package.DiskSource(file.Href), bus, controller, unit));
        }

        return disks;
    }

    /// <summary>
    /// Finds the controller of a disk item: its bus type and its number among the controllers of the same type.
    /// </summary>
    /// <param name="item">The disk item.</param>
    /// <param name="byInstance">All items by instance ID.</param>
    /// <param name="numbers">The numbers given so far, by instance ID of the controller.</param>
    /// <returns>The bus and the controller number.</returns>
    private static (ForeignBus Bus, int Number) Controller(XElement item, Dictionary<string, XElement> byInstance, Dictionary<string, int> numbers)
    {
        string? parentId = Value(item, "Parent");
        if (parentId is null || !byInstance.TryGetValue(parentId, out XElement? parent))
        {
            return (ForeignBus.Scsi, 0);
        }

        string subtype = Value(parent, "ResourceSubType") ?? string.Empty;
        ForeignBus bus = ResourceType(parent) switch
        {
            5 => ForeignBus.Ide,
            20 => ForeignBus.Sata,
            _ when subtype.Contains("nvme", StringComparison.OrdinalIgnoreCase) => ForeignBus.Nvme,
            _ when subtype.Contains("sata", StringComparison.OrdinalIgnoreCase) || subtype.Contains("ahci", StringComparison.OrdinalIgnoreCase) => ForeignBus.Sata,
            _ => ForeignBus.Scsi,
        };

        if (!numbers.TryGetValue(parentId, out int number))
        {
            number = LongValue(parent, "Address") is { } address ? (int)address : numbers.Count;
            numbers[parentId] = number;
        }

        return (bus, number);
    }

    /// <summary>
    /// Reads the network adapters: each item of type 10.
    /// </summary>
    /// <param name="items">The hardware items.</param>
    /// <returns>The adapters.</returns>
    private static List<ForeignNetworkAdapter> ReadAdapters(IEnumerable<XElement> items)
    {
        var adapters = new List<ForeignNetworkAdapter>();
        foreach (XElement item in items.Where(i => ResourceType(i) == 10))
        {
            string label = Value(item, "ElementName") ?? $"Network adapter {adapters.Count + 1}";
            string network = Value(item, "Connection") is { Length: > 0 } connection ? connection : "Network";
            adapters.Add(new ForeignNetworkAdapter(label, network, PlannedNetworkAdapter.NormalizeMac(Value(item, "Address"))));
        }

        return adapters;
    }

    /// <summary>
    /// Changes OVF allocation units to a number of bytes, for example "byte * 2^20" to 1048576, "MegaBytes" to 1048576.
    /// </summary>
    /// <param name="units">The units text. Null or empty gives <paramref name="defaultBytes"/>.</param>
    /// <param name="defaultBytes">The number of bytes when the text is empty or not known.</param>
    /// <returns>The number of bytes in one unit.</returns>
    public static long ParseUnits(string? units, long defaultBytes)
    {
        if (string.IsNullOrWhiteSpace(units))
        {
            return defaultBytes;
        }

        string text = units.Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        switch (text)
        {
            case "byte" or "bytes":
                return 1;
            case "kilobytes" or "kb":
                return 1024;
            case "megabytes" or "mb":
                return 1024 * 1024;
            case "gigabytes" or "gb":
                return 1024L * 1024 * 1024;
        }

        Match match = UnitsExpression().Match(text);
        if (!match.Success)
        {
            return defaultBytes;
        }

        long multiplier = match.Groups[1].Success ? long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
        int power = match.Groups[3].Success ? int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : 1;
        long baseValue = match.Groups[2].Success ? long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
        return power is < 0 or > 62 ? defaultBytes : multiplier * (long)Math.Pow(baseValue, power);
    }

    /// <summary>
    /// Gives the CIM resource type of an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The type, or 0 when the item has none.</returns>
    private static long ResourceType(XElement item) => LongValue(item, "ResourceType") ?? 0;

    /// <summary>
    /// Gives the first child element with a local name.
    /// </summary>
    /// <param name="parent">The parent. Can be null.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The child, or null.</returns>
    private static XElement? Child(XElement? parent, string localName) => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    /// <summary>
    /// Gives the child elements with a local name.
    /// </summary>
    /// <param name="parent">The parent. Can be null.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The children.</returns>
    private static IEnumerable<XElement> Children(XElement? parent, string localName) =>
        parent?.Elements().Where(e => e.Name.LocalName == localName) ?? Enumerable.Empty<XElement>();

    /// <summary>
    /// Gives the descendant elements with a local name.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The descendants.</returns>
    private static IEnumerable<XElement> Descendants(XElement parent, string localName) => parent.Descendants().Where(e => e.Name.LocalName == localName);

    /// <summary>
    /// Gives the trimmed text of the first child element with a local name.
    /// </summary>
    /// <param name="parent">The parent. Can be null.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The text, or null when there is no such child or the text is empty.</returns>
    private static string? Value(XElement? parent, string localName) =>
        Child(parent, localName)?.Value.Trim() is { Length: > 0 } text ? text : null;

    /// <summary>
    /// Gives the value of a child element as a whole number.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The number, or null.</returns>
    private static long? LongValue(XElement parent, string localName) =>
        long.TryParse(Value(parent, localName), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : null;

    /// <summary>
    /// Gives the value of an attribute with a local name in any namespace.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or null.</returns>
    private static string? Attr(XElement element, string localName) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName == localName)?.Value;

    /// <summary>
    /// Gives the value of an attribute as a whole number.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The number, or null.</returns>
    private static long? LongAttr(XElement element, string localName) =>
        long.TryParse(Attr(element, localName), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : null;

    /// <summary>Matches a disk reference, for example "ovf:/disk/vmdisk1" or "/disk/vmdisk1".</summary>
    [GeneratedRegex(@"(?:ovf:)?/disk/(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex DiskReference();

    /// <summary>Matches allocation units, for example "byte*2^20" or "byte*1024".</summary>
    [GeneratedRegex(@"^(?:(\d+)\*)?byte(?:s)?(?:\*(\d+)(?:\^(\d+))?)?$", RegexOptions.CultureInvariant)]
    private static partial Regex UnitsExpression();
}
