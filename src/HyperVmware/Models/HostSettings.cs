using System.Net;
using System.Net.Sockets;
using HyperVmware.Services;

namespace HyperVmware.Models;

/// <summary>
/// Tells how the hosts prove their identity for a live migration.
/// The values are the same as Msvm_VirtualSystemMigrationServiceSettingData.AuthenticationType.
/// </summary>
public enum MigrationAuthentication
{
    /// <summary>
    /// CredSSP. Easy to set up, but the user must start the move from a session on the source host.
    /// </summary>
    CredSsp = 0,

    /// <summary>
    /// Kerberos. The user can start the move from a different computer, but each host needs constrained delegation in Active Directory.
    /// </summary>
    Kerberos = 1,
}

/// <summary>
/// Tells how Hyper-V sends the memory of a virtual machine during a live migration.
/// </summary>
public enum MigrationPerformance
{
    /// <summary>Copy the memory directly over TCP/IP.</summary>
    TcpIp = 0,

    /// <summary>Compress the memory before it goes over TCP/IP. This is the Hyper-V default.</summary>
    Compression = 1,

    /// <summary>Copy the memory over SMB, which can use SMB Direct and SMB Multichannel.</summary>
    Smb = 2,
}

/// <summary>
/// One network that live migrations can use, as a subnet, for example 10.0.10.0/24.
/// </summary>
/// <param name="Subnet">The subnet number, for example "10.0.10.0" or "fd00::".</param>
/// <param name="PrefixLength">The prefix length, from 0 to 32 for IPv4 and from 0 to 128 for IPv6.</param>
public sealed record MigrationNetwork(string Subnet, int PrefixLength)
{
    /// <summary>
    /// Reads a network from text: an address with a prefix length ("10.0.10.0/24"), or one address without a prefix length.
    /// One address gets the full prefix length (/32 for IPv4, /128 for IPv6). The subnet number keeps only the network part.
    /// </summary>
    /// <param name="text">The text that the user typed.</param>
    /// <param name="network">The network, or null when the text is not correct.</param>
    /// <returns>True when the text is a correct network.</returns>
    public static bool TryParse(string? text, out MigrationNetwork? network)
    {
        network = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string value = text.Trim();
        int slash = value.IndexOf('/');
        string addressText = slash < 0 ? value : value[..slash];
        if (!IPAddress.TryParse(addressText, out IPAddress? address)
            || address.AddressFamily is not (AddressFamily.InterNetwork or AddressFamily.InterNetworkV6))
        {
            return false;
        }

        int maximum = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        int prefix = maximum;
        if (slash >= 0 && (!int.TryParse(value[(slash + 1)..], out prefix) || prefix < 0 || prefix > maximum))
        {
            return false;
        }

        network = new MigrationNetwork(Mask(address, prefix).ToString(), prefix);
        return true;
    }

    /// <summary>
    /// Gives the network as text, for example "10.0.10.0/24".
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => $"{Subnet}/{PrefixLength}";

    /// <summary>
    /// Clears the host part of an address, so that only the network part stays.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="prefix">The prefix length.</param>
    /// <returns>The subnet number.</returns>
    private static IPAddress Mask(IPAddress address, int prefix)
    {
        byte[] bytes = address.GetAddressBytes();
        for (int i = 0; i < bytes.Length; i++)
        {
            int keep = Math.Clamp(prefix - (i * 8), 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - keep));
        }

        return new IPAddress(bytes);
    }
}

/// <summary>
/// The live migration settings of a host, as the Live Migrations page of Hyper-V Settings shows them.
/// </summary>
/// <param name="Enabled">True when the host sends and receives live migrations.</param>
/// <param name="Authentication">How the hosts prove their identity.</param>
/// <param name="MaximumMigrations">How many live migrations can run at the same time.</param>
/// <param name="UseAnyNetwork">True to use any available network. False to use only <paramref name="Networks"/>.</param>
/// <param name="Networks">The networks for live migration, in order of priority. Used only when <paramref name="UseAnyNetwork"/> is false.</param>
/// <param name="Performance">How Hyper-V sends the memory.</param>
public sealed record LiveMigrationSettings(
    bool Enabled,
    MigrationAuthentication Authentication,
    int MaximumMigrations,
    bool UseAnyNetwork,
    IReadOnlyList<MigrationNetwork> Networks,
    MigrationPerformance Performance)
{
    /// <summary>The settings of a new Hyper-V host: live migration off, CredSSP, 2 migrations, any network, compression.</summary>
    public static LiveMigrationSettings Default { get; } =
        new(false, MigrationAuthentication.CredSsp, 2, true, Array.Empty<MigrationNetwork>(), MigrationPerformance.Compression);

    /// <summary>
    /// Compares the values, and the networks item by item. The default record compare uses the list reference only.
    /// </summary>
    /// <param name="other">The other settings.</param>
    /// <returns>True when all the values are the same.</returns>
    public bool Equals(LiveMigrationSettings? other) =>
        other is not null
        && Enabled == other.Enabled
        && Authentication == other.Authentication
        && MaximumMigrations == other.MaximumMigrations
        && UseAnyNetwork == other.UseAnyNetwork
        && Performance == other.Performance
        && Networks.SequenceEqual(other.Networks);

    /// <summary>
    /// Gives a hash code that agrees with <see cref="Equals(LiveMigrationSettings?)"/>.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(Enabled, Authentication, MaximumMigrations, UseAnyNetwork, Performance, Networks.Count);
}

/// <summary>
/// The host settings of Hyper-V that this application can change, as the Server part of Hyper-V Settings shows them.
/// </summary>
/// <param name="VirtualHardDiskPath">The default folder for new virtual hard disks.</param>
/// <param name="VirtualMachinePath">The default folder for the configuration files of new virtual machines.</param>
/// <param name="NumaSpanningEnabled">True when virtual machines can use memory of more than one NUMA node.</param>
/// <param name="EnhancedSessionModeEnabled">True when the consoles can use enhanced session mode.</param>
/// <param name="LiveMigration">The live migration settings.</param>
/// <param name="MaximumStorageMigrations">How many storage migrations can run at the same time.</param>
public sealed record HostHyperVSettings(
    string VirtualHardDiskPath,
    string VirtualMachinePath,
    bool NumaSpanningEnabled,
    bool EnhancedSessionModeEnabled,
    LiveMigrationSettings LiveMigration,
    int MaximumStorageMigrations);

/// <summary>
/// The groups of host settings that changed. The service writes only the groups that changed.
/// </summary>
[Flags]
public enum HostSettingsChange
{
    /// <summary>No change.</summary>
    None = 0,

    /// <summary>
    /// A value of the management service changed: a default folder, NUMA spanning or enhanced session mode
    /// (Msvm_VirtualSystemManagementServiceSettingData).
    /// </summary>
    ManagementService = 1,

    /// <summary>
    /// A value of the migration service changed: on or off, authentication, counts or performance
    /// (Msvm_VirtualSystemMigrationServiceSettingData).
    /// </summary>
    MigrationService = 2,

    /// <summary>The list of live migration networks, or "use any network", changed (Msvm_VirtualSystemMigrationNetworkSettingData).</summary>
    MigrationNetworks = 4,

    /// <summary>NUMA spanning changed. The Virtual Machine Management service must restart before the change has an effect.</summary>
    NumaSpanning = 8,
}

/// <summary>
/// The rules of the host settings: the limits, the checks, the compare and the summary texts.
/// The class does not use WPF or WMI, so that the unit tests can run on each operating system.
/// </summary>
public static class HostSettingsRules
{
    /// <summary>The lowest number of simultaneous migrations.</summary>
    public const int MinimumSimultaneous = 1;

    /// <summary>The highest number of simultaneous migrations that the dialog accepts.</summary>
    public const int MaximumSimultaneous = 512;

    /// <summary>
    /// Checks all the settings.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The problems for the user. An empty list when the settings are correct.</returns>
    public static IReadOnlyList<string> Validate(HostHyperVSettings settings)
    {
        var problems = new List<string>();
        AddIfProblem(problems, CheckFolder(settings.VirtualHardDiskPath, "folder for virtual hard disks"));
        AddIfProblem(problems, CheckFolder(settings.VirtualMachinePath, "folder for virtual machines"));
        AddIfProblem(problems, CheckSimultaneous(settings.MaximumStorageMigrations, "storage migrations"));
        problems.AddRange(ValidateLiveMigration(settings.LiveMigration));
        return problems;
    }

    /// <summary>
    /// Checks the live migration settings.
    /// </summary>
    /// <param name="settings">The live migration settings.</param>
    /// <returns>The problems for the user. An empty list when the settings are correct.</returns>
    public static IReadOnlyList<string> ValidateLiveMigration(LiveMigrationSettings settings)
    {
        var problems = new List<string>();
        AddIfProblem(problems, CheckSimultaneous(settings.MaximumMigrations, "live migrations"));
        if (settings.UseAnyNetwork)
        {
            return problems;
        }

        if (settings.Enabled && settings.Networks.Count == 0)
        {
            problems.Add("Add at least one network for live migration, or select \"Use any available network for live migration\".");
        }

        var seen = new HashSet<MigrationNetwork>();
        foreach (MigrationNetwork network in settings.Networks)
        {
            if (!MigrationNetwork.TryParse(network.ToString(), out MigrationNetwork? parsed) || parsed != network)
            {
                problems.Add($"The network {network} is not correct. Type a subnet, for example 10.0.10.0/24.");
            }
            else if (!seen.Add(network))
            {
                problems.Add($"The network {network} is in the list two times.");
            }
        }

        return problems;
    }

    /// <summary>
    /// Checks a default folder.
    /// </summary>
    /// <param name="path">The folder.</param>
    /// <param name="what">The name of the folder for the message.</param>
    /// <returns>The problem, or null when the folder is correct.</returns>
    public static string? CheckFolder(string? path, string what)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return $"Type the {what}.";
        }

        return HostPaths.IsFull(path) ? null : $"The {what} must be a full path on the host, for example D:\\Hyper-V.";
    }

    /// <summary>
    /// Checks a number of simultaneous migrations.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="what">The kind of migration for the message, for example "live migrations".</param>
    /// <returns>The problem, or null when the number is correct.</returns>
    public static string? CheckSimultaneous(int value, string what) =>
        value is < MinimumSimultaneous or > MaximumSimultaneous
            ? $"The number of simultaneous {what} must be from {MinimumSimultaneous} to {MaximumSimultaneous}."
            : null;

    /// <summary>
    /// Compares two settings and gives the groups that changed. Paths are compared without trailing separators and without case.
    /// </summary>
    /// <param name="original">The settings that the host has now.</param>
    /// <param name="updated">The settings that the user wants.</param>
    /// <returns>The groups that changed.</returns>
    public static HostSettingsChange Compare(HostHyperVSettings original, HostHyperVSettings updated)
    {
        HostSettingsChange change = HostSettingsChange.None;
        if (!SamePath(original.VirtualHardDiskPath, updated.VirtualHardDiskPath)
            || !SamePath(original.VirtualMachinePath, updated.VirtualMachinePath)
            || original.EnhancedSessionModeEnabled != updated.EnhancedSessionModeEnabled)
        {
            change |= HostSettingsChange.ManagementService;
        }

        if (original.NumaSpanningEnabled != updated.NumaSpanningEnabled)
        {
            change |= HostSettingsChange.ManagementService | HostSettingsChange.NumaSpanning;
        }

        LiveMigrationSettings a = original.LiveMigration;
        LiveMigrationSettings b = updated.LiveMigration;
        if (a.Enabled != b.Enabled
            || a.Authentication != b.Authentication
            || a.MaximumMigrations != b.MaximumMigrations
            || a.Performance != b.Performance
            || original.MaximumStorageMigrations != updated.MaximumStorageMigrations)
        {
            change |= HostSettingsChange.MigrationService;
        }

        if (a.UseAnyNetwork != b.UseAnyNetwork || (!b.UseAnyNetwork && !a.Networks.SequenceEqual(b.Networks)))
        {
            change |= HostSettingsChange.MigrationNetworks;
        }

        return change;
    }

    /// <summary>
    /// Gives the networks to add and the networks to remove, so that the host gets the list of <paramref name="updated"/>.
    /// Networks that stay are not touched.
    /// </summary>
    /// <param name="original">The networks that the host has now.</param>
    /// <param name="updated">The networks that the user wants.</param>
    /// <returns>The networks to add, in the order of <paramref name="updated"/>, and the networks to remove.</returns>
    public static (IReadOnlyList<MigrationNetwork> Add, IReadOnlyList<MigrationNetwork> Remove) PlanNetworks(
        IReadOnlyList<MigrationNetwork> original, IReadOnlyList<MigrationNetwork> updated)
    {
        var keep = new HashSet<MigrationNetwork>(updated);
        var have = new HashSet<MigrationNetwork>(original);
        return (updated.Where(n => !have.Contains(n)).Distinct().ToList(), original.Where(n => !keep.Contains(n)).ToList());
    }

    /// <summary>
    /// Gives the settings with live migration on. When the host has no networks for live migration,
    /// "use any available network" goes on too, so that the settings are correct.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The settings with live migration on.</returns>
    public static HostHyperVSettings WithLiveMigrationEnabled(HostHyperVSettings settings)
    {
        LiveMigrationSettings live = settings.LiveMigration;
        return settings with
        {
            LiveMigration = live with { Enabled = true, UseAnyNetwork = live.UseAnyNetwork || live.Networks.Count == 0 },
        };
    }

    /// <summary>
    /// Gives the short text for the Live Migrations item of the settings list, for example "On, 2 at a time".
    /// </summary>
    /// <param name="settings">The live migration settings.</param>
    /// <returns>The text.</returns>
    public static string LiveMigrationSummary(LiveMigrationSettings settings) =>
        settings.Enabled ? $"On, {settings.MaximumMigrations} at a time" : "Off";

    /// <summary>
    /// Gives the text that tells the user what happens after a change, or null when nothing more is necessary.
    /// </summary>
    /// <param name="change">The groups that changed.</param>
    /// <returns>The text, or null.</returns>
    public static string? AfterApplyText(HostSettingsChange change) =>
        change.HasFlag(HostSettingsChange.NumaSpanning)
            ? "Restart the Hyper-V Virtual Machine Management service on the host to use the new NUMA spanning setting."
            : null;

    /// <summary>
    /// Gives a sentence that tells which hosts have live migration off, for example "Live migration is off on HV02.".
    /// </summary>
    /// <param name="hosts">The display names of the hosts.</param>
    /// <returns>The sentence, or an empty string when the list is empty.</returns>
    public static string LiveMigrationOffText(IReadOnlyList<string> hosts) => hosts.Count switch
    {
        0 => string.Empty,
        1 => $"Live migration is off on {hosts[0]}. A move to a different host needs live migration on both hosts.",
        _ => $"Live migration is off on {string.Join(" and ", hosts)}. A move to a different host needs live migration on both hosts.",
    };

    /// <summary>
    /// Adds a problem to the list when it is not null.
    /// </summary>
    /// <param name="problems">The list.</param>
    /// <param name="problem">The problem, or null.</param>
    private static void AddIfProblem(List<string> problems, string? problem)
    {
        if (problem is not null)
        {
            problems.Add(problem);
        }
    }

    /// <summary>
    /// Compares two host paths without trailing separators and without case.
    /// </summary>
    /// <param name="a">The first path.</param>
    /// <param name="b">The second path.</param>
    /// <returns>True when the paths are the same folder.</returns>
    private static bool SamePath(string a, string b) =>
        string.Equals(HostPaths.Trim(a), HostPaths.Trim(b), StringComparison.OrdinalIgnoreCase);
}
