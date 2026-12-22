using HyperVmware.EasyInstall.Answers;
using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// All the data to make one new virtual machine. The wizard makes the plan on the "Ready to Create" page.
/// </summary>
public sealed record NewVmPlan
{
    /// <summary>The virtual machine name.</summary>
    public required string Name { get; init; }

    /// <summary>The parent folder on the host. The virtual machine gets its own folder in it.</summary>
    public required string Location { get; init; }

    /// <summary>The generation: 1 (BIOS) or 2 (UEFI).</summary>
    public int Generation { get; init; } = 2;

    /// <summary>The startup memory in megabytes.</summary>
    public long MemoryMB { get; init; } = 2048;

    /// <summary>True to use dynamic memory.</summary>
    public bool DynamicMemory { get; init; }

    /// <summary>The number of virtual processors.</summary>
    public int Processors { get; init; } = 2;

    /// <summary>The maximum size of the new dynamically expanding VHDX disk in gigabytes.</summary>
    public int DiskGB { get; init; } = 32;

    /// <summary>The virtual switch for the network adapter. Null for no network adapter. <see cref="NetworkAdapters"/> replaces it when it has items.</summary>
    public string? SwitchName { get; init; }

    /// <summary>
    /// The network adapters, in order. Empty to use <see cref="SwitchName"/> for one adapter.
    /// The import of a VMware or OVF virtual machine uses this list to keep all its adapters.
    /// </summary>
    public IReadOnlyList<PlannedNetworkAdapter> NetworkAdapters { get; init; } = Array.Empty<PlannedNetworkAdapter>();

    /// <summary>
    /// True to add the network adapter for <see cref="SwitchName"/> as a legacy (emulated) adapter. Generation 1 only.
    /// It has no effect when <see cref="NetworkAdapters"/> has items, because each item tells its own type.
    /// </summary>
    public bool LegacyNetworkAdapter { get; init; }

    /// <summary>
    /// True to limit the processor functions, so that an older operating system such as Windows NT 4.0 can run
    /// (Hyper-V LimitCPUID).
    /// </summary>
    public bool CompatibilityForOlderOperatingSystems { get; init; }

    /// <summary>
    /// Virtual hard disks that are already on the host, in boot order. The first disk is the boot disk.
    /// Empty to make one new disk of <see cref="DiskGB"/>. The import of a VMware or OVF virtual machine uses this list
    /// for the converted disks.
    /// </summary>
    public IReadOnlyList<string> ExistingDisks { get; init; } = Array.Empty<string>();

    /// <summary>The installer disc image on the host. Null to install the operating system later.</summary>
    public string? InstallerIsoPath { get; init; }

    /// <summary>The Secure Boot template. Generation 2 only.</summary>
    public SecureBootTemplate SecureBoot { get; init; } = SecureBootTemplate.MicrosoftWindows;

    /// <summary>
    /// True to add a virtual TPM with a local key protector. Generation 2 only. The host must have the Host Guardian Service client.
    /// </summary>
    public bool VirtualTpm { get; init; }

    /// <summary>
    /// The Windows build number of the host. It selects the memory and processor limits (see <see cref="VmLimits"/>).
    /// Zero when it is not known.
    /// </summary>
    public int HostBuild { get; init; }

    /// <summary>True to start the virtual machine when it is ready.</summary>
    public bool StartAfterCreate { get; init; } = true;

    /// <summary>The Easy Install answer disc. Null when Easy Install is off.</summary>
    public AnswerMedia? Answer { get; init; }

    /// <summary>The notes of the virtual machine.</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>The folder of the virtual machine: <see cref="Location"/>\<see cref="Name"/>.</summary>
    public string VmFolder => HostPath.Combine(Location, Name);

    /// <summary>The path of the new virtual hard disk.</summary>
    public string DiskPath => HostPath.Combine(VmFolder, "Virtual Hard Disks", Name + ".vhdx");

    /// <summary>The path of the Easy Install answer disc.</summary>
    public string AnswerIsoPath => HostPath.Combine(VmFolder, "Easy Install", "easy-install.iso");

    /// <summary>The size of the virtual hard disk in bytes.</summary>
    public long DiskBytes => DiskGB * 1024L * 1024L * 1024L;

    /// <summary>True when the provisioner makes a new disk. False when the plan has <see cref="ExistingDisks"/>.</summary>
    public bool CreatesDisk => ExistingDisks.Count == 0;

    /// <summary>The disks to attach, in boot order: the new disk, or the existing disks.</summary>
    public IReadOnlyList<string> DiskPaths => CreatesDisk ? new[] { DiskPath } : ExistingDisks;

    /// <summary>The network adapters to add: <see cref="NetworkAdapters"/>, or one adapter for <see cref="SwitchName"/>.</summary>
    public IReadOnlyList<PlannedNetworkAdapter> EffectiveNetworkAdapters =>
        NetworkAdapters.Count > 0 ? NetworkAdapters
        : SwitchName is { } name ? new[] { LegacyNetworkAdapter ? new PlannedNetworkAdapter(name, Name: PlannedNetworkAdapter.LegacyName, Legacy: true) : new PlannedNetworkAdapter(name) }
        : Array.Empty<PlannedNetworkAdapter>();

    /// <summary>
    /// Finds the errors in the plan.
    /// </summary>
    /// <returns>The error texts. Empty when the plan is good.</returns>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (!HostPath.IsValidName(Name))
        {
            errors.Add("Type a virtual machine name with 1 to 100 characters, without \\ / : * ? \" < > |.");
        }

        if (!HostPath.IsFullPath(Location))
        {
            errors.Add("Type a full folder path on the host for the location, for example D:\\Virtual Machines.");
        }

        if (Generation is not (1 or 2))
        {
            errors.Add("The generation must be 1 or 2.");
        }

        VmLimits limits = VmLimits.For(Generation, HostBuild);
        if (MemoryMB < VmLimits.MinMemoryMB || MemoryMB > limits.MaxMemoryMB || MemoryMB % 2 != 0)
        {
            errors.Add($"The memory must be an even number of megabytes from {VmLimits.MinMemoryMB} to {limits.MaxMemoryMB}.");
        }

        if (Processors < 1 || Processors > limits.MaxProcessors)
        {
            errors.Add($"The number of processors must be from 1 to {limits.MaxProcessors}.");
        }

        if (VirtualTpm && Generation != 2)
        {
            errors.Add("A virtual TPM needs a generation 2 virtual machine.");
        }

        if (CreatesDisk && DiskGB is < 1 or > 65536)
        {
            errors.Add("The disk size must be from 1 GB to 65536 GB.");
        }

        if (ExistingDisks.Any(d => !HostPath.IsFullPath(d)))
        {
            errors.Add("Each virtual hard disk must have a full path on the host.");
        }

        if (NetworkAdapters.Count > PlannedNetworkAdapter.MaxCount)
        {
            errors.Add($"A virtual machine can have at most {PlannedNetworkAdapter.MaxCount} network adapters.");
        }

        IReadOnlyList<PlannedNetworkAdapter> adapters = EffectiveNetworkAdapters;
        if (Generation != 1 && adapters.Any(a => a.Legacy))
        {
            errors.Add("A legacy network adapter needs a generation 1 virtual machine.");
        }

        if (adapters.Count(a => a.Legacy) > PlannedNetworkAdapter.MaxLegacyCount)
        {
            errors.Add($"A virtual machine can have at most {PlannedNetworkAdapter.MaxLegacyCount} legacy network adapters.");
        }

        if (NetworkAdapters.Any(a => a.StaticMacAddress is { } mac && !PlannedNetworkAdapter.IsValidMac(mac)))
        {
            errors.Add("A static MAC address must have 12 hexadecimal digits and must not be a multicast address.");
        }

        if (InstallerIsoPath is { } iso && !HostPath.IsFullPath(iso))
        {
            errors.Add("The installer disc image must have a full path on the host.");
        }

        if (Answer is not null && InstallerIsoPath is null)
        {
            errors.Add("Easy Install needs an installer disc image.");
        }

        return errors;
    }
}
