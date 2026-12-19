namespace HyperVmware.Networking;

/// <summary>
/// The type of a Hyper-V virtual switch. The comments give the equivalent VMware network type.
/// </summary>
public enum SwitchType
{
    /// <summary>VMware "Bridged". The switch connects to a physical network adapter.</summary>
    External,

    /// <summary>VMware "NAT". An internal switch with a host address and a Windows NAT object.</summary>
    Nat,

    /// <summary>VMware "Host-only". The switch connects the virtual machines and the host.</summary>
    Internal,

    /// <summary>VMware "LAN segment". The switch connects only the virtual machines.</summary>
    Private,
}

/// <summary>
/// The bandwidth reservation mode of a switch. You can set this mode only when you make the switch.
/// The values are the values of the WMI property BandwidthReservationMode.
/// </summary>
public enum BandwidthMode
{
    /// <summary>Hyper-V selects the mode.</summary>
    Default = 0,

    /// <summary>The minimum bandwidth is a relative weight.</summary>
    Weight = 1,

    /// <summary>The minimum bandwidth is a number of bits each second.</summary>
    Absolute = 2,

    /// <summary>The switch does not reserve bandwidth.</summary>
    None = 3,
}

/// <summary>
/// The transport protocol of a NAT port forwarding rule.
/// The values are the IANA protocol numbers that MSFT_NetNatStaticMapping uses.
/// </summary>
public enum ForwardProtocol
{
    /// <summary>TCP.</summary>
    Tcp = 6,

    /// <summary>UDP.</summary>
    Udp = 17,
}

/// <summary>
/// The load balancing algorithm of a Switch Embedded Teaming (SET) team. The values are the values of the WMI property
/// Msvm_VirtualEthernetSwitchNicTeamingSettingData.LoadBalancingAlgorithm, which uses the NetLbfo numbers.
/// </summary>
public enum TeamLoadBalancing
{
    /// <summary>Each virtual switch port uses one team member.</summary>
    HyperVPort = 4,

    /// <summary>The team moves the traffic flows between the members by their load. The Hyper-V default.</summary>
    Dynamic = 5,
}
