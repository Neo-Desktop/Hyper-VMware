using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.Services;

/// <summary>
/// Gives sample virtual switches and keeps changes in memory. Use this service to run the network
/// editor on a computer that does not have Hyper-V. Start the application with --demo to use it.
/// </summary>
public sealed class DemoNetworkService : NetworkServiceBase
{
    private static readonly object Gate = new();

    // The switches are static, so that changes stay while the application runs, also when the editor closes.
    private static List<VirtualSwitch>? s_switches;

    private static readonly PhysicalAdapter[] Adapters =
    {
        new("Microsoft:{6E1D2B11-0000-4000-8000-000000000001}", "Intel(R) Ethernet Controller I225-V", false),
        new("Microsoft:{6E1D2B11-0000-4000-8000-000000000002}", "Realtek PCIe 2.5GbE Family Controller", false),
        new("Microsoft:{6E1D2B11-0000-4000-8000-000000000004}", "Mellanox ConnectX-4 Lx Ethernet Adapter #1", false),
        new("Microsoft:{6E1D2B11-0000-4000-8000-000000000005}", "Mellanox ConnectX-4 Lx Ethernet Adapter #2", false),
        new("Microsoft:{6E1D2B11-0000-4000-8000-000000000003}", "Intel(R) Wi-Fi 6E AX211 160MHz", true),
    };

    /// <summary>The extensions that Windows binds to each new switch, in the Windows order.</summary>
    private static readonly SwitchExtension[] DefaultExtensions =
    {
        new("E7C3B2F0-F3C5-48DF-AF2B-10FED6D72E7A", "Microsoft Windows Filtering Platform", "Microsoft", "10.0", SwitchExtensionKind.Filter, true),
        new("EA24CD6C-D17A-4348-9190-09F0D5BE83DD", "Microsoft NDIS Capture", "Microsoft", "10.0", SwitchExtensionKind.Capture, false),
        new("F74F241B-440F-4433-BB28-00F89EAD20D8", "Microsoft Azure VFP Switch Extension", "Microsoft", "10.0", SwitchExtensionKind.Forwarding, false),
    };

    private static MacAddressRange s_macRange = new("00155D0A6400", "00155D0A64FF");

    /// <summary>
    /// Makes the demo service. Its DHCP settings stay in memory.
    /// </summary>
    public DemoNetworkService()
        : base(new MemoryDhcpConfigStore())
    {
        // VMware gives DHCP to its NAT network by default. The sample NAT network does the same.
        Ipv4Subnet.TryParseCidr("192.168.100.1/24", out Ipv4Subnet natSubnet);
        const string natId = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B02";
        DhcpScopeSettings natDhcp = DhcpScopeSettings.DefaultFor(natSubnet, isNat: true) with
        {
            Reservations = new[] { new DhcpReservation("00155D01A0C0", natSubnet.Network + 10, "ubuntu-dev") },
        };
        MemoryDhcpConfigStore.SeedOnce(new DhcpServiceConfig().WithScope(natId, new DhcpScopeConfig(natId, "NAT Network", natSubnet, natDhcp)));
    }

    /// <inheritdoc />
    public override string HostDisplayName => "demo-host";

    /// <inheritdoc />
    public override Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    protected override Task<IReadOnlyList<VirtualSwitch>> ReadSwitchesCoreAsync(CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            s_switches ??= CreateSamples();
            IReadOnlyList<VirtualSwitch> copy = s_switches
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            return Task.FromResult(copy);
        }
    }

    /// <inheritdoc />
    public override Task<IReadOnlyList<PhysicalAdapter>> GetPhysicalAdaptersAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PhysicalAdapter>>(Adapters);

    /// <inheritdoc />
    public override Task<NetworkCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(NetworkCapabilities.All);

    /// <inheritdoc />
    public override Task<MacAddressRange> GetMacAddressRangeAsync(CancellationToken cancellationToken = default)
    {
        lock (Gate)
        {
            return Task.FromResult(s_macRange);
        }
    }

    /// <inheritdoc />
    protected override Task SetMacAddressRangeCoreAsync(MacAddressRange range, CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            s_macRange = range;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task<string> CreateCoreAsync(VirtualSwitch definition, CancellationToken cancellationToken)
    {
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        lock (Gate)
        {
            s_switches ??= CreateSamples();
            s_switches.Add(Complete(definition with { Id = id, Extensions = DefaultExtensions }));
        }

        return Task.FromResult(id);
    }

    /// <inheritdoc />
    protected override Task UpdateCoreAsync(
        VirtualSwitch original, VirtualSwitch updated, SwitchChanges changes, CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            s_switches ??= CreateSamples();
            int index = s_switches.FindIndex(s => s.Id == original.Id);
            if (index < 0)
            {
                throw new HyperVServiceException($"Switch \"{original.Name}\" does not exist.");
            }

            s_switches[index] = Complete(updated);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task RemoveCoreAsync(VirtualSwitch existing, CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            s_switches?.RemoveAll(s => s.Id == existing.Id);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Fills the values that the host gives: the adapter name and the NAT name. The method also removes the
    /// values that do not apply to the switch type, as a real host does. The DHCP settings are not part of the
    /// switch: the base class keeps them in the DHCP store.
    /// </summary>
    /// <param name="definition">The switch.</param>
    /// <returns>The switch as the host would show it.</returns>
    private static VirtualSwitch Complete(VirtualSwitch definition)
    {
        bool external = definition.Type == SwitchType.External;
        bool nat = definition.Type == SwitchType.Nat;
        return definition with
        {
            ExternalAdapterName = external ? Adapters.FirstOrDefault(a => a.Id == definition.ExternalAdapterId)?.Name : null,
            ExternalAdapterId = external ? definition.ExternalAdapterId : null,
            EmbeddedTeaming = external && definition.EmbeddedTeaming,
            TeamAdapterIds = external && definition.EmbeddedTeaming ? definition.TeamAdapterIds.ToList() : Array.Empty<string>(),
            Extensions = definition.Extensions.ToList(),
            Dhcp = null,
            AllowManagementOS = definition.HasHostAdapter,
            Subnet = definition.HasHostAdapter ? definition.Subnet : null,
            ManagementVlanId = definition.HasHostAdapter ? definition.ManagementVlanId : null,
            NatName = nat ? definition.NatName ?? definition.Name : null,
            PortForwards = nat ? definition.PortForwards.ToList() : Array.Empty<PortForward>(),
        };
    }

    /// <summary>
    /// Makes the sample switches: one of each type, and the Windows Default Switch.
    /// </summary>
    /// <returns>The sample switches.</returns>
    private static List<VirtualSwitch> CreateSamples()
    {
        Ipv4Subnet.TryParseCidr("172.27.96.1/20", out Ipv4Subnet defaultSubnet);
        Ipv4Subnet.TryParseCidr("192.168.100.1/24", out Ipv4Subnet natSubnet);
        Ipv4Subnet.TryParseCidr("10.10.0.1/24", out Ipv4Subnet labSubnet);

        return new List<VirtualSwitch>
        {
            new()
            {
                Id = VirtualSwitch.DefaultSwitchId,
                Name = "Default Switch",
                Type = SwitchType.Internal,
                Subnet = defaultSubnet,
                Extensions = DefaultExtensions,
                Notes = "Windows makes this switch. It gives NAT and DHCP to the virtual machines.",
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B01",
                Name = "External LAN",
                Type = SwitchType.External,
                ExternalAdapterId = Adapters[0].Id,
                ExternalAdapterName = Adapters[0].Name,
                AllowManagementOS = true,
                Extensions = DefaultExtensions,
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B05",
                Name = "Storage Team",
                Type = SwitchType.External,
                ExternalAdapterId = Adapters[2].Id,
                ExternalAdapterName = Adapters[2].Name,
                EmbeddedTeaming = true,
                TeamAdapterIds = new[] { Adapters[3].Id },
                LoadBalancing = TeamLoadBalancing.HyperVPort,
                AllowManagementOS = true,
                Extensions = DefaultExtensions,
                Notes = "Switch Embedded Teaming with two 25 GbE adapters.",
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B02",
                Name = "NAT Network",
                Type = SwitchType.Nat,
                Subnet = natSubnet,
                NatName = "NAT Network",
                PortForwards = new[]
                {
                    new PortForward(ForwardProtocol.Tcp, 2222, "192.168.100.10", 22, "SSH to Ubuntu 24.04 Dev"),
                    new PortForward(ForwardProtocol.Tcp, 8080, "192.168.100.20", 80, "Web test"),
                },
                Extensions = DefaultExtensions,
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B03",
                Name = "Host-only Lab",
                Type = SwitchType.Internal,
                Subnet = labSubnet,
                ManagementVlanId = 20,
                Extensions = DefaultExtensions,
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B04",
                Name = "Isolated Segment",
                Type = SwitchType.Private,
                AllowManagementOS = false,
                Extensions = DefaultExtensions,
            },
        };
    }
}
