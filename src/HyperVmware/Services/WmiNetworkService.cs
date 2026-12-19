using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Networking;

namespace HyperVmware.Services;

/// <summary>
/// Reads and changes Hyper-V virtual switches through WMI. The switches are in root\virtualization\v2.
/// The host addresses, the NAT objects and the port forwarding rules are in root\StandardCimv2.
/// </summary>
/// <remarks>
/// Hyper-V has no NAT switch type. A NAT switch in this application is an internal switch, a static
/// address on its host adapter (the gateway), and an MSFT_NetNat object for the subnet. This is the
/// configuration that Microsoft documents for "Set up a NAT network".
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed partial class WmiNetworkService : NetworkServiceBase
{
    private const string SwitchServiceQuery = "SELECT * FROM Msvm_VirtualEthernetSwitchManagementService";
    private const string ExternalPortClass = "Msvm_ExternalEthernetPort";
    private const string WiFiPortClass = "Msvm_WiFiPort";
    private const string PortSettingClass = "Msvm_EthernetPortAllocationSettingData";
    private const string VlanSettingClass = "Msvm_EthernetSwitchPortVlanSettingData";
    private const ushort AddressFamilyIPv4 = 2;
    private const byte VlanModeAccess = 1;

    private static readonly TimeSpan HostAdapterWait = TimeSpan.FromSeconds(15);

    private readonly WmiSession _session;
    private ManagementScope? _scope;
    private ManagementScope? _cimScope;

    /// <summary>
    /// Makes a new service for one host. The service does not connect until <see cref="ConnectAsync"/> is called.
    /// </summary>
    /// <param name="connection">The host and the credentials to use.</param>
    public WmiNetworkService(HostConnection connection)
        : base(
            connection.IsLocal ? new LocalDhcpConfigStore() : null,
            "The DHCP service runs only on this computer. Start Hyper-VMware on the host to use DHCP on its networks.")
    {
        _session = new WmiSession(connection);
    }

    /// <inheritdoc />
    public override string HostDisplayName => _session.HostDisplayName;

    /// <summary>The Hyper-V scope.</summary>
    private ManagementScope Scope =>
        _scope ?? throw new HyperVServiceException("The service is not connected. Call ConnectAsync first.");

    /// <summary>The scope of the Windows network classes.</summary>
    private ManagementScope CimScope =>
        _cimScope ?? throw new HyperVServiceException("The service is not connected. Call ConnectAsync first.");

    /// <inheritdoc />
    public override Task ConnectAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            _scope = _session.Connect(WmiSession.VirtualizationNamespace);
            _cimScope = _session.Connect(WmiSession.StandardCimNamespace);
        }, cancellationToken);

    /// <inheritdoc />
    public override Task<IReadOnlyList<PhysicalAdapter>> GetPhysicalAdaptersAsync(CancellationToken cancellationToken = default) =>
        Run("read the network adapters", () =>
        {
            var result = new List<PhysicalAdapter>();
            foreach ((string className, bool wireless) in new[] { (ExternalPortClass, false), (WiFiPortClass, true) })
            {
                foreach (ManagementObject port in WmiSession.Query(Scope, $"SELECT DeviceID, ElementName FROM {className}"))
                {
                    using (port)
                    {
                        if (port["DeviceID"] is string id)
                        {
                            result.Add(new PhysicalAdapter(id, port["ElementName"] as string ?? id, wireless));
                        }
                    }
                }
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return (IReadOnlyList<PhysicalAdapter>)result;
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<IReadOnlyList<VirtualSwitch>> ReadSwitchesCoreAsync(CancellationToken cancellationToken) =>
        Run("read the virtual switches", () =>
        {
            // Read the host-side data once. A loop over the switches then uses these maps.
            Dictionary<string, Ipv4Subnet> addresses = ReadHostAddresses();
            List<(string Name, Ipv4Subnet Prefix)> nats = ReadNats();
            Dictionary<string, List<PortForward>> forwards = ReadPortForwards();

            var result = new List<VirtualSwitch>();
            foreach (ManagementObject vswitch in WmiSession.Query(Scope, "SELECT * FROM Msvm_VirtualEthernetSwitch"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                using (vswitch)
                {
                    result.Add(ReadSwitch(vswitch, addresses, nats, forwards));
                }
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return (IReadOnlyList<VirtualSwitch>)result;
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<string> CreateCoreAsync(VirtualSwitch definition, CancellationToken cancellationToken) =>
        Run($"make switch \"{definition.Name}\"", () =>
        {
            using ManagementObject service = SwitchService();

            string settings;
            using (var settingsClass = new ManagementClass(Scope, new ManagementPath("Msvm_VirtualEthernetSwitchSettingData"), null))
            using (ManagementObject data = settingsClass.CreateInstance())
            {
                data["ElementName"] = definition.Name;
                data["Notes"] = new[] { definition.Notes };
                data["IOVPreferred"] = definition.IovEnabled;
                data["BandwidthReservationMode"] = (uint)definition.BandwidthMode;
                if (definition.EmbeddedTeaming)
                {
                    data["TeamingEnabled"] = true;
                }

                settings = data.GetText(TextFormat.WmiDtd20);
            }

            string[] ports = BuildPortSettings(definition, definition.AllAdapterIds(), addHost: definition.HasHostAdapter);

            using ManagementBaseObject output = _session.InvokeAndWait(service, "DefineSystem", input =>
            {
                input["SystemSettings"] = settings;
                input["ResourceSettings"] = ports;
                input["ReferenceConfiguration"] = null;
            }, cancellationToken);

            // Read the GUID of the new switch from its path, so that the next steps find the correct switch.
            // Hyper-V accepts two switches with the same name.
            string id;
            using (var created = new ManagementObject(Scope, new ManagementPath((string)output["ResultingSystem"]), null))
            {
                created.Get();
                id = (string)created["Name"];
            }

            if (definition.EmbeddedTeaming)
            {
                SetTeaming(id, definition.LoadBalancing, cancellationToken);
            }

            ApplyHostSide(definition with { Id = id }, previous: null,
                SwitchChanges.ManagementVlan | SwitchChanges.HostAddress | SwitchChanges.Nat | SwitchChanges.PortForwards);
            return id;
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task UpdateCoreAsync(
        VirtualSwitch original, VirtualSwitch updated, SwitchChanges changes, CancellationToken cancellationToken) =>
        Run($"change switch \"{original.Name}\"", () =>
        {
            // 1. Remove the old NAT data while the old host adapter still exists.
            if (original.Type == SwitchType.Nat && (changes & (SwitchChanges.Nat | SwitchChanges.PortForwards)) != 0)
            {
                RemovePortForwards(original.NatName);
                if (changes.HasFlag(SwitchChanges.Nat))
                {
                    RemoveNat(original.NatName);
                }
            }

            if (changes.HasFlag(SwitchChanges.HostAddress) && original.HasHostAdapter && original.Subnet is { } oldSubnet)
            {
                RemoveHostAddress(original.HostAdapterName, oldSubnet);
            }

            using ManagementObject vswitch = GetSwitch(original.Id);
            using ManagementObject settings = WmiSession.FirstRelated(vswitch, "Msvm_VirtualEthernetSwitchSettingData")
                ?? throw new HyperVServiceException($"Switch \"{original.Name}\" has no settings.");
            using ManagementObject service = SwitchService();

            // 2. Name and notes.
            if ((changes & (SwitchChanges.Name | SwitchChanges.Notes)) != 0)
            {
                settings["ElementName"] = updated.Name;
                settings["Notes"] = new[] { updated.Notes };
                string text = settings.GetText(TextFormat.WmiDtd20);
                _session.InvokeAndWait(service, "ModifySystemSettings", input => input["SystemSettings"] = text, cancellationToken).Dispose();

                if (changes.HasFlag(SwitchChanges.Name) && original.HasHostAdapter && updated.HasHostAdapter
                    && !changes.HasFlag(SwitchChanges.Ports))
                {
                    RenameHostAdapter(original.HostAdapterName, updated.HostAdapterName);
                }
            }

            // 3. Ports: the type, the physical adapters (with the team members) and the host connection.
            if ((changes & (SwitchChanges.Ports | SwitchChanges.Team)) != 0)
            {
                UpdatePorts(settings, service, updated, cancellationToken);
            }

            if (changes.HasFlag(SwitchChanges.Team) && original.LoadBalancing != updated.LoadBalancing)
            {
                SetTeaming(updated.Id, updated.LoadBalancing, cancellationToken);
            }

            // 4. Extensions: on, off and order.
            if (changes.HasFlag(SwitchChanges.Extensions))
            {
                ApplyExtensions(original, updated, cancellationToken);
            }

            // 5. The host side: VLAN, address, NAT and port forwarding.
            ApplyHostSide(updated, original, changes);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task RemoveCoreAsync(VirtualSwitch existing, CancellationToken cancellationToken) =>
        Run($"remove switch \"{existing.Name}\"", () =>
        {
            if (existing.Type == SwitchType.Nat)
            {
                RemovePortForwards(existing.NatName);
                RemoveNat(existing.NatName);
            }

            using ManagementObject vswitch = GetSwitch(existing.Id);
            using ManagementObject service = SwitchService();
            _session.InvokeAndWait(service, "DestroySystem", input => input["AffectedSystem"] = vswitch.Path.Path, cancellationToken).Dispose();
        }, cancellationToken);

    /// <summary>
    /// Makes a <see cref="VirtualSwitch"/> from one Msvm_VirtualEthernetSwitch and its port settings.
    /// </summary>
    /// <param name="vswitch">The switch object.</param>
    /// <param name="addresses">The host IPv4 addresses, keyed by interface alias.</param>
    /// <param name="nats">The NAT objects.</param>
    /// <param name="forwards">The port forwarding rules, keyed by NAT name.</param>
    /// <returns>The switch configuration.</returns>
    private VirtualSwitch ReadSwitch(
        ManagementObject vswitch,
        Dictionary<string, Ipv4Subnet> addresses,
        List<(string Name, Ipv4Subnet Prefix)> nats,
        Dictionary<string, List<PortForward>> forwards)
    {
        string id = vswitch["Name"] as string ?? string.Empty;
        string name = vswitch["ElementName"] as string ?? id;

        string notes = string.Empty;
        bool iov = false;
        var bandwidth = BandwidthMode.Default;
        var adapters = new List<(string Id, string? Name)>();
        bool hostPort = false;
        bool teaming = false;
        var loadBalancing = TeamLoadBalancing.Dynamic;
        IReadOnlyList<SwitchExtension> extensions = Array.Empty<SwitchExtension>();
        int? vlan = null;

        using (ManagementObject? settings = WmiSession.FirstRelated(vswitch, "Msvm_VirtualEthernetSwitchSettingData"))
        {
            if (settings is not null)
            {
                notes = settings["Notes"] is string[] lines ? string.Join(Environment.NewLine, lines) : string.Empty;
                iov = settings["IOVPreferred"] is true;
                bandwidth = (BandwidthMode)WmiSession.ToUInt32(settings["BandwidthReservationMode"]);
                teaming = HasProperty(settings, "TeamingEnabled") && settings["TeamingEnabled"] is true;
                if (teaming)
                {
                    loadBalancing = ReadLoadBalancing(settings);
                }

                extensions = ReadExtensions(id, settings);

                foreach (ManagementObject port in settings.GetRelated(PortSettingClass))
                {
                    using (port)
                    {
                        switch (ClassifyPort(port))
                        {
                            case PortRole.Host:
                                hostPort = true;
                                vlan = ReadAccessVlan(port);
                                break;
                            case PortRole.External:
                                (string? adapterId, string? adapterName) = ReadAdapter(port);
                                if (adapterId is not null)
                                {
                                    adapters.Add((adapterId, adapterName));
                                }

                                break;
                        }
                    }
                }
            }
        }

        SwitchType type = adapters.Count > 0 ? SwitchType.External : hostPort ? SwitchType.Internal : SwitchType.Private;
        Ipv4Subnet? subnet = hostPort && addresses.TryGetValue($"vEthernet ({name})", out Ipv4Subnet found) ? found : null;

        string? natName = null;
        IReadOnlyList<PortForward> rules = Array.Empty<PortForward>();
        if (type == SwitchType.Internal && subnet is { } hostSubnet)
        {
            foreach ((string natObject, Ipv4Subnet prefix) in nats)
            {
                if (prefix.Contains(hostSubnet.Address))
                {
                    type = SwitchType.Nat;
                    natName = natObject;
                    rules = forwards.TryGetValue(natObject, out List<PortForward>? list) ? list : rules;
                    break;
                }
            }
        }

        return new VirtualSwitch
        {
            Id = id,
            Name = name,
            Type = type,
            ExternalAdapterId = adapters.Count > 0 ? adapters[0].Id : null,
            ExternalAdapterName = adapters.Count > 0 ? adapters[0].Name : null,
            EmbeddedTeaming = teaming && adapters.Count > 0,
            TeamAdapterIds = teaming ? adapters.Skip(1).Select(a => a.Id).ToList() : Array.Empty<string>(),
            LoadBalancing = loadBalancing,
            Extensions = extensions,
            AllowManagementOS = hostPort,
            ManagementVlanId = vlan,
            Subnet = subnet,
            NatName = natName,
            PortForwards = rules,
            IovEnabled = iov,
            BandwidthMode = Enum.IsDefined(bandwidth) ? bandwidth : BandwidthMode.Default,
            Notes = notes,
        };
    }

    /// <summary>
    /// Finds the role of one switch port from its HostResource value.
    /// </summary>
    /// <param name="port">The Msvm_EthernetPortAllocationSettingData object.</param>
    /// <returns>The role of the port.</returns>
    private static PortRole ClassifyPort(ManagementBaseObject port)
    {
        if (port["HostResource"] is not string[] { Length: > 0 } resources)
        {
            return PortRole.Other;
        }

        string resource = resources[0];
        if (resource.Contains(ExternalPortClass, StringComparison.OrdinalIgnoreCase)
            || resource.Contains(WiFiPortClass, StringComparison.OrdinalIgnoreCase))
        {
            return PortRole.External;
        }

        return resource.Contains("Msvm_ComputerSystem", StringComparison.OrdinalIgnoreCase) ? PortRole.Host : PortRole.Other;
    }

    /// <summary>
    /// Reads the physical adapter that an external port uses.
    /// </summary>
    /// <param name="port">The external port setting.</param>
    /// <returns>The adapter identifier and name.</returns>
    private (string? Id, string? Name) ReadAdapter(ManagementBaseObject port)
    {
        string path = ((string[])port["HostResource"])[0];
        using var adapter = new ManagementObject(Scope, new ManagementPath(path), null);
        adapter.Get();
        string? id = adapter["DeviceID"] as string;
        return (id, adapter["ElementName"] as string ?? id);
    }

    /// <summary>
    /// Reads the access VLAN ID of a port.
    /// </summary>
    /// <param name="port">The port setting.</param>
    /// <returns>The VLAN ID, or null when the port does not use a VLAN.</returns>
    private static int? ReadAccessVlan(ManagementObject port)
    {
        using ManagementObject? vlan = WmiSession.FirstRelated(port, VlanSettingClass);
        if (vlan is null || WmiSession.ToUInt16(vlan["OperationMode"]) != VlanModeAccess)
        {
            return null;
        }

        int id = WmiSession.ToUInt16(vlan["AccessVlanId"]);
        return id == 0 ? null : id;
    }

    /// <summary>
    /// Reads the IPv4 addresses of the host adapters. Link-local addresses are not included.
    /// </summary>
    /// <returns>The first address of each interface, keyed by interface alias.</returns>
    private Dictionary<string, Ipv4Subnet> ReadHostAddresses()
    {
        var map = new Dictionary<string, Ipv4Subnet>(StringComparer.OrdinalIgnoreCase);
        string wql = $"SELECT InterfaceAlias, IPAddress, PrefixLength FROM MSFT_NetIPAddress WHERE AddressFamily = {AddressFamilyIPv4}";
        foreach (ManagementObject item in WmiSession.Query(CimScope, wql))
        {
            using (item)
            {
                if (item["InterfaceAlias"] is string alias
                    && Ipv4Subnet.TryParseAddress(item["IPAddress"] as string, out uint address)
                    && (address >> 16) != 0xA9FE)
                {
                    map.TryAdd(alias, new Ipv4Subnet(address, Convert.ToInt32(item["PrefixLength"])));
                }
            }
        }

        return map;
    }

    /// <summary>
    /// Reads the Windows NAT objects.
    /// </summary>
    /// <returns>The NAT name and the internal prefix of each NAT object.</returns>
    private List<(string Name, Ipv4Subnet Prefix)> ReadNats()
    {
        var list = new List<(string, Ipv4Subnet)>();
        foreach (ManagementObject nat in WmiSession.Query(CimScope, "SELECT Name, InternalIPInterfaceAddressPrefix FROM MSFT_NetNat"))
        {
            using (nat)
            {
                if (nat["Name"] is string name
                    && Ipv4Subnet.TryParseCidr(nat["InternalIPInterfaceAddressPrefix"] as string, out Ipv4Subnet prefix))
                {
                    list.Add((name, prefix));
                }
            }
        }

        return list;
    }

    /// <summary>
    /// Reads the NAT port forwarding rules.
    /// </summary>
    /// <returns>The rules, keyed by NAT name.</returns>
    private Dictionary<string, List<PortForward>> ReadPortForwards()
    {
        var map = new Dictionary<string, List<PortForward>>(StringComparer.OrdinalIgnoreCase);
        foreach (ManagementObject item in WmiSession.Query(CimScope, "SELECT * FROM MSFT_NetNatStaticMapping"))
        {
            using (item)
            {
                if (item["NatName"] is not string natName)
                {
                    continue;
                }

                var rule = new PortForward(
                    Convert.ToInt32(item["Protocol"]) == (int)ForwardProtocol.Udp ? ForwardProtocol.Udp : ForwardProtocol.Tcp,
                    Convert.ToInt32(item["ExternalPort"]),
                    item["InternalIPAddress"] as string ?? string.Empty,
                    Convert.ToInt32(item["InternalPort"]));

                if (!map.TryGetValue(natName, out List<PortForward>? list))
                {
                    map[natName] = list = new List<PortForward>();
                }

                list.Add(rule);
            }
        }

        return map;
    }

    /// <summary>
    /// Makes the port settings for a switch, as embedded instance text for DefineSystem or AddResourceSettings.
    /// </summary>
    /// <param name="definition">The switch.</param>
    /// <param name="externalAdapterIds">The physical adapters that need a new external port. A SET team has more than one.</param>
    /// <param name="addHost">True to add a host port.</param>
    /// <returns>The port settings to add.</returns>
    private string[] BuildPortSettings(VirtualSwitch definition, IEnumerable<string> externalAdapterIds, bool addHost)
    {
        var ports = new List<string>(2);
        foreach (string adapterId in externalAdapterIds)
        {
            string suffix = ports.Count == 0 ? string.Empty : $"_{ports.Count + 1}";
            ports.Add(MakePort($"{definition.Name}_External{suffix}", ExternalAdapterPath(adapterId)));
        }

        if (addHost)
        {
            ports.Add(MakePort(definition.Name, HostSystemPath()));
        }

        return ports.ToArray();
    }

    /// <summary>
    /// Makes one port setting from the default template of the host.
    /// </summary>
    /// <param name="name">The port name.</param>
    /// <param name="hostResource">The WMI path of the resource: a physical port or the host computer system.</param>
    /// <returns>The embedded instance text.</returns>
    private string MakePort(string name, string hostResource)
    {
        using ManagementObject template = DefaultPortSetting();
        template["ElementName"] = name;
        template["HostResource"] = new[] { hostResource };
        return template.GetText(TextFormat.WmiDtd20);
    }

    /// <summary>
    /// Gets the default Msvm_EthernetPortAllocationSettingData of the host. This is the template that
    /// Hyper-V wants for a new port.
    /// </summary>
    /// <returns>A copy of the default port setting.</returns>
    private ManagementObject DefaultPortSetting()
    {
        const string poolQuery = "SELECT * FROM Msvm_ResourcePool WHERE ResourceType = 33 "
            + "AND ResourceSubType = 'Microsoft:Hyper-V:Ethernet Connection' AND Primordial = True";

        using ManagementObject pool = WmiSession.First(Scope, poolQuery)
            ?? throw new HyperVServiceException("The host has no Ethernet connection resource pool.");
        using ManagementObject capabilities = WmiSession.FirstRelated(pool, "Msvm_AllocationCapabilities", "Msvm_ElementCapabilities")
            ?? throw new HyperVServiceException("The host has no Ethernet allocation capabilities.");

        foreach (ManagementObject relation in capabilities.GetRelationships("Msvm_SettingsDefineCapabilities"))
        {
            using (relation)
            {
                // ValueRole 0 is the default setting.
                if (WmiSession.ToUInt16(relation["ValueRole"]) == 0)
                {
                    var setting = new ManagementObject(Scope, new ManagementPath((string)relation["PartComponent"]), null);
                    setting.Get();
                    return setting;
                }
            }
        }

        throw new HyperVServiceException("The host has no default Ethernet port setting.");
    }

    /// <summary>
    /// Changes the ports of a switch to match a new type, new adapters (also the members of a SET team) or a new
    /// host connection. A port that the updated switch still needs stays, so that its traffic does not stop.
    /// </summary>
    /// <param name="settings">The switch settings.</param>
    /// <param name="service">The switch management service.</param>
    /// <param name="updated">The switch as the user wants it.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    private void UpdatePorts(ManagementObject settings, ManagementObject service, VirtualSwitch updated, CancellationToken cancellationToken)
    {
        var wantedAdapters = new List<string>(updated.AllAdapterIds());
        bool keepHost = false;
        var remove = new List<string>();

        foreach (ManagementObject port in settings.GetRelated(PortSettingClass))
        {
            using (port)
            {
                switch (ClassifyPort(port))
                {
                    case PortRole.External:
                        string? adapterId = ReadAdapter(port).Id;
                        int index = wantedAdapters.FindIndex(id => string.Equals(id, adapterId, StringComparison.OrdinalIgnoreCase));
                        if (index >= 0)
                        {
                            wantedAdapters.RemoveAt(index);
                        }
                        else
                        {
                            remove.Add(port.Path.Path);
                        }

                        break;
                    case PortRole.Host:
                        if (updated.HasHostAdapter)
                        {
                            keepHost = true;
                        }
                        else
                        {
                            remove.Add(port.Path.Path);
                        }

                        break;
                }
            }
        }

        string[] add = BuildPortSettings(updated, wantedAdapters, addHost: updated.HasHostAdapter && !keepHost);
        string target = settings.Path.Path;
        void Add()
        {
            if (add.Length > 0)
            {
                _session.InvokeAndWait(service, "AddResourceSettings", input =>
                {
                    input["AffectedConfiguration"] = target;
                    input["ResourceSettings"] = add;
                }, cancellationToken).Dispose();
            }
        }

        void Remove()
        {
            if (remove.Count > 0)
            {
                _session.InvokeAndWait(service, "RemoveResourceSettings", input => input["ResourceSettings"] = remove.ToArray(), cancellationToken).Dispose();
            }
        }

        // A switch without a team accepts only one external port, so remove the old port first.
        // A team adds the new members first, so that it always has a member while it changes.
        if (updated.EmbeddedTeaming)
        {
            Add();
            Remove();
        }
        else
        {
            Remove();
            Add();
        }
    }

    /// <summary>
    /// Sets the host side of a switch: the VLAN of the host adapter, its address, the NAT object and the
    /// port forwarding rules. The method does only the parts in <paramref name="changes"/>.
    /// </summary>
    /// <param name="definition">The switch as the user wants it, with its identifier.</param>
    /// <param name="previous">The switch as the host had it, or null for a new switch.</param>
    /// <param name="changes">The parts to set.</param>
    private void ApplyHostSide(VirtualSwitch definition, VirtualSwitch? previous, SwitchChanges changes)
    {
        if (changes.HasFlag(SwitchChanges.ManagementVlan) && definition.HasHostAdapter
            && (definition.ManagementVlanId is not null || previous?.ManagementVlanId is not null))
        {
            SetManagementVlan(definition);
        }

        if (changes.HasFlag(SwitchChanges.HostAddress) && definition.HasHostAdapter && definition.Subnet is { } subnet)
        {
            SetHostAddress(definition.HostAdapterName, subnet);
        }

        if (definition.Type != SwitchType.Nat)
        {
            return;
        }

        string natName = definition.NatName ?? definition.Name;
        if (changes.HasFlag(SwitchChanges.Nat))
        {
            CreateNat(natName, definition.Subnet!.Value);
        }

        // The old rules were removed in step 1 of the update, so add all the rules.
        if (changes.HasFlag(SwitchChanges.PortForwards))
        {
            foreach (PortForward rule in definition.PortForwards)
            {
                AddPortForward(natName, rule);
            }
        }
    }

    /// <summary>
    /// Sets or removes the access VLAN of the host port of a switch.
    /// </summary>
    /// <param name="definition">The switch, with its identifier. Its <see cref="VirtualSwitch.ManagementVlanId"/> is the new VLAN, or null to remove it.</param>
    private void SetManagementVlan(VirtualSwitch definition)
    {
        using ManagementObject vswitch = GetSwitch(definition.Id);
        using ManagementObject settings = WmiSession.FirstRelated(vswitch, "Msvm_VirtualEthernetSwitchSettingData")
            ?? throw new HyperVServiceException($"Switch \"{definition.Name}\" has no settings.");

        ManagementObject? hostPort = null;
        foreach (ManagementObject port in settings.GetRelated(PortSettingClass))
        {
            if (hostPort is null && ClassifyPort(port) == PortRole.Host)
            {
                hostPort = port;
            }
            else
            {
                port.Dispose();
            }
        }

        if (hostPort is null)
        {
            throw new HyperVServiceException($"Switch \"{definition.Name}\" has no host adapter.");
        }

        using (hostPort)
        using (ManagementObject service = SwitchService())
        using (ManagementObject? existing = WmiSession.FirstRelated(hostPort, VlanSettingClass))
        {
            if (definition.ManagementVlanId is not int vlan)
            {
                if (existing is not null)
                {
                    _session.InvokeAndWait(service, "RemoveFeatureSettings", input => input["FeatureSettings"] = new[] { existing.Path.Path }).Dispose();
                }

                return;
            }

            if (existing is not null)
            {
                existing["AccessVlanId"] = (ushort)vlan;
                existing["OperationMode"] = (uint)VlanModeAccess;
                string text = existing.GetText(TextFormat.WmiDtd20);
                _session.InvokeAndWait(service, "ModifyFeatureSettings", input => input["FeatureSettings"] = new[] { text }).Dispose();
                return;
            }

            using var vlanClass = new ManagementClass(Scope, new ManagementPath(VlanSettingClass), null);
            using ManagementObject data = vlanClass.CreateInstance();
            data["AccessVlanId"] = (ushort)vlan;
            data["OperationMode"] = (uint)VlanModeAccess;
            string feature = data.GetText(TextFormat.WmiDtd20);
            string target = hostPort.Path.Path;
            _session.InvokeAndWait(service, "AddFeatureSettings", input =>
            {
                input["AffectedConfiguration"] = target;
                input["FeatureSettings"] = new[] { feature };
            }).Dispose();
        }
    }

    /// <summary>
    /// Sets a static IPv4 address on a host adapter. The method first removes the other IPv4 addresses
    /// of the adapter. A new host adapter can need some seconds to appear, so the method waits for it.
    /// </summary>
    /// <param name="alias">The adapter name, for example "vEthernet (NAT)".</param>
    /// <param name="subnet">The address and prefix length.</param>
    private void SetHostAddress(string alias, Ipv4Subnet subnet)
    {
        WaitForHostAdapter(alias);

        string wql = $"SELECT * FROM MSFT_NetIPAddress WHERE AddressFamily = {AddressFamilyIPv4} AND InterfaceAlias = '{WmiSession.EscapeWql(alias)}'";
        foreach (ManagementObject item in WmiSession.Query(CimScope, wql))
        {
            using (item)
            {
                item.Delete();
            }
        }

        using var addressClass = new ManagementClass(CimScope, new ManagementPath("MSFT_NetIPAddress"), null);
        using ManagementBaseObject input = addressClass.GetMethodParameters("Create");
        input["InterfaceAlias"] = alias;
        input["IPAddress"] = subnet.AddressText;
        input["PrefixLength"] = (byte)subnet.PrefixLength;
        using ManagementBaseObject output = addressClass.InvokeMethod("Create", input, null);
        uint code = WmiSession.ToUInt32(output["ReturnValue"]);
        if (code != 0)
        {
            throw new HyperVServiceException($"Cannot set the address {subnet} on \"{alias}\" (code {code}).");
        }
    }

    /// <summary>
    /// Removes one static IPv4 address from a host adapter. The method does nothing when the address is not there.
    /// </summary>
    /// <param name="alias">The adapter name.</param>
    /// <param name="subnet">The address to remove.</param>
    private void RemoveHostAddress(string alias, Ipv4Subnet subnet)
    {
        string wql = "SELECT * FROM MSFT_NetIPAddress WHERE "
            + $"InterfaceAlias = '{WmiSession.EscapeWql(alias)}' AND IPAddress = '{subnet.AddressText}'";
        foreach (ManagementObject item in WmiSession.Query(CimScope, wql))
        {
            using (item)
            {
                item.Delete();
            }
        }
    }

    /// <summary>
    /// Renames a host adapter, so that its name stays "vEthernet (switch name)" after a switch rename.
    /// </summary>
    /// <param name="oldAlias">The old adapter name.</param>
    /// <param name="newAlias">The new adapter name.</param>
    private void RenameHostAdapter(string oldAlias, string newAlias)
    {
        using ManagementObject? adapter = WmiSession.First(CimScope, $"SELECT * FROM MSFT_NetAdapter WHERE Name = '{WmiSession.EscapeWql(oldAlias)}'");
        if (adapter is null)
        {
            return;
        }

        using ManagementBaseObject input = adapter.GetMethodParameters("Rename");
        input["NewName"] = newAlias;
        adapter.InvokeMethod("Rename", input, null)?.Dispose();
    }

    /// <summary>
    /// Waits until a host adapter exists. Hyper-V makes the adapter some time after the port is added.
    /// </summary>
    /// <param name="alias">The adapter name.</param>
    /// <exception cref="HyperVServiceException">The adapter did not appear in the wait time.</exception>
    private void WaitForHostAdapter(string alias)
    {
        string wql = $"SELECT Name FROM MSFT_NetAdapter WHERE Name = '{WmiSession.EscapeWql(alias)}'";
        DateTime limit = DateTime.UtcNow + HostAdapterWait;
        while (true)
        {
            using (ManagementObject? adapter = WmiSession.First(CimScope, wql))
            {
                if (adapter is not null)
                {
                    return;
                }
            }

            if (DateTime.UtcNow > limit)
            {
                throw new HyperVServiceException($"The host adapter \"{alias}\" did not appear.");
            }

            Thread.Sleep(500);
        }
    }

    /// <summary>
    /// Makes a Windows NAT object for a subnet.
    /// </summary>
    /// <param name="name">The NAT name.</param>
    /// <param name="subnet">The internal subnet.</param>
    private void CreateNat(string name, Ipv4Subnet subnet)
    {
        using var natClass = new ManagementClass(CimScope, new ManagementPath("MSFT_NetNat"), null);
        using ManagementObject nat = natClass.CreateInstance();
        nat["Name"] = name;
        nat["InternalIPInterfaceAddressPrefix"] = subnet.NetworkText;
        nat.Put(new PutOptions { Type = PutType.CreateOnly });
    }

    /// <summary>
    /// Removes a Windows NAT object. The method does nothing when the name is null or the object is not there.
    /// </summary>
    /// <param name="name">The NAT name.</param>
    private void RemoveNat(string? name)
    {
        if (name is null)
        {
            return;
        }

        foreach (ManagementObject nat in WmiSession.Query(CimScope, $"SELECT * FROM MSFT_NetNat WHERE Name = '{WmiSession.EscapeWql(name)}'"))
        {
            using (nat)
            {
                nat.Delete();
            }
        }
    }

    /// <summary>
    /// Adds one port forwarding rule to a NAT object. The rule accepts traffic on all host addresses.
    /// </summary>
    /// <param name="natName">The NAT name.</param>
    /// <param name="rule">The rule.</param>
    private void AddPortForward(string natName, PortForward rule)
    {
        using var mappingClass = new ManagementClass(CimScope, new ManagementPath("MSFT_NetNatStaticMapping"), null);
        using ManagementObject mapping = mappingClass.CreateInstance();
        mapping["NatName"] = natName;
        mapping["Protocol"] = (byte)rule.Protocol;
        mapping["ExternalIPAddress"] = "0.0.0.0";
        mapping["ExternalPort"] = (ushort)rule.ExternalPort;
        mapping["InternalIPAddress"] = rule.InternalAddress;
        mapping["InternalPort"] = (ushort)rule.InternalPort;
        mapping.Put(new PutOptions { Type = PutType.CreateOnly });
    }

    /// <summary>
    /// Removes all the port forwarding rules of a NAT object. The method does nothing when the name is null.
    /// </summary>
    /// <param name="natName">The NAT name.</param>
    private void RemovePortForwards(string? natName)
    {
        if (natName is null)
        {
            return;
        }

        string wql = $"SELECT * FROM MSFT_NetNatStaticMapping WHERE NatName = '{WmiSession.EscapeWql(natName)}'";
        foreach (ManagementObject item in WmiSession.Query(CimScope, wql))
        {
            using (item)
            {
                item.Delete();
            }
        }
    }

    /// <summary>
    /// Gets the switch management service of the host.
    /// </summary>
    /// <returns>The service object.</returns>
    private ManagementObject SwitchService() =>
        WmiSession.First(Scope, SwitchServiceQuery)
        ?? throw new HyperVServiceException("The host has no virtual switch management service.");

    /// <summary>
    /// Gets a switch by its GUID.
    /// </summary>
    /// <param name="id">The switch GUID.</param>
    /// <returns>The switch object.</returns>
    private ManagementObject GetSwitch(string id)
    {
        if (!Guid.TryParse(id, out Guid guid))
        {
            throw new HyperVServiceException($"\"{id}\" is not a switch identifier.");
        }

        return WmiSession.First(Scope, $"SELECT * FROM Msvm_VirtualEthernetSwitch WHERE Name = '{guid.ToString().ToUpperInvariant()}'")
            ?? throw new HyperVServiceException("The switch does not exist. Another program possibly removed it.");
    }

    /// <summary>
    /// Gets the WMI path of a physical adapter port from its device identifier.
    /// </summary>
    /// <param name="deviceId">The DeviceID value.</param>
    /// <returns>The WMI path.</returns>
    private string ExternalAdapterPath(string deviceId)
    {
        foreach (string className in new[] { ExternalPortClass, WiFiPortClass })
        {
            using ManagementObject? port = WmiSession.First(Scope, $"SELECT * FROM {className} WHERE DeviceID = '{WmiSession.EscapeWql(deviceId)}'");
            if (port is not null)
            {
                return port.Path.Path;
            }
        }

        throw new HyperVServiceException("The physical network adapter does not exist.");
    }

    /// <summary>
    /// Gets the WMI path of the host computer system. A host port of a switch points to it.
    /// </summary>
    /// <returns>The WMI path.</returns>
    private string HostSystemPath()
    {
        foreach (ManagementObject system in WmiSession.Query(Scope, "SELECT * FROM Msvm_ComputerSystem"))
        {
            using (system)
            {
                // Virtual machines have a GUID name. The host has its computer name.
                if (system["Name"] is string name && !Guid.TryParse(name, out _))
                {
                    return system.Path.Path;
                }
            }
        }

        throw new HyperVServiceException("The host computer system was not found.");
    }

    /// <summary>
    /// Runs an operation on a background thread and changes WMI errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="what">What the operation does, for the error text. For example "read the virtual switches".</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result of the operation.</returns>
    private Task<T> Run<T>(string what, Func<T> operation, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            try
            {
                return operation();
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                throw new HyperVServiceException($"Cannot {what} on {HostDisplayName}: {ex.Message}", ex);
            }
        }, cancellationToken);

    /// <summary>
    /// Runs an operation without a result. See <see cref="Run{T}"/>.
    /// </summary>
    /// <param name="what">What the operation does, for the error text.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    private Task Run(string what, Action operation, CancellationToken cancellationToken) =>
        Run<bool>(what, () =>
        {
            operation();
            return true;
        }, cancellationToken);

    /// <summary>
    /// The role of one switch port.
    /// </summary>
    private enum PortRole
    {
        /// <summary>A port that this editor does not manage.</summary>
        Other,

        /// <summary>The port to a physical adapter.</summary>
        External,

        /// <summary>The port to the host (the management OS).</summary>
        Host,
    }
}
