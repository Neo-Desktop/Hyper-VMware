namespace HyperVmware.EasyInstall.GuestOs;

/// <summary>
/// The guest operating systems that the New Virtual Machine wizard knows.
/// </summary>
public static class GuestOsCatalog
{
    /// <summary>
    /// The client editions. Each generic key is the public Microsoft key that selects the edition
    /// during Setup. The key does not activate Windows.
    /// </summary>
    private static readonly WindowsEdition[] ClientEditions =
    {
        new("Pro", null, "VK7JG-NPHTM-C97JM-9MPGT-3V66T"),
        new("Home", null, "YTMG3-N6DKC-DKB77-7M9GH-8HVX7"),
        new("Education", null, "YNMGQ-8RYV3-4PGQ3-C8XTP-7CFBY"),
        new("Enterprise", null, "XGVPP-NMH47-7TTHJ-W3FW7-8HV2C"),
        new("Pro for Workstations", null, "DXG7C-N36C4-C4HTG-X4T3X-2YV77"),
    };

    /// <summary>
    /// The server editions. The image order is the same on all Windows Server 2016 to 2025 discs,
    /// retail and evaluation. No key is necessary to select the image.
    /// </summary>
    private static readonly WindowsEdition[] ServerEditions =
    {
        new("Standard (Desktop Experience)", 2, null),
        new("Standard (Server Core)", 1, null),
        new("Datacenter (Desktop Experience)", 4, null),
        new("Datacenter (Server Core)", 3, null),
    };

    /// <summary>Windows 11.</summary>
    public static GuestOsProfile Windows11 { get; } = Windows("windows11", "Windows 11", server: false, memoryMB: 4096, windows11: true);

    /// <summary>Windows 10.</summary>
    public static GuestOsProfile Windows10 { get; } = Windows("windows10", "Windows 10", server: false, memoryMB: 2048, windows11: false);

    /// <summary>Windows Server 2025.</summary>
    public static GuestOsProfile WindowsServer2025 { get; } = Windows("windows-server-2025", "Windows Server 2025", server: true, memoryMB: 4096, windows11: false);

    /// <summary>Windows Server 2022.</summary>
    public static GuestOsProfile WindowsServer2022 { get; } = Windows("windows-server-2022", "Windows Server 2022", server: true, memoryMB: 4096, windows11: false);

    /// <summary>Windows Server 2019.</summary>
    public static GuestOsProfile WindowsServer2019 { get; } = Windows("windows-server-2019", "Windows Server 2019", server: true, memoryMB: 2048, windows11: false);

    /// <summary>Ubuntu Server 20.04 or later, or Ubuntu Desktop 24.04 or later.</summary>
    public static GuestOsProfile Ubuntu { get; } = new()
    {
        Id = "ubuntu",
        DisplayName = "Ubuntu",
        Family = GuestOsFamily.Ubuntu,
        SupportsEasyInstall = true,
        MemoryMB = 4096,
        Processors = 2,
        DiskGB = 32,
    };

    /// <summary>Red Hat Enterprise Linux and the distributions that use the same installer.</summary>
    public static GuestOsProfile RedHat { get; } = new()
    {
        Id = "redhat",
        DisplayName = "Red Hat family (RHEL, Fedora, Rocky, AlmaLinux, CentOS Stream)",
        Family = GuestOsFamily.RedHat,
        SupportsEasyInstall = true,
        MemoryMB = 4096,
        Processors = 2,
        DiskGB = 32,
    };

    /// <summary>Debian. Its installer reads an answer file only from a boot parameter, so Easy Install is not available.</summary>
    public static GuestOsProfile Debian { get; } = new()
    {
        Id = "debian",
        DisplayName = "Debian",
        Family = GuestOsFamily.Debian,
        MemoryMB = 2048,
        Processors = 2,
        DiskGB = 32,
    };

    /// <summary>A different Linux distribution.</summary>
    public static GuestOsProfile OtherLinux { get; } = new()
    {
        Id = "other-linux",
        DisplayName = "Other Linux",
        Family = GuestOsFamily.OtherLinux,
        MemoryMB = 2048,
        Processors = 2,
        DiskGB = 32,
    };

    /// <summary>
    /// Windows XP and Windows Server 2003. They have no driver for the synthetic network adapter.
    /// </summary>
    public static GuestOsProfile WindowsXp { get; } = Legacy("windows-xp", "Windows XP or Server 2003", GuestOsFamily.Windows, memoryMB: 512, diskGB: 16, cpuCompatibility: false);

    /// <summary>
    /// Windows 2000. It has no driver for the synthetic network adapter.
    /// </summary>
    public static GuestOsProfile Windows2000 { get; } = Legacy("windows-2000", "Windows 2000", GuestOsFamily.Windows, memoryMB: 512, diskGB: 8, cpuCompatibility: false);

    /// <summary>
    /// Windows NT 4.0. Setup stops with a STOP error on a new processor without the processor compatibility.
    /// The 2 GB disk is the largest boot partition that Setup can make.
    /// NT 4.0 without a service pack stops with STOP 0x0A at the first start with more memory, so the profile uses 64 MB.
    /// Increase the memory after Service Pack 6a is installed.
    /// </summary>
    public static GuestOsProfile WindowsNt4 { get; } = Legacy("windows-nt4", "Windows NT 4.0", GuestOsFamily.Windows, memoryMB: 64, diskGB: 2, cpuCompatibility: true);

    /// <summary>
    /// Windows 95, Windows 98 and Windows Me. They need the processor compatibility and at most 512 MB of memory.
    /// The 2 GB disk is the largest FAT16 partition, which all three can use.
    /// </summary>
    public static GuestOsProfile Windows9x { get; } = Legacy("windows-9x", "Windows 9x (95, 98, Me)", GuestOsFamily.Windows, memoryMB: 256, diskGB: 2, cpuCompatibility: true);

    /// <summary>
    /// MS-DOS and the operating systems that are compatible with it. They need the processor compatibility.
    /// </summary>
    public static GuestOsProfile MsDos { get; } = Legacy("ms-dos", "MS-DOS", GuestOsFamily.Other, memoryMB: 32, diskGB: 2, cpuCompatibility: true);

    /// <summary>An operating system that is not in the list.</summary>
    public static GuestOsProfile Other { get; } = new()
    {
        Id = "other",
        DisplayName = "Other",
        Family = GuestOsFamily.Other,
        MemoryMB = 2048,
        Processors = 1,
        DiskGB = 32,
        SecureBoot = SecureBootTemplate.Off,
    };

    /// <summary>All the profiles, in the order that the wizard shows them.</summary>
    public static IReadOnlyList<GuestOsProfile> All { get; } = new[]
    {
        Windows11, Windows10, WindowsServer2025, WindowsServer2022, WindowsServer2019,
        WindowsXp, Windows2000, WindowsNt4, Windows9x, MsDos,
        Ubuntu, RedHat, Debian, OtherLinux, Other,
    };

    /// <summary>
    /// Finds a profile by its identifier.
    /// </summary>
    /// <param name="id">The identifier, for example "ubuntu". Case is ignored.</param>
    /// <returns>The profile, or null when no profile has the identifier.</returns>
    public static GuestOsProfile? Find(string id) =>
        All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Makes a Windows profile.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="name">The display name.</param>
    /// <param name="server">True for Windows Server.</param>
    /// <param name="memoryMB">The recommended memory in megabytes.</param>
    /// <param name="windows11">True when Setup checks for the Windows 11 hardware.</param>
    /// <returns>The profile.</returns>
    private static GuestOsProfile Windows(string id, string name, bool server, int memoryMB, bool windows11) => new()
    {
        Id = id,
        DisplayName = name,
        Family = GuestOsFamily.Windows,
        IsServer = server,
        SupportsEasyInstall = true,
        NeedsWindows11Hardware = windows11,
        MemoryMB = memoryMB,
        Processors = 2,
        DiskGB = 64,
        SecureBoot = SecureBootTemplate.MicrosoftWindows,
        Editions = server ? ServerEditions : ClientEditions,
    };

    /// <summary>
    /// Makes a profile for an operating system that is older than Windows Vista.
    /// All of them use generation 1, one processor, static memory, an IDE boot disk and a legacy network adapter.
    /// Easy Install is not available, because their Setup does not read autounattend.xml.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="name">The display name. It is also the first virtual machine name, so it must not have \ / : * ? " &lt; &gt; |.</param>
    /// <param name="family">The group.</param>
    /// <param name="memoryMB">The recommended static memory in megabytes.</param>
    /// <param name="diskGB">The recommended disk size in gigabytes.</param>
    /// <param name="cpuCompatibility">True when the guest needs the processor compatibility for older operating systems.</param>
    /// <returns>The profile.</returns>
    private static GuestOsProfile Legacy(string id, string name, GuestOsFamily family, int memoryMB, int diskGB, bool cpuCompatibility) => new()
    {
        Id = id,
        DisplayName = name,
        Family = family,
        MemoryMB = memoryMB,
        Processors = 1,
        DiskGB = diskGB,
        Generation = 1,
        SecureBoot = SecureBootTemplate.Off,
        NeedsProcessorCompatibility = cpuCompatibility,
        NeedsLegacyNetworkAdapter = true,
    };
}
