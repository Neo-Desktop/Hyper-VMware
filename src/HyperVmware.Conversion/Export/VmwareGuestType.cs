using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// A guest operating system type of VMware. VMware selects default devices and VMware Tools from it.
/// Hyper-V does not keep the guest operating system of a virtual machine, so the user selects the type for an export.
/// </summary>
/// <remarks>
/// The identifiers and their first vSphere versions are from the vSphere API (VirtualMachineGuestOsIdentifier).
/// The CIM numbers are from CIM_OperatingSystem.OSType. CIM has no number for some new versions; they use the nearest older version.
/// </remarks>
/// <param name="Id">The VMware identifier (vmw:osType), for example "windows9_64Guest".</param>
/// <param name="DisplayName">The name for the list, for example "Windows 10 (64-bit)".</param>
/// <param name="CimId">The CIM operating system number (ovf:id).</param>
/// <param name="Family">The group of the operating system.</param>
/// <param name="Aliases">The texts in a virtual machine name that suggest this type, in lowercase and without spaces.</param>
public sealed record VmwareGuestType(string Id, string DisplayName, int CimId, GuestOsFamily Family, params string[] Aliases)
{
    /// <summary>
    /// The virtual hardware version. 14 is for ESXi 6.7 and Workstation 14 and later.
    /// A newer guest type needs the version of the first product that knows the type.
    /// </summary>
    public int HardwareVersion { get; init; } = 14;

    /// <summary>
    /// The VMware network adapter that the guest has a driver for: "E1000e" for current guests, "E1000" for Windows Vista to 7,
    /// and "PCNet32" for older guests.
    /// </summary>
    public string NetworkAdapter { get; init; } = "E1000e";

    /// <summary>The type for a guest that is not in the list.</summary>
    public static VmwareGuestType Other64 { get; } = new("otherGuest64", "Other (64-bit)", 102, GuestOsFamily.Other);

    /// <summary>The type for a Windows guest when the version is not known.</summary>
    private static readonly VmwareGuestType Windows10 = new("windows9_64Guest", "Windows 10 (64-bit)", 120, GuestOsFamily.Windows, "windows10", "win10");

    /// <summary>The type for a Linux guest when the distribution is not known.</summary>
    private static readonly VmwareGuestType Linux = new("otherLinux64Guest", "Other Linux (64-bit)", 101, GuestOsFamily.OtherLinux, "linux");

    /// <summary>All types, in the order of the list.</summary>
    public static IReadOnlyList<VmwareGuestType> All { get; } = new[]
    {
        new("windows11_64Guest", "Windows 11", 120, GuestOsFamily.Windows, "windows11", "win11") { HardwareVersion = 20 },
        Windows10,
        new("windows8_64Guest", "Windows 8 or 8.1 (64-bit)", 114, GuestOsFamily.Windows, "windows8", "win8"),
        new("windows7_64Guest", "Windows 7 (64-bit)", 105, GuestOsFamily.Windows, "windows7", "win7") { NetworkAdapter = "E1000" },
        new("windows2022srvNext_64Guest", "Windows Server 2025", 116, GuestOsFamily.Windows, "server2025", "ws2025", "win2025") { HardwareVersion = 20 },
        new("windows2019srvNext_64Guest", "Windows Server 2022", 116, GuestOsFamily.Windows, "server2022", "ws2022", "win2022") { HardwareVersion = 18 },
        new("windows2019srv_64Guest", "Windows Server 2019", 116, GuestOsFamily.Windows, "server2019", "ws2019", "win2019"),
        new("windows9Server64Guest", "Windows Server 2016", 116, GuestOsFamily.Windows, "server2016", "ws2016", "win2016"),
        new("windows8Server64Guest", "Windows Server 2012 or 2012 R2", 112, GuestOsFamily.Windows, "server2012", "ws2012", "win2012"),
        new("windows7Server64Guest", "Windows Server 2008 R2", 103, GuestOsFamily.Windows, "server2008r2", "ws2008r2", "win2008r2") { NetworkAdapter = "E1000" },
        new("winLonghorn64Guest", "Windows Server 2008 (64-bit)", 77, GuestOsFamily.Windows, "server2008", "ws2008", "win2008") { NetworkAdapter = "E1000" },
        new("ubuntu64Guest", "Ubuntu (64-bit)", 94, GuestOsFamily.Ubuntu, "ubuntu"),
        new("debian10_64Guest", "Debian (64-bit)", 96, GuestOsFamily.Debian, "debian"),
        new("rhel8_64Guest", "Red Hat family: RHEL, Rocky, AlmaLinux, Fedora (64-bit)", 80, GuestOsFamily.RedHat, "rhel", "redhat", "rocky", "alma", "fedora", "centos"),
        Linux,
        new("windows9Guest", "Windows 10 (32-bit)", 119, GuestOsFamily.Windows),
        new("windows7Guest", "Windows 7 (32-bit)", 105, GuestOsFamily.Windows) { NetworkAdapter = "E1000" },
        new("winVistaGuest", "Windows Vista (32-bit)", 73, GuestOsFamily.Windows, "vista") { NetworkAdapter = "E1000" },
        new("winNetStandardGuest", "Windows Server 2003 (32-bit)", 69, GuestOsFamily.Windows, "server2003", "ws2003", "win2003") { NetworkAdapter = "PCNet32" },
        new("winXPProGuest", "Windows XP (32-bit)", 67, GuestOsFamily.Windows, "windowsxp", "winxp") { NetworkAdapter = "PCNet32" },
        new("win2000ProGuest", "Windows 2000", 58, GuestOsFamily.Windows, "windows2000", "win2000", "win2k") { NetworkAdapter = "PCNet32" },
        new("winNTGuest", "Windows NT 4.0", 18, GuestOsFamily.Windows, "windowsnt", "winnt", "nt4") { NetworkAdapter = "PCNet32" },
        new("winMeGuest", "Windows Me", 63, GuestOsFamily.Windows, "windowsme", "winme") { NetworkAdapter = "PCNet32" },
        new("win98Guest", "Windows 98", 17, GuestOsFamily.Windows, "windows98", "win98") { NetworkAdapter = "PCNet32" },
        new("win95Guest", "Windows 95", 16, GuestOsFamily.Windows, "windows95", "win95") { NetworkAdapter = "PCNet32" },
        new("dosGuest", "MS-DOS", 14, GuestOsFamily.Other, "dos") { NetworkAdapter = "PCNet32" },
        new("otherGuest", "Other (32-bit)", 1, GuestOsFamily.Other) { NetworkAdapter = "PCNet32" },
        Other64,
    };

    /// <summary>
    /// Suggests the type for a virtual machine from its name. When the name does not tell the system, the Secure Boot group decides.
    /// </summary>
    /// <param name="name">The name of the virtual machine, for example "Web Server 2022".</param>
    /// <param name="family">The group that the Secure Boot template tells. <see cref="GuestOsFamily.Other"/> when it is not known.</param>
    /// <returns>The type.</returns>
    public static VmwareGuestType Suggest(string name, GuestOsFamily family)
    {
        string text = new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        return All.FirstOrDefault(g => g.Aliases.Any(a => text.Contains(a, StringComparison.Ordinal)))
            ?? (family == GuestOsFamily.Windows ? Windows10 : Vmware.VmwareGuestOs.IsLinux(family) ? Linux : Other64);
    }
}
