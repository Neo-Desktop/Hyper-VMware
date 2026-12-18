using System.Text.RegularExpressions;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Vmware;

/// <summary>
/// Reads one VMware disk (.vmdk) without a configuration file. The import makes a generation 1 virtual machine
/// with default hardware, because a disk does not tell the firmware, the memory or the processors.
/// </summary>
public sealed partial class VmdkReader : ForeignVmReader
{
    /// <summary>The memory of a virtual machine from a disk only, in megabytes.</summary>
    public const long DefaultMemoryMB = 2048;

    /// <summary>The number of processors of a virtual machine from a disk only.</summary>
    public const int DefaultProcessors = 2;

    /// <summary>
    /// Makes the reader.
    /// </summary>
    /// <param name="files">Opens the files on the host.</param>
    public VmdkReader(HostFileMap files)
        : base(files)
    {
    }

    /// <inheritdoc />
    public override ForeignVm Read(string hostPath)
    {
        if (ExtentFile().IsMatch(hostPath))
        {
            throw new ConversionException("The file is a data part of a disk. Select the small descriptor file of the disk, without -flat or -s001 in its name.");
        }

        var source = new VmdkFileSource(hostPath, Files.ToLocal);
        long capacity;
        using (DiskImage disk = source.Open())
        {
            capacity = disk.Capacity;
        }

        ForeignBus bus;
        using (Stream stream = Files.OpenRead(hostPath))
        {
            bus = VmdkDescriptor.ReadAdapterType(stream) == "ide" ? ForeignBus.Ide : ForeignBus.Scsi;
        }

        string label = bus == ForeignBus.Ide ? "ide0:0" : "scsi0:0";
        return new ForeignVm
        {
            Name = CleanName(HostPath.GetFileNameWithoutExtension(hostPath), "Imported disk"),
            SourcePath = hostPath,
            Kind = ForeignSourceKind.Vmdk,
            MemoryMB = DefaultMemoryMB,
            Processors = DefaultProcessors,
            Disks = new[] { new ForeignDisk(label, source, capacity, bus, 0, 0) },
            NetworkAdapters = new[] { new ForeignNetworkAdapter("Network adapter 1", "Network", null) },
            Warnings = new[]
            {
                $"A disk has no virtual machine settings. The import uses BIOS firmware (generation 1), {DefaultProcessors} processors and {DefaultMemoryMB} MB memory. Change them below or after the import.",
            },
        };
    }

    /// <summary>Matches the data file of a split or flat disk, for example "web01-flat.vmdk" or "web01-s001.vmdk".</summary>
    [GeneratedRegex(@"-(flat|s\d{3}|f\d{3}|delta|sesparse|ctk)\.vmdk$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExtentFile();
}
