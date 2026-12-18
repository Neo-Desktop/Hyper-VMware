using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.HostSettings;

/// <summary>
/// Reads and changes the host settings of Hyper-V through WMI (namespace root\virtualization\v2), as Set-VMHost,
/// Enable-VMMigration, Add-VMMigrationNetwork and Remove-VMMigrationNetwork do. All the work runs on a background thread.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Default folders, NUMA spanning and enhanced session mode: Msvm_VirtualSystemManagementServiceSettingData,
/// changed with Msvm_VirtualSystemManagementService.ModifyServiceSettings.</item>
/// <item>Live and storage migration values: Msvm_VirtualSystemMigrationServiceSettingData,
/// changed with Msvm_VirtualSystemMigrationService.ModifyServiceSettings.</item>
/// <item>Networks: Msvm_VirtualSystemMigrationNetworkSettingData, changed with AddNetworkSettings and RemoveNetworkSettings.
/// "Use any available network" is a network with prefix length 0 (0.0.0.0/0 and ::/0), which agrees with all addresses.</item>
/// </list>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiHostSettingsService : HostSettingsServiceBase
{
    /// <summary>The class of the management service.</summary>
    private const string ManagementServiceClass = "Msvm_VirtualSystemManagementService";

    /// <summary>The class of the management service settings.</summary>
    private const string ManagementSettingsClass = "Msvm_VirtualSystemManagementServiceSettingData";

    /// <summary>The class of the migration service.</summary>
    private const string MigrationServiceClass = "Msvm_VirtualSystemMigrationService";

    /// <summary>The class of the migration service settings.</summary>
    private const string MigrationSettingsClass = "Msvm_VirtualSystemMigrationServiceSettingData";

    /// <summary>The class of one migration network.</summary>
    private const string NetworkClass = "Msvm_VirtualSystemMigrationNetworkSettingData";

    /// <summary>The tag of the networks that a user set. Networks of a cluster have different tags, and this service does not change them.</summary>
    private const string UserManagedTag = "Microsoft:UserManaged";

    /// <summary>The tag of the networks that mean "use any available network".</summary>
    private const string AllNetworksTag = "Microsoft:UserManagedAllNetworks";

    /// <summary>The networks that agree with all IPv4 and IPv6 addresses.</summary>
    private static readonly MigrationNetwork[] AnyNetworks = { new("0.0.0.0", 0), new("::", 0) };

    private readonly WmiHostSession _session;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiHostSettingsService(HostConnection connection)
        : base(connection)
    {
        _session = new WmiHostSession(connection);
    }

    /// <inheritdoc />
    protected override Task<HostHyperVSettings> ReadCoreAsync(CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            using ManagementObject management = GetFirst(ManagementSettingsClass);
            using ManagementObject? migration = FindFirst(MigrationSettingsClass);
            List<(MigrationNetwork Network, uint Metric, bool All)> networks = ReadNetworks();

            bool compression = ReadBool(migration, "EnableCompression", true);
            bool smb = ReadBool(migration, "EnableSmbTransport", false);
            var live = new LiveMigrationSettings(
                Enabled: ReadBool(migration, "EnableVirtualSystemMigration", false),
                Authentication: ReadUInt(migration, "AuthenticationType", 0) == 1 ? MigrationAuthentication.Kerberos : MigrationAuthentication.CredSsp,
                MaximumMigrations: (int)ReadUInt(migration, "MaximumActiveVirtualSystemMigration", 2),
                UseAnyNetwork: networks.Any(n => n.All),
                Networks: networks.Where(n => !n.All).OrderBy(n => n.Metric).Select(n => n.Network).ToList(),
                Performance: smb ? MigrationPerformance.Smb : compression ? MigrationPerformance.Compression : MigrationPerformance.TcpIp);

            return new HostHyperVSettings(
                VirtualHardDiskPath: management["DefaultVirtualHardDiskPath"] as string ?? string.Empty,
                VirtualMachinePath: management["DefaultExternalDataRoot"] as string ?? string.Empty,
                NumaSpanningEnabled: ReadBool(management, "NumaSpanningEnabled", true),
                EnhancedSessionModeEnabled: ReadBool(management, "EnhancedSessionModeEnabled", false),
                LiveMigration: live,
                MaximumStorageMigrations: (int)ReadUInt(migration, "MaximumActiveStorageMigration", 2));
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task WriteManagementCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            string diskFolder = HostPaths.Trim(updated.VirtualHardDiskPath);
            string vmFolder = HostPaths.Trim(updated.VirtualMachinePath);
            _session.EnsureHostFolder(diskFolder);
            _session.EnsureHostFolder(vmFolder);

            using ManagementObject settings = GetFirst(ManagementSettingsClass);
            settings["DefaultVirtualHardDiskPath"] = diskFolder;
            settings["DefaultExternalDataRoot"] = vmFolder;
            WmiHostSession.SetIfPresent(settings, "NumaSpanningEnabled", updated.NumaSpanningEnabled);
            WmiHostSession.SetIfPresent(settings, "EnhancedSessionModeEnabled", updated.EnhancedSessionModeEnabled);

            using ManagementObject service = _session.GetSingleton(ManagementServiceClass);
            Run(service, "ModifyServiceSettings", "SettingData", settings.GetText(TextFormat.WmiDtd20), "Changing the Hyper-V settings", cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task WriteMigrationCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            LiveMigrationSettings live = updated.LiveMigration;
            using ManagementObject settings = GetFirst(MigrationSettingsClass);
            settings["EnableVirtualSystemMigration"] = live.Enabled;
            settings["AuthenticationType"] = (uint)live.Authentication;
            settings["MaximumActiveVirtualSystemMigration"] = (uint)live.MaximumMigrations;
            settings["MaximumActiveStorageMigration"] = (uint)updated.MaximumStorageMigrations;
            WmiHostSession.SetIfPresent(settings, "EnableCompression", live.Performance == MigrationPerformance.Compression);
            WmiHostSession.SetIfPresent(settings, "EnableSmbTransport", live.Performance == MigrationPerformance.Smb);

            using ManagementObject service = _session.GetSingleton(MigrationServiceClass);
            Run(service, "ModifyServiceSettings", "ServiceSettingData", settings.GetText(TextFormat.WmiDtd20), "Changing the migration settings", cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task WriteNetworksCoreAsync(
        LiveMigrationSettings original, LiveMigrationSettings updated, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            List<(MigrationNetwork Network, uint Metric, bool All)> current = ReadNetworks();
            IReadOnlyList<MigrationNetwork> have = current.Where(n => !n.All).Select(n => n.Network).ToList();
            bool hasAll = current.Any(n => n.All);

            // With "use any network", the list of the user stays on the host (as in Hyper-V Manager), but Hyper-V does not use it.
            IReadOnlyList<MigrationNetwork> wanted = updated.UseAnyNetwork ? have : updated.Networks;
            (IReadOnlyList<MigrationNetwork> add, IReadOnlyList<MigrationNetwork> remove) = HostSettingsRules.PlanNetworks(have, wanted);

            var removeAll = new List<MigrationNetwork>(remove);
            var addTexts = new List<string>();
            uint metric = current.Count == 0 ? 0 : current.Max(n => n.Metric);
            foreach (MigrationNetwork network in add)
            {
                addTexts.Add(NetworkText(network, ++metric, UserManagedTag));
            }

            if (updated.UseAnyNetwork && !hasAll)
            {
                addTexts.AddRange(AnyNetworks.Select(n => NetworkText(n, 0, AllNetworksTag)));
            }
            else if (!updated.UseAnyNetwork && hasAll)
            {
                removeAll.AddRange(current.Where(n => n.All).Select(n => n.Network));
            }

            using ManagementObject service = _session.GetSingleton(MigrationServiceClass);
            if (addTexts.Count > 0)
            {
                Run(service, "AddNetworkSettings", "NetworkSettings", addTexts.ToArray(), "Adding the migration networks", cancellationToken);
            }

            if (removeAll.Count > 0)
            {
                string[] paths = FindNetworkPaths(removeAll);
                if (paths.Length > 0)
                {
                    Run(service, "RemoveNetworkSettings", "NetworkSettings", paths, "Removing the migration networks", cancellationToken);
                }
            }
        }, cancellationToken);

    /// <summary>
    /// Reads the migration networks that a user can change. Networks with only cluster tags are left out.
    /// </summary>
    /// <returns>Each network, its metric, and true when it means "use any available network".</returns>
    private List<(MigrationNetwork Network, uint Metric, bool All)> ReadNetworks()
    {
        var result = new List<(MigrationNetwork, uint, bool)>();
        foreach (ManagementObject item in _session.Query($"SELECT * FROM {NetworkClass}"))
        {
            using (item)
            {
                string[] tags = item["Tags"] as string[] ?? Array.Empty<string>();
                if (tags.Length > 0 && !tags.Any(t => t.StartsWith(UserManagedTag, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var network = new MigrationNetwork(item["SubnetNumber"] as string ?? string.Empty, Convert.ToInt32(item["PrefixLength"] ?? 0));
                bool all = network.PrefixLength == 0 || tags.Contains(AllNetworksTag, StringComparer.OrdinalIgnoreCase);
                result.Add((network, Convert.ToUInt32(item["Metric"] ?? 0u), all));
            }
        }

        return result;
    }

    /// <summary>
    /// Finds the WMI paths of migration networks, for RemoveNetworkSettings.
    /// </summary>
    /// <param name="networks">The networks to find.</param>
    /// <returns>The paths of the networks that the host has.</returns>
    private string[] FindNetworkPaths(IReadOnlyCollection<MigrationNetwork> networks)
    {
        var wanted = new HashSet<MigrationNetwork>(networks);
        var paths = new List<string>();
        foreach (ManagementObject item in _session.Query($"SELECT * FROM {NetworkClass}"))
        {
            using (item)
            {
                var network = new MigrationNetwork(item["SubnetNumber"] as string ?? string.Empty, Convert.ToInt32(item["PrefixLength"] ?? 0));
                if (wanted.Contains(network))
                {
                    paths.Add(item.Path.Path);
                }
            }
        }

        return paths.ToArray();
    }

    /// <summary>
    /// Makes the embedded instance text of one migration network.
    /// </summary>
    /// <param name="network">The network.</param>
    /// <param name="metric">The priority. Lower values are used first.</param>
    /// <param name="tag">The tag that tells who set the network.</param>
    /// <returns>The instance text.</returns>
    private string NetworkText(MigrationNetwork network, uint metric, string tag)
    {
        using var networkClass = new ManagementClass(_session.Scope, new ManagementPath(NetworkClass), null);
        using ManagementObject instance = networkClass.CreateInstance();
        instance["SubnetNumber"] = network.Subnet;
        instance["PrefixLength"] = (byte)network.PrefixLength;
        instance["Metric"] = metric;
        instance["Tags"] = new[] { tag };
        return instance.GetText(TextFormat.WmiDtd20);
    }

    /// <summary>
    /// Calls a service method with one input parameter and waits for its job.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <param name="method">The method name.</param>
    /// <param name="parameter">The name of the input parameter.</param>
    /// <param name="value">The value of the input parameter.</param>
    /// <param name="step">The step text for the error message.</param>
    /// <param name="cancellationToken">Token to stop the job.</param>
    private static void Run(ManagementObject service, string method, string parameter, object value, string step, CancellationToken cancellationToken) =>
        WmiMethodRunner.Invoke(
            service,
            method,
            new Dictionary<string, object?> { [parameter] = value },
            step,
            null,
            0,
            100,
            cancellationToken).Dispose();

    /// <summary>
    /// Gets the first instance of a settings class.
    /// </summary>
    /// <param name="className">The class name.</param>
    /// <returns>The instance.</returns>
    /// <exception cref="HyperVServiceException">The class has no instance on the host.</exception>
    private ManagementObject GetFirst(string className) =>
        FindFirst(className) ?? throw new HyperVServiceException($"The Hyper-V settings {className} are not available on the host.");

    /// <summary>
    /// Finds the first instance of a settings class.
    /// </summary>
    /// <param name="className">The class name.</param>
    /// <returns>The instance, or null when the host does not have the class.</returns>
    private ManagementObject? FindFirst(string className)
    {
        try
        {
            return _session.Query($"SELECT * FROM {className}").Cast<ManagementObject>().FirstOrDefault();
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidClass)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a Boolean property. A missing object or property gives the fallback value. Older hosts do not have some properties.
    /// </summary>
    /// <param name="item">The object, or null.</param>
    /// <param name="name">The property name.</param>
    /// <param name="fallback">The value when the property is not there.</param>
    /// <returns>The value.</returns>
    private static bool ReadBool(ManagementBaseObject? item, string name, bool fallback) =>
        TryRead(item, name) is bool value ? value : fallback;

    /// <summary>
    /// Reads an unsigned number property. A missing object or property gives the fallback value.
    /// </summary>
    /// <param name="item">The object, or null.</param>
    /// <param name="name">The property name.</param>
    /// <param name="fallback">The value when the property is not there.</param>
    /// <returns>The value.</returns>
    private static uint ReadUInt(ManagementBaseObject? item, string name, uint fallback) =>
        TryRead(item, name) is { } value ? Convert.ToUInt32(value) : fallback;

    /// <summary>
    /// Reads a property when the object has it.
    /// </summary>
    /// <param name="item">The object, or null.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null when the object or the property is not there.</returns>
    private static object? TryRead(ManagementBaseObject? item, string name) =>
        item is not null && item.Properties.Cast<PropertyData>().Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ? item[name]
            : null;
}
