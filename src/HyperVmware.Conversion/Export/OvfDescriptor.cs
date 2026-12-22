using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// The sizes of one exported disk file.
/// </summary>
/// <param name="FileBytes">The size of the VMDK file.</param>
/// <param name="PopulatedBytes">The size of the allocated disk data.</param>
public readonly record struct ExportedDisk(long FileBytes, long PopulatedBytes);

/// <summary>
/// Makes the OVF 1.1 descriptor (.ovf) of an exported virtual machine, for VMware Workstation, ESXi and other products.
/// </summary>
/// <remarks>
/// The OVF schema needs the elements of an Item in alphabetical order. CIM resource types: 3 processor, 4 memory, 5 IDE controller,
/// 10 network adapter, 15 CD/DVD drive, 17 disk, 20 SATA controller.
/// </remarks>
public sealed class OvfDescriptor
{
    private static readonly XNamespace Ovf = "http://schemas.dmtf.org/ovf/envelope/1";
    private static readonly XNamespace Rasd = "http://schemas.dmtf.org/wbem/wscim/1/cim-schema/2/CIM_ResourceAllocationSettingData";
    private static readonly XNamespace Vssd = "http://schemas.dmtf.org/wbem/wscim/1/cim-schema/2/CIM_VirtualSystemSettingData";
    private static readonly XNamespace Vmw = "http://www.vmware.com/schema/ovf";

    /// <summary>The maximum number of cores in one virtual socket.</summary>
    private const int MaxCoresPerSocket = 64;

    /// <summary>VMware needs a memory size that is a multiple of 4 MB.</summary>
    private const int MemoryStepMB = 4;

    private readonly OvfExportPlan _plan;
    private readonly IReadOnlyList<ExportedDisk> _disks;
    private int _lastInstance;

    /// <summary>
    /// Makes the builder.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="disks">The sizes of the disk files, in the order of the disks.</param>
    private OvfDescriptor(OvfExportPlan plan, IReadOnlyList<ExportedDisk> disks)
    {
        _plan = plan;
        _disks = disks;
    }

    /// <summary>
    /// Makes the descriptor as UTF-8 XML.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="disks">The sizes of the disk files, in the order of the disks.</param>
    /// <returns>The bytes of the .ovf file.</returns>
    public static byte[] Create(OvfExportPlan plan, IReadOnlyList<ExportedDisk> disks)
    {
        using var memory = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\n" };
        using (var writer = XmlWriter.Create(memory, settings))
        {
            new OvfDescriptor(plan, disks).Build().Save(writer);
        }

        return memory.ToArray();
    }

    /// <summary>
    /// Makes the XML document.
    /// </summary>
    /// <returns>The document.</returns>
    private XDocument Build()
    {
        ExportMachine vm = _plan.Machine;
        IReadOnlyList<string> names = _plan.DiskNames;
        string[] networks = vm.NetworkAdapters.Select(a => Clean(a.NetworkName)).Distinct(StringComparer.Ordinal).ToArray();

        return new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                Ovf + "Envelope",
                new XAttribute("xmlns", Ovf.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "ovf", Ovf.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "rasd", Rasd.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "vssd", Vssd.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "vmw", Vmw.NamespaceName),
                new XElement(
                    Ovf + "References",
                    names.Select((name, i) => new XElement(
                        Ovf + "File",
                        new XAttribute(Ovf + "href", name),
                        new XAttribute(Ovf + "id", FileId(i)),
                        new XAttribute(Ovf + "size", _disks[i].FileBytes)))),
                Section("DiskSection", "The virtual disks", vm.Disks.Select((disk, i) => new XElement(
                    Ovf + "Disk",
                    new XAttribute(Ovf + "capacity", StreamOptimizedVmdkWriter.RoundCapacity(disk.CapacityBytes)),
                    new XAttribute(Ovf + "capacityAllocationUnits", "byte"),
                    new XAttribute(Ovf + "diskId", DiskId(i)),
                    new XAttribute(Ovf + "fileRef", FileId(i)),
                    new XAttribute(Ovf + "format", "http://www.vmware.com/interfaces/specifications/vmdk.html#streamOptimized"),
                    new XAttribute(Ovf + "populatedSize", _disks[i].PopulatedBytes)))),
                Section("NetworkSection", "The networks", networks.Select(n => new XElement(
                    Ovf + "Network",
                    new XAttribute(Ovf + "name", n),
                    new XElement(Ovf + "Description", $"The {n} network")))),
                VirtualSystem(vm)));
    }

    /// <summary>
    /// Makes the VirtualSystem element.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The element.</returns>
    private XElement VirtualSystem(ExportMachine vm)
    {
        string notes = Clean(vm.Notes).Trim();
        return new XElement(
            Ovf + "VirtualSystem",
            new XAttribute(Ovf + "id", _plan.BaseName),
            new XElement(Ovf + "Info", "A virtual machine"),
            new XElement(Ovf + "Name", Clean(vm.Name)),
            new XElement(
                Ovf + "OperatingSystemSection",
                new XAttribute(Ovf + "id", _plan.Guest.CimId),
                new XAttribute(Vmw + "osType", _plan.Guest.Id),
                new XElement(Ovf + "Info", "The guest operating system"),
                new XElement(Ovf + "Description", _plan.Guest.DisplayName)),
            Section("VirtualHardwareSection", "The virtual hardware", Hardware(vm)),
            notes.Length == 0 ? null : Section("AnnotationSection", "The notes", new[] { new XElement(Ovf + "Annotation", notes) }));
    }

    /// <summary>
    /// Makes the content of the hardware section: the system, the items and the VMware settings.
    /// </summary>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The elements.</returns>
    private IEnumerable<XElement> Hardware(ExportMachine vm)
    {
        yield return new XElement(
            Ovf + "System",
            new XElement(Vssd + "ElementName", "Virtual Hardware Family"),
            new XElement(Vssd + "InstanceID", 0),
            new XElement(Vssd + "VirtualSystemIdentifier", Clean(vm.Name)),
            new XElement(Vssd + "VirtualSystemType", FormattableString.Invariant($"vmx-{_plan.Guest.HardwareVersion}")));

        XElement processor = Item(3, $"{vm.Processors} virtual CPU(s)", ("AllocationUnits", "hertz * 10^6"), ("VirtualQuantity", vm.Processors));
        processor.Add(new XElement(Vmw + "CoresPerSocket", new XAttribute(Ovf + "required", "false"), CoresPerSocket(vm.Processors)));
        yield return processor;

        long memory = (vm.MemoryMB + MemoryStepMB - 1) / MemoryStepMB * MemoryStepMB;
        yield return Item(4, $"{memory}MB of memory", ("AllocationUnits", "byte * 2^20"), ("VirtualQuantity", memory));

        var controllers = new Dictionary<(ForeignBus, int), string>();
        IEnumerable<DriveSlot> slots = vm.Disks.Select(d => new DriveSlot(d.Bus, d.Controller, d.Unit)).Concat(vm.OpticalDrives);
        foreach ((ForeignBus bus, int number) in slots.Select(s => (s.Bus, s.Controller)).Distinct().OrderBy(c => c))
        {
            XElement controller = bus == ForeignBus.Ide
                ? Item(5, $"IDE {number}", ("Address", number))
                : Item(20, $"SATA Controller {number}", ("Address", number), ("ResourceSubType", "vmware.sata.ahci"));
            controllers[(bus, number)] = controller.Element(Rasd + "InstanceID")!.Value;
            yield return controller;
        }

        for (int i = 0; i < vm.Disks.Count; i++)
        {
            ForeignDisk disk = vm.Disks[i];
            yield return Item(
                17, $"Hard disk {i + 1}",
                ("AddressOnParent", disk.Unit), ("HostResource", "ovf:/disk/" + DiskId(i)), ("Parent", controllers[(disk.Bus, disk.Controller)]));
        }

        for (int i = 0; i < vm.OpticalDrives.Count; i++)
        {
            DriveSlot drive = vm.OpticalDrives[i];
            yield return Optional(Item(
                15, $"CD/DVD drive {i + 1}",
                ("AddressOnParent", drive.Unit), ("AutomaticAllocation", "false"), ("Parent", controllers[(drive.Bus, drive.Controller)]),
                ("ResourceSubType", "vmware.cdrom.remotepassthrough")));
        }

        for (int i = 0; i < vm.NetworkAdapters.Count; i++)
        {
            ExportNetworkAdapter adapter = vm.NetworkAdapters[i];
            yield return Item(
                10, $"Network adapter {i + 1}",
                ("AddressOnParent", i), ("AutomaticAllocation", adapter.Connected ? "true" : "false"), ("Connection", Clean(adapter.NetworkName)),
                ("ResourceSubType", _plan.Guest.NetworkAdapter));
        }

        yield return Config("firmware", vm.Uefi ? "efi" : "bios");
        if (vm.Uefi)
        {
            yield return Config("bootOptions.efiSecureBootEnabled", vm.SecureBoot ? "true" : "false");
        }

        if (vm.NestedVirtualization)
        {
            yield return Config("nestedHVEnabled", "true");
        }
    }

    /// <summary>
    /// Makes a hardware item. The method adds the name, the instance number and the type, and sorts the elements.
    /// </summary>
    /// <param name="resourceType">The CIM resource type.</param>
    /// <param name="name">The display name.</param>
    /// <param name="values">The other values, by element name.</param>
    /// <returns>The item.</returns>
    private XElement Item(int resourceType, string name, params (string Name, object Value)[] values)
    {
        var all = new List<(string Name, object Value)>(values)
        {
            ("ElementName", name),
            ("InstanceID", ++_lastInstance),
            ("ResourceType", resourceType),
        };
        return new XElement(Ovf + "Item", all.OrderBy(v => v.Name, StringComparer.Ordinal).Select(v => new XElement(Rasd + v.Name, v.Value)));
    }

    /// <summary>
    /// Marks an item that a product can ignore.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The same item.</returns>
    private static XElement Optional(XElement item)
    {
        item.SetAttributeValue(Ovf + "required", "false");
        return item;
    }

    /// <summary>
    /// Makes a VMware setting. A product that does not know the setting ignores it.
    /// </summary>
    /// <param name="key">The name of the setting.</param>
    /// <param name="value">The value.</param>
    /// <returns>The element.</returns>
    private static XElement Config(string key, string value) => new(
        Vmw + "Config", new XAttribute(Ovf + "required", "false"), new XAttribute(Vmw + "key", key), new XAttribute(Vmw + "value", value));

    /// <summary>
    /// Makes a section with its Info element.
    /// </summary>
    /// <param name="name">The element name.</param>
    /// <param name="info">The text about the section.</param>
    /// <param name="content">The content.</param>
    /// <returns>The section.</returns>
    private static XElement Section(string name, string info, IEnumerable<XElement> content) => new(Ovf + name, new XElement(Ovf + "Info", info), content);

    /// <summary>
    /// Gives the number of cores in each socket: all processors in one socket, or the largest equal share of at most 64.
    /// Windows clients use only two sockets, so one core in each socket is not correct.
    /// </summary>
    /// <param name="processors">The number of virtual processors.</param>
    /// <returns>The number of cores.</returns>
    internal static int CoresPerSocket(int processors) =>
        Enumerable.Range(1, Math.Min(processors, MaxCoresPerSocket)).Last(c => processors % c == 0);

    /// <summary>
    /// Removes the characters that XML does not permit.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without these characters.</returns>
    private static string Clean(string text) =>
        string.Concat(text.EnumerateRunes().Where(r => !r.IsBmp || XmlConvert.IsXmlChar((char)r.Value)));

    /// <summary>
    /// Gives the ID of a file reference.
    /// </summary>
    /// <param name="index">The disk index, from 0.</param>
    /// <returns>The ID.</returns>
    private static string FileId(int index) => "file" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Gives the ID of a disk.
    /// </summary>
    /// <param name="index">The disk index, from 0.</param>
    /// <returns>The ID.</returns>
    private static string DiskId(int index) => "vmdisk" + (index + 1).ToString(CultureInfo.InvariantCulture);
}
