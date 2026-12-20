using System.Text.RegularExpressions;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.GuestOs;

/// <summary>
/// The result of the operating system detection on an installer disc.
/// </summary>
/// <param name="Profile">The profile of the operating system that the disc installs.</param>
/// <param name="VersionText">The name and the version to show, for example "Ubuntu-Server 24.04.1 LTS amd64".</param>
/// <param name="Editions">
/// The editions to show. For a Windows disc with a readable image list, these are the images on the disc.
/// Otherwise they are <see cref="GuestOsProfile.Editions"/>.
/// </param>
public sealed record GuestOsDetection(GuestOsProfile Profile, string VersionText, IReadOnlyList<WindowsEdition> Editions);

/// <summary>
/// Finds the guest operating system on an installer disc, as the VMware New Virtual Machine wizard does.
/// The detection uses the volume label, the folders in the root and, for Windows, the image list in install.wim.
/// </summary>
public static class GuestOsDetector
{
    /// <summary>The volume label prefixes of Windows Server discs (retail, volume license and evaluation).</summary>
    private static readonly Regex ServerLabel = new(@"^(SSS_|SERVER|.*_SERVER)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The volume label of a Red Hat family disc, for example "Rocky-9-4-x86_64-dvd".</summary>
    private static readonly Regex RedHatLabel = new(
        @"^(RHEL|Rocky|AlmaLinux|Fedora|CentOS|OL)-",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A live disc of Fedora. The live installer does not read Kickstart files.</summary>
    private static readonly Regex LiveLabel = new(@"-Live-|-WS-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Finds the guest operating system of a disc.
    /// </summary>
    /// <param name="volume">The data that <see cref="IsoInspector"/> read from the disc.</param>
    /// <returns>The detection. The profile is <see cref="GuestOsCatalog.Other"/> when the disc is not known.</returns>
    public static GuestOsDetection Detect(IsoVolumeInfo volume)
    {
        string label = volume.Label.Trim();

        if (volume.WindowsImages.Count > 0 || (volume.HasRootEntry("sources") && volume.HasRootEntry("bootmgr")))
        {
            return DetectWindows(volume, label);
        }

        if (DetectLegacyWindows(volume) is { } legacy)
        {
            return Simple(legacy, label);
        }

        if (label.StartsWith("Ubuntu", StringComparison.OrdinalIgnoreCase) || volume.HasRootEntry("casper"))
        {
            return Simple(GuestOsCatalog.Ubuntu, label);
        }

        if (RedHatLabel.IsMatch(label) || volume.HasRootEntry(".treeinfo"))
        {
            // A live disc has no Kickstart support. The user installs it by hand.
            return LiveLabel.IsMatch(label)
                ? Simple(GuestOsCatalog.OtherLinux, label)
                : Simple(GuestOsCatalog.RedHat, label);
        }

        if (label.StartsWith("Debian", StringComparison.OrdinalIgnoreCase))
        {
            return Simple(GuestOsCatalog.Debian, label);
        }

        // A Windows disc of Microsoft has an ISO 9660 part with only a README file. The label stays.
        if (label.StartsWith("CCCOMA_", StringComparison.OrdinalIgnoreCase)
            || label.StartsWith("CPBA_", StringComparison.OrdinalIgnoreCase)
            || label.StartsWith("CENA_", StringComparison.OrdinalIgnoreCase)
            || label.StartsWith("CCSA_", StringComparison.OrdinalIgnoreCase)
            || ServerLabel.IsMatch(label))
        {
            return DetectWindows(volume, label);
        }

        if (volume.HasRootEntry("isolinux") || volume.HasRootEntry("live") || volume.HasRootEntry("boot"))
        {
            return Simple(GuestOsCatalog.OtherLinux, label);
        }

        return Simple(GuestOsCatalog.Other, label);
    }

    /// <summary>
    /// Finds the Windows version. The image names in install.wim give the exact version.
    /// When there is no image list, the volume label tells only client or server.
    /// </summary>
    /// <param name="volume">The disc data.</param>
    /// <param name="label">The volume label.</param>
    /// <returns>The detection.</returns>
    private static GuestOsDetection DetectWindows(IsoVolumeInfo volume, string label)
    {
        IReadOnlyList<WimImage> images = volume.WindowsImages;
        string names = string.Join("\n", images.Select(i => i.Name));

        GuestOsProfile profile =
            names.Contains("Windows Server 2025", StringComparison.OrdinalIgnoreCase) ? GuestOsCatalog.WindowsServer2025
            : names.Contains("Windows Server 2022", StringComparison.OrdinalIgnoreCase) ? GuestOsCatalog.WindowsServer2022
            : names.Contains("Windows Server 2019", StringComparison.OrdinalIgnoreCase) ? GuestOsCatalog.WindowsServer2019
            : names.Contains("Windows 11", StringComparison.OrdinalIgnoreCase) ? GuestOsCatalog.Windows11
            : names.Contains("Windows 10", StringComparison.OrdinalIgnoreCase) ? GuestOsCatalog.Windows10
            : ServerLabel.IsMatch(label) || names.Contains("Server", StringComparison.OrdinalIgnoreCase) ? GuestOsCatalog.WindowsServer2025
            : GuestOsCatalog.Windows11;

        IReadOnlyList<WindowsEdition> editions = images.Count == 0
            ? profile.Editions
            : images.Select(i => new WindowsEdition(i.DisplayLabel, i.Index, null)).ToList();

        string version = images.Count > 0 ? images[0].Name : label;
        return new GuestOsDetection(profile, version, editions);
    }

    /// <summary>
    /// Finds a Windows version that is older than Windows Vista from the files in the root of the disc.
    /// Windows 95, 98 and Me keep Setup in WIN95, WIN98 or WIN9X. Windows NT 4.0, 2000, XP and Server 2003 keep it in I386.
    /// Windows 2000 discs have CDROM_NT.5, and Windows XP and Server 2003 discs have WIN51.
    /// </summary>
    /// <param name="volume">The disc data.</param>
    /// <returns>The profile, or null when the disc is not an old Windows installer.</returns>
    private static GuestOsProfile? DetectLegacyWindows(IsoVolumeInfo volume)
    {
        if (volume.HasRootEntry("WIN95") || volume.HasRootEntry("WIN98") || volume.HasRootEntry("WIN9X"))
        {
            return GuestOsCatalog.Windows9x;
        }

        if (!volume.HasRootEntry("I386"))
        {
            return null;
        }

        return volume.HasRootEntry("WIN51") ? GuestOsCatalog.WindowsXp
            : volume.HasRootEntry("CDROM_NT.5") || volume.HasRootEntry("CDROM_IP.5") ? GuestOsCatalog.Windows2000
            : GuestOsCatalog.WindowsNt4;
    }

    /// <summary>
    /// Makes a detection with the editions of the profile.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="label">The volume label, used as the version text.</param>
    /// <returns>The detection.</returns>
    private static GuestOsDetection Simple(GuestOsProfile profile, string label) =>
        new(profile, label.Length > 0 ? label : profile.DisplayName, profile.Editions);
}
