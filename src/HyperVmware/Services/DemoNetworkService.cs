using HyperVmware.Networking;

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
        new("Microsoft:{6E1D2B11-0000-4000-8000-000000000003}", "Intel(R) Wi-Fi 6E AX211 160MHz", true),
    };

    /// <inheritdoc />
    public override string HostDisplayName => "demo-host";

    /// <inheritdoc />
    public override Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public override Task<IReadOnlyList<VirtualSwitch>> GetSwitchesAsync(CancellationToken cancellationToken = default)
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
    protected override Task CreateCoreAsync(VirtualSwitch definition, CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            s_switches ??= CreateSamples();
            s_switches.Add(Complete(definition with { Id = Guid.NewGuid().ToString().ToUpperInvariant() }));
        }

        return Task.CompletedTask;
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
    /// values that do not apply to the switch type, as a real host does.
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
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B03",
                Name = "Host-only Lab",
                Type = SwitchType.Internal,
                Subnet = labSubnet,
                ManagementVlanId = 20,
            },
            new()
            {
                Id = "2F1A6C3E-1B7D-4E8A-9C11-5D2E7F0A1B04",
                Name = "Isolated Segment",
                Type = SwitchType.Private,
                AllowManagementOS = false,
            },
        };
    }
}
