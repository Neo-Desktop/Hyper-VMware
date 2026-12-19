namespace HyperVmware.Networking;

/// <summary>
/// The configuration of one Hyper-V virtual switch, in the form that the network editor uses.
/// </summary>
public sealed record VirtualSwitch
{
    /// <summary>The identifier of the Default Switch that Windows makes. You cannot change this switch.</summary>
    public const string DefaultSwitchId = "C08CB7B8-9B3C-408E-8E30-5E16A3AEB444";

    /// <summary>The switch GUID. Empty for a switch that does not exist yet.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>The switch name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The switch type.</summary>
    public SwitchType Type { get; init; } = SwitchType.Internal;

    /// <summary>The identifier of the physical adapter for an external switch. Null for other types.</summary>
    public string? ExternalAdapterId { get; init; }

    /// <summary>The display name of the physical adapter for an external switch. Null for other types.</summary>
    public string? ExternalAdapterName { get; init; }

    /// <summary>
    /// True when the host has a virtual adapter on the switch. This is always true for the
    /// internal and NAT types and always false for the private type.
    /// </summary>
    public bool AllowManagementOS { get; init; } = true;

    /// <summary>The VLAN ID of the host virtual adapter. Null when the host adapter does not use a VLAN.</summary>
    public int? ManagementVlanId { get; init; }

    /// <summary>
    /// The IPv4 address and prefix of the host virtual adapter. For NAT, the address is the gateway of the
    /// virtual machines. Null when the host adapter does not have a static address.
    /// </summary>
    public Ipv4Subnet? Subnet { get; init; }

    /// <summary>The name of the Windows NAT object. Only for the NAT type.</summary>
    public string? NatName { get; init; }

    /// <summary>The NAT port forwarding rules. Only for the NAT type.</summary>
    public IReadOnlyList<PortForward> PortForwards { get; init; } = Array.Empty<PortForward>();

    /// <summary>True when SR-IOV is on. You can set this only when you make the switch.</summary>
    public bool IovEnabled { get; init; }

    /// <summary>The bandwidth reservation mode. You can set this only when you make the switch.</summary>
    public BandwidthMode BandwidthMode { get; init; }

    /// <summary>The notes text.</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>True when the switch is new and does not exist on the host yet.</summary>
    public bool IsNew => string.IsNullOrEmpty(Id);

    /// <summary>True when this is the Windows Default Switch. The editor cannot change or remove it.</summary>
    public bool IsDefaultSwitch => Id.Equals(DefaultSwitchId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the host has a virtual adapter on the switch, with the rules of the switch type applied.
    /// </summary>
    public bool HasHostAdapter => Type switch
    {
        SwitchType.External => AllowManagementOS,
        SwitchType.Private => false,
        _ => true,
    };

    /// <summary>The name that Windows gives to the host virtual adapter, for example "vEthernet (NAT)".</summary>
    public string HostAdapterName => $"vEthernet ({Name})";
}

/// <summary>
/// One NAT port forwarding rule. Traffic to the host port goes to a port on a virtual machine.
/// </summary>
/// <param name="Protocol">The transport protocol.</param>
/// <param name="ExternalPort">The port on the host.</param>
/// <param name="InternalAddress">The IPv4 address of the virtual machine.</param>
/// <param name="InternalPort">The port on the virtual machine.</param>
/// <param name="Description">An optional description. Windows does not keep it.</param>
public sealed record PortForward(
    ForwardProtocol Protocol,
    int ExternalPort,
    string InternalAddress,
    int InternalPort,
    string Description = "")
{
    /// <summary>
    /// Compares the parts of the rule that Windows keeps. The description is not compared.
    /// </summary>
    /// <param name="other">The other rule.</param>
    /// <returns>True when both rules forward the same traffic.</returns>
    public bool SameRule(PortForward other) =>
        Protocol == other.Protocol
        && ExternalPort == other.ExternalPort
        && InternalPort == other.InternalPort
        && string.Equals(InternalAddress, other.InternalAddress, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// A physical network adapter that an external switch can use.
/// </summary>
/// <param name="Id">The adapter identifier (the WMI DeviceID of Msvm_ExternalEthernetPort).</param>
/// <param name="Name">The adapter description, for example "Intel(R) Ethernet Connection".</param>
/// <param name="IsWireless">True for a Wi-Fi adapter.</param>
public sealed record PhysicalAdapter(string Id, string Name, bool IsWireless);
