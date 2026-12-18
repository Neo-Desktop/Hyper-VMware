using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.Conversion.Vmware;

/// <summary>
/// Finds the group of a VMware guest operating system identifier, for example "windows2019srv-64" (VMX)
/// or "windows2019srv_64Guest" (OVF vmw:osType).
/// </summary>
public static class VmwareGuestOs
{
    /// <summary>The parts of identifiers of the Red Hat group.</summary>
    private static readonly string[] RedHatNames = { "rhel", "centos", "fedora", "rocky", "alma", "oracle" };

    /// <summary>The parts of identifiers of other Linux distributions.</summary>
    private static readonly string[] LinuxNames =
    {
        "linux", "sles", "suse", "photon", "coreos", "amazon", "asianux", "mandr", "turbo", "nld", "sjds", "miracle", "pardus", "vmkernel",
    };

    /// <summary>
    /// Gives the group of a guest operating system.
    /// </summary>
    /// <param name="id">The VMware identifier or an operating system description. Can be empty.</param>
    /// <returns>The group. <see cref="GuestOsFamily.Other"/> when the identifier is not known.</returns>
    public static GuestOsFamily Family(string? id)
    {
        string value = (id ?? string.Empty).Trim().ToLowerInvariant();
        if (value.Length == 0)
        {
            return GuestOsFamily.Other;
        }

        if (value.StartsWith("win", StringComparison.Ordinal) || value.Contains("windows", StringComparison.Ordinal))
        {
            return GuestOsFamily.Windows;
        }

        if (value.Contains("ubuntu", StringComparison.Ordinal))
        {
            return GuestOsFamily.Ubuntu;
        }

        if (value.Contains("debian", StringComparison.Ordinal))
        {
            return GuestOsFamily.Debian;
        }

        if (RedHatNames.Any(n => value.Contains(n, StringComparison.Ordinal)))
        {
            return GuestOsFamily.RedHat;
        }

        return LinuxNames.Any(n => value.Contains(n, StringComparison.Ordinal)) ? GuestOsFamily.OtherLinux : GuestOsFamily.Other;
    }

    /// <summary>
    /// Tells if a group is a Linux group.
    /// </summary>
    /// <param name="family">The group.</param>
    /// <returns>True for Ubuntu, Red Hat, Debian and other Linux.</returns>
    public static bool IsLinux(GuestOsFamily family) =>
        family is GuestOsFamily.Ubuntu or GuestOsFamily.RedHat or GuestOsFamily.Debian or GuestOsFamily.OtherLinux;
}
