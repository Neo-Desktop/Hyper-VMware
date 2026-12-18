using System.Globalization;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Vmware;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Import;

/// <summary>
/// The choices of the user for one import.
/// </summary>
public sealed record ForeignImportSettings
{
    /// <summary>The name of the new virtual machine.</summary>
    public required string Name { get; init; }

    /// <summary>The parent folder on the host. The virtual machine gets its own folder in it.</summary>
    public required string Location { get; init; }

    /// <summary>
    /// The virtual switch for each source network name. A network that is not in the map, or that maps to null or an empty name,
    /// gives an adapter that is not connected.
    /// </summary>
    public IReadOnlyDictionary<string, string?> SwitchMap { get; init; } = new Dictionary<string, string?>();

    /// <summary>The memory in megabytes. Null to use the memory of the source.</summary>
    public long? MemoryMB { get; init; }

    /// <summary>The number of processors. Null to use the number of the source.</summary>
    public int? Processors { get; init; }

    /// <summary>The Hyper-V generation, 1 or 2. Null to use the generation that matches the source firmware.</summary>
    public int? Generation { get; init; }

    /// <summary>The label of the disk to start from (see <see cref="ForeignDisk.Label"/>). Null to use the boot disk of the source.</summary>
    public string? BootDisk { get; init; }

    /// <summary>True to keep the MAC addresses of the source. Use it when the source virtual machine will not run again.</summary>
    public bool KeepMacAddresses { get; init; }

    /// <summary>True to start the virtual machine after the import.</summary>
    public bool StartAfterImport { get; init; }

    /// <summary>True to check the files of an OVF package against its manifest before the conversion.</summary>
    public bool VerifyManifest { get; init; } = true;
}

/// <summary>
/// One disk to convert.
/// </summary>
/// <param name="Disk">The source disk.</param>
/// <param name="TargetPath">The path of the new VHDX file on the host.</param>
public sealed record DiskConversionJob(ForeignDisk Disk, string TargetPath);

/// <summary>
/// The mapping of a VMware or OVF virtual machine to Hyper-V: the plan of the new virtual machine and the disk conversions.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Firmware: UEFI gives generation 2, BIOS gives generation 1. Secure Boot uses the Windows template for Windows guests
/// and the UEFI certificate authority template for the other guests.</item>
/// <item>Disks: all disks become dynamic VHDX files in "&lt;location&gt;\&lt;name&gt;\Virtual Hard Disks". The boot disk is first.</item>
/// <item>Memory: static memory, rounded up to an even number of megabytes (a Hyper-V rule).</item>
/// <item>Network: one adapter for each source adapter, connected to the mapped switch.</item>
/// </list>
/// </remarks>
public sealed class ForeignImportPlan
{
    /// <summary>
    /// Makes a plan.
    /// </summary>
    /// <param name="source">The source virtual machine.</param>
    /// <param name="settings">The choices of the user.</param>
    /// <param name="vmPlan">The plan of the new virtual machine.</param>
    /// <param name="disks">The disk conversions, in boot order.</param>
    private ForeignImportPlan(ForeignVm source, ForeignImportSettings settings, NewVmPlan vmPlan, IReadOnlyList<DiskConversionJob> disks)
    {
        Source = source;
        Settings = settings;
        VmPlan = vmPlan;
        Disks = disks;
    }

    /// <summary>The source virtual machine.</summary>
    public ForeignVm Source { get; }

    /// <summary>The choices of the user.</summary>
    public ForeignImportSettings Settings { get; }

    /// <summary>The plan of the new virtual machine. Its disks are the targets of <see cref="Disks"/>.</summary>
    public NewVmPlan VmPlan { get; }

    /// <summary>The disk conversions, in boot order.</summary>
    public IReadOnlyList<DiskConversionJob> Disks { get; }

    /// <summary>The VHDX block size for the guest. See <see cref="VhdxDiskConverter.BlockSizeFor"/>.</summary>
    public long BlockSize => VhdxDiskConverter.BlockSizeFor(Source.GuestOsFamily);

    /// <summary>
    /// Makes the plan for a source and the choices of the user.
    /// </summary>
    /// <param name="source">The source virtual machine.</param>
    /// <param name="settings">The choices of the user.</param>
    /// <returns>The plan. Call <see cref="Validate"/> before the import.</returns>
    public static ForeignImportPlan Create(ForeignVm source, ForeignImportSettings settings)
    {
        string name = settings.Name.Trim();
        string location = settings.Location.Trim();
        int generation = settings.Generation ?? source.Generation;
        string diskFolder = HostPath.Combine(location, name, "Virtual Hard Disks");

        IReadOnlyList<ForeignDisk> ordered = (settings.BootDisk is null ? source : source with { BootDiskLabel = settings.BootDisk }).DisksInBootOrder();
        var jobs = new List<DiskConversionJob>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            string fileName = i == 0 ? name + ".vhdx" : $"{name}_{i.ToString(CultureInfo.InvariantCulture)}.vhdx";
            jobs.Add(new DiskConversionJob(ordered[i], HostPath.Combine(diskFolder, fileName)));
        }

        var adapters = source.NetworkAdapters
            .Select((a, i) => new PlannedNetworkAdapter(
                SwitchFor(settings, a.NetworkName),
                settings.KeepMacAddresses ? a.MacAddress : null,
                source.NetworkAdapters.Count == 1 ? "Network Adapter" : $"Network Adapter {(i + 1).ToString(CultureInfo.InvariantCulture)}"))
            .ToArray();

        long memory = settings.MemoryMB ?? source.MemoryMB;
        var vmPlan = new NewVmPlan
        {
            Name = name,
            Location = location,
            Generation = generation,
            MemoryMB = Math.Max(32, memory + (memory % 2)),
            DynamicMemory = false,
            Processors = settings.Processors ?? source.Processors,
            ExistingDisks = jobs.Select(j => j.TargetPath).ToArray(),
            NetworkAdapters = adapters,
            SecureBoot = generation == 2 && source.SecureBoot ? SecureBootFor(source.GuestOsFamily) : SecureBootTemplate.Off,
            StartAfterCreate = settings.StartAfterImport,
            Notes = BuildNotes(source),
        };

        return new ForeignImportPlan(source, settings, vmPlan, jobs);
    }

    /// <summary>
    /// Finds the errors in the plan.
    /// </summary>
    /// <returns>The error texts. Empty when the plan is good.</returns>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>(VmPlan.Validate());
        if (Disks.Count == 0)
        {
            errors.Add("The source has no disk to import.");
        }

        if (VmPlan.Generation == 1 && Disks.Count > 0 && Disks[0].Disk.CapacityBytes > MaxIdeDiskBytes)
        {
            errors.Add("The boot disk is larger than 2040 GB. A generation 1 virtual machine starts only from an IDE disk of at most 2040 GB.");
        }

        if (Disks.Any(d => d.Disk.CapacityBytes > MaxVhdxBytes))
        {
            errors.Add("A disk is larger than 64 TB, the maximum size of a VHDX file.");
        }

        return errors;
    }

    /// <summary>The maximum size of an IDE disk in Hyper-V: 2040 GB.</summary>
    private const long MaxIdeDiskBytes = 2040L * 1024 * 1024 * 1024;

    /// <summary>The maximum size of a VHDX file: 64 TB.</summary>
    private const long MaxVhdxBytes = 64L * 1024 * 1024 * 1024 * 1024;

    /// <summary>
    /// Gives the switch for a source network.
    /// </summary>
    /// <param name="settings">The choices of the user.</param>
    /// <param name="networkName">The source network.</param>
    /// <returns>The switch name, or null for an adapter that is not connected.</returns>
    private static string? SwitchFor(ForeignImportSettings settings, string networkName) =>
        settings.SwitchMap.TryGetValue(networkName, out string? switchName) && !string.IsNullOrWhiteSpace(switchName) ? switchName : null;

    /// <summary>
    /// Gives the Secure Boot template for a guest: the Windows template for Windows, otherwise the UEFI certificate authority.
    /// </summary>
    /// <param name="family">The guest operating system group.</param>
    /// <returns>The template.</returns>
    public static SecureBootTemplate SecureBootFor(GuestOsFamily family) =>
        family == GuestOsFamily.Windows ? SecureBootTemplate.MicrosoftWindows : SecureBootTemplate.MicrosoftUefiCertificateAuthority;

    /// <summary>
    /// Makes the notes of the new virtual machine: the source notes and a line that tells where it came from.
    /// </summary>
    /// <param name="source">The source virtual machine.</param>
    /// <returns>The notes.</returns>
    private static string BuildNotes(ForeignVm source)
    {
        string origin = $"Imported from {HostPath.GetFileName(source.SourcePath)} by Hyper-VMware.";
        return source.Notes.Length == 0 ? origin : source.Notes.TrimEnd() + Environment.NewLine + Environment.NewLine + origin;
    }
}
