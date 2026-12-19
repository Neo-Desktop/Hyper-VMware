using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Networking.FibreChannel;
using HyperVmware.Services.Settings;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services;

/// <summary>
/// Reads and changes the virtual SANs of a Hyper-V host through WMI (root\virtualization\v2).
/// A SAN is a resource pool that Msvm_ResourcePoolConfigurationService makes, changes and removes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiVirtualSanService : VirtualSanServiceBase
{
    private const string PoolServiceQuery = "SELECT * FROM Msvm_ResourcePoolConfigurationService";
    private const string ManagementServiceQuery = "SELECT * FROM Msvm_VirtualSystemManagementService";

    private readonly WmiSession _session;
    private ManagementScope? _scope;

    /// <summary>
    /// Makes a new service for one host. The service does not connect until <see cref="ConnectAsync"/> is called.
    /// </summary>
    /// <param name="connection">The host and the credentials to use.</param>
    public WmiVirtualSanService(HostConnection connection)
    {
        _session = new WmiSession(connection);
    }

    /// <inheritdoc />
    public override string HostDisplayName => _session.HostDisplayName;

    /// <summary>The Hyper-V scope.</summary>
    private ManagementScope Scope =>
        _scope ?? throw new HyperVServiceException("The service is not connected. Call ConnectAsync first.");

    /// <inheritdoc />
    public override Task ConnectAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => { _scope = _session.Connect(WmiSession.VirtualizationNamespace); }, cancellationToken);

    /// <inheritdoc />
    public override Task<IReadOnlyList<HostFcPort>> GetPortsAsync(CancellationToken cancellationToken = default) =>
        _session.RunAsync<IReadOnlyList<HostFcPort>>("read the Fibre Channel ports", ReadPorts, cancellationToken);

    /// <inheritdoc />
    public override Task<IReadOnlyList<VirtualSan>> GetSansAsync(CancellationToken cancellationToken = default) =>
        _session.RunAsync<IReadOnlyList<VirtualSan>>("read the virtual SANs", ReadSans, cancellationToken);

    /// <summary>
    /// Reads the Fibre Channel ports of the host. The identifier of a port is the path of its virtual Fibre Channel switch,
    /// because a SAN uses the switch as its host resource.
    /// </summary>
    /// <returns>The ports, sorted by name.</returns>
    private List<HostFcPort> ReadPorts()
    {
        // Each host port has one virtual Fibre Channel switch. The switch is the host resource of a SAN.
        var switches = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject endpoint in QueryOptional(
            Scope, "SELECT SystemName, WWNN, WWPN FROM Msvm_FcEndpoint WHERE SystemCreationClassName = 'Msvm_VirtualFcSwitch'"))
        {
            using (endpoint)
            {
                switches[Key(ReadString(endpoint, "WWNN"), ReadString(endpoint, "WWPN"))] = ReadString(endpoint, "SystemName");
            }
        }

        var switchPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject fcSwitch in QueryOptional(Scope, "SELECT Name FROM Msvm_VirtualFcSwitch"))
        {
            using (fcSwitch)
            {
                switchPaths[ReadString(fcSwitch, "Name")] = fcSwitch.Path.Path;
            }
        }

        var ports = new List<HostFcPort>();
        foreach (ManagementObject port in QueryOptional(Scope, "SELECT * FROM Msvm_ExternalFcPort"))
        {
            using (port)
            {
                string node = ReadString(port, "WWNN");
                string wwpn = ReadString(port, "WWPN");
                string id = switches.TryGetValue(Key(node, wwpn), out string? switchName) && switchPaths.TryGetValue(switchName, out string? path)
                    ? path
                    : port.Path.Path;
                string name = ReadString(port, "ElementName");
                ports.Add(new HostFcPort(id, name.Length > 0 ? name : wwpn, WorldWideName.Normalize(node), WorldWideName.Normalize(wwpn), ReadBool(port, "IsHyperVCapable")));
            }
        }

        return ports.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Reads the virtual SANs. The port identifiers are the same as the identifiers of <see cref="ReadPorts"/>.
    /// </summary>
    /// <returns>The SANs, sorted by name.</returns>
    private List<VirtualSan> ReadSans()
    {
        var byRelative = ReadPorts().ToDictionary(p => SafeRelativePath(p.Id), p => p.Id, StringComparer.OrdinalIgnoreCase);
        var sans = new List<VirtualSan>();
        foreach (ManagementObject pool in QueryOptional(Scope, $"SELECT * FROM Msvm_ResourcePool WHERE ResourceType = {WmiFibreChannel.ConnectionType}"))
        {
            using (pool)
            {
                if (ReadBool(pool, "Primordial"))
                {
                    continue;
                }

                var ports = new List<string>();
                foreach (ManagementObject allocation in pool.GetRelated(WmiFibreChannel.ConnectionClass))
                {
                    using (allocation)
                    {
                        if (Read(allocation, "HostResource") is string[] resources)
                        {
                            ports.AddRange(resources.Where(r => !string.IsNullOrEmpty(r))
                                .Select(r => byRelative.TryGetValue(SafeRelativePath(r), out string? id) ? id : r));
                        }
                    }
                }

                string notes = string.Empty;
                foreach (ManagementObject settings in pool.GetRelated("Msvm_ResourcePoolSettingData"))
                {
                    using (settings)
                    {
                        notes = ReadString(settings, "Notes");
                    }
                }

                sans.Add(new VirtualSan(ReadString(pool, "PoolID"), notes, ports));
            }
        }

        return sans.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <inheritdoc />
    public override Task<FcAddressRange> GetAddressRangeAsync(CancellationToken cancellationToken = default) =>
        _session.RunAsync("read the world wide names", () =>
            WmiFibreChannel.ReadAddressRange(Scope)
                ?? throw new HyperVServiceException("The host has no world wide name settings. Make sure that the host supports virtual Fibre Channel."),
            cancellationToken);

    /// <inheritdoc />
    protected override Task CreateCoreAsync(VirtualSan san, CancellationToken cancellationToken) =>
        _session.RunAsync($"make the virtual SAN \"{san.Name}\"", () =>
        {
            using ManagementObject service = Single(Scope, PoolServiceQuery, "the resource pool service");
            using ManagementObject primordial = Single(Scope, WmiFibreChannel.PoolQuery(null), "the Fibre Channel resource pool");
            using ManagementBaseObject output = Invoke(Scope, service, "CreatePool", input =>
            {
                input["PoolSettings"] = PoolSettings(san);
                input["ParentPools"] = new[] { primordial.Path.Path };
                input["AllocationSettings"] = new[] { AllocationSettings(san) };
            }, $"Make the virtual SAN \"{san.Name}\"", cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task ModifyCoreAsync(VirtualSan san, CancellationToken cancellationToken) =>
        _session.RunAsync($"change the virtual SAN \"{san.Name}\"", () =>
        {
            using ManagementObject service = Single(Scope, PoolServiceQuery, "the resource pool service");
            using ManagementObject primordial = Single(Scope, WmiFibreChannel.PoolQuery(null), "the Fibre Channel resource pool");
            using ManagementObject pool = Single(Scope, WmiFibreChannel.PoolQuery(san.Name), $"the virtual SAN \"{san.Name}\"");
            Call(Scope, service, "ModifyPoolResources", input =>
            {
                input["ChildPool"] = pool.Path.Path;
                input["ParentPools"] = new[] { primordial.Path.Path };
                input["AllocationSettings"] = new[] { AllocationSettings(san) };
            }, $"Change the ports of the virtual SAN \"{san.Name}\"", cancellationToken);
            Call(Scope, service, "ModifyPoolSettings", input =>
            {
                input["ChildPool"] = pool.Path.Path;
                input["PoolSettings"] = PoolSettings(san);
            }, $"Change the notes of the virtual SAN \"{san.Name}\"", cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task RemoveCoreAsync(VirtualSan san, CancellationToken cancellationToken) =>
        _session.RunAsync($"remove the virtual SAN \"{san.Name}\"", () =>
        {
            using ManagementObject service = Single(Scope, PoolServiceQuery, "the resource pool service");
            using ManagementObject pool = Single(Scope, WmiFibreChannel.PoolQuery(san.Name), $"the virtual SAN \"{san.Name}\"");
            Call(Scope, service, "DeletePool", input => input["Pool"] = pool.Path.Path, $"Remove the virtual SAN \"{san.Name}\"", cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task SetAddressRangeCoreAsync(FcAddressRange range, CancellationToken cancellationToken) =>
        _session.RunAsync("change the world wide names", () =>
        {
            using ManagementObject settings = Single(Scope, $"SELECT * FROM {WmiFibreChannel.ServiceSettingsClass}", "the management service settings");
            Write(settings, "CurrentWWNNAddress", range.Node);
            Write(settings, "MinimumWWPNAddress", range.MinimumPort);
            Write(settings, "MaximumWWPNAddress", range.MaximumPort);
            using ManagementObject service = Single(Scope, ManagementServiceQuery, "the management service");
            Call(Scope, service, "ModifyServiceSettings", input => input["SettingData"] = Text(settings), "Change the world wide names", cancellationToken);
        }, cancellationToken);

    /// <summary>
    /// Makes the pool settings of a SAN: the name and the notes.
    /// </summary>
    /// <param name="san">The SAN.</param>
    /// <returns>The embedded-instance text of a Msvm_ResourcePoolSettingData object.</returns>
    private string PoolSettings(VirtualSan san)
    {
        using var settingsClass = new ManagementClass(Scope, new ManagementPath("Msvm_ResourcePoolSettingData"), null);
        using ManagementObject settings = settingsClass.CreateInstance();
        Write(settings, "ResourceType", WmiFibreChannel.ConnectionType);
        Write(settings, "ResourceSubType", WmiFibreChannel.ConnectionSubType);
        Write(settings, "OtherResourceType", string.Empty);
        Write(settings, "PoolId", san.Name);
        Write(settings, "ElementName", san.Name);
        Write(settings, "Notes", san.Notes);
        return Text(settings);
    }

    /// <summary>
    /// Makes the allocation settings of a SAN: the virtual Fibre Channel switches of its host ports.
    /// </summary>
    /// <param name="san">The SAN.</param>
    /// <returns>The embedded-instance text of a Msvm_ResourceAllocationSettingData object.</returns>
    private string AllocationSettings(VirtualSan san)
    {
        using var allocationClass = new ManagementClass(Scope, new ManagementPath("Msvm_ResourceAllocationSettingData"), null);
        using ManagementObject allocation = allocationClass.CreateInstance();
        Write(allocation, "ResourceType", WmiFibreChannel.ConnectionType);
        Write(allocation, "ResourceSubType", WmiFibreChannel.ConnectionSubType);
        Write(allocation, "OtherResourceType", string.Empty);
        Write(allocation, "PoolId", san.Name);
        Write(allocation, "HostResource", san.PortIds.ToArray());
        return Text(allocation);
    }

    /// <summary>
    /// Makes the key of a port from its two names.
    /// </summary>
    /// <param name="node">The WWNN.</param>
    /// <param name="port">The WWPN.</param>
    /// <returns>The key.</returns>
    private static string Key(string node, string port) => WorldWideName.Normalize(node) + "/" + WorldWideName.Normalize(port);
}
