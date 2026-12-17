using System.Net;

namespace HyperVmware.Usb.Tests;

/// <summary>
/// Tests for <see cref="HostAddressSelector"/>.
/// </summary>
public sealed class HostAddressSelectorTests
{
    private static readonly HostInterfaceAddress Lan = new(IPAddress.Parse("192.168.1.20"), 24, "Ethernet");
    private static readonly HostInterfaceAddress DefaultSwitch = new(IPAddress.Parse("172.20.48.1"), 20, "vEthernet (Default Switch)");
    private static readonly HostInterfaceAddress Internal = new(IPAddress.Parse("10.10.0.1"), 24, "vEthernet (Internal)");
    private static readonly HostInterfaceAddress LinkLocal = new(IPAddress.Parse("169.254.10.1"), 16, "Ethernet 2");
    private static readonly HostInterfaceAddress Loopback = new(IPAddress.Loopback, 8, "Loopback");
    private static readonly HostInterfaceAddress V6 = new(IPAddress.Parse("2001:db8::20"), 64, "Ethernet");

    /// <summary>Checks that the adapter in the subnet of the guest comes first.</summary>
    [Fact]
    public void SubnetMatchWins()
    {
        var ranked = HostAddressSelector.Rank([Lan, DefaultSwitch, Internal], [IPAddress.Parse("10.10.0.55")]);
        Assert.Equal([Internal, DefaultSwitch, Lan], ranked);
    }

    /// <summary>Checks that a /20 prefix matches an address in the upper part of the subnet.</summary>
    [Fact]
    public void PartialBytePrefix()
    {
        Assert.True(DefaultSwitch.Contains(IPAddress.Parse("172.20.63.200")));
        Assert.False(DefaultSwitch.Contains(IPAddress.Parse("172.20.64.1")));
    }

    /// <summary>Checks the order without guest addresses, and that unusable addresses are removed.</summary>
    [Fact]
    public void NoGuestAddresses()
    {
        var ranked = HostAddressSelector.Rank([V6, Loopback, LinkLocal, Lan, DefaultSwitch, Lan], []);
        Assert.Equal([DefaultSwitch, Lan, V6], ranked);
    }

    /// <summary>Checks that an IPv6 guest address matches an IPv6 host subnet.</summary>
    [Fact]
    public void Ipv6Match()
    {
        var ranked = HostAddressSelector.Rank([Lan, V6], [IPAddress.Parse("2001:db8::99")]);
        Assert.Equal(V6, ranked[0]);
    }
}
