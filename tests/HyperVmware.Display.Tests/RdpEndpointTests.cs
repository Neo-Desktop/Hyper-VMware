using HyperVmware.Displays;
using HyperVmware.Services;
using Xunit;

namespace HyperVmware.Display.Tests;

/// <summary>
/// Tests for <see cref="RdpEndpoint"/>.
/// </summary>
public class RdpEndpointTests
{
    private const string VmId = "4A8F2B1C-0D3E-4F5A-9B6C-7D8E9F0A1B2C";

    /// <summary>
    /// Makes sure that a basic session uses the VMConnect settings with the plain virtual machine GUID.
    /// </summary>
    [Fact]
    public void VmConnect_BasicSession()
    {
        RdpEndpoint endpoint = RdpEndpoint.VmConnect(HostConnection.Local, VmId, enhanced: false);

        Assert.Equal(RdpSessionKind.Basic, endpoint.Kind);
        Assert.Equal("localhost", endpoint.Server);
        Assert.Equal(2179, endpoint.Port);
        Assert.Equal(VmId, endpoint.Pcb);
        Assert.Equal("Microsoft Virtual Console Service", endpoint.AuthenticationServiceClass);
        Assert.False(endpoint.NegotiateSecurityLayer);
        Assert.True(endpoint.UsesHostCredentials);
        Assert.False(endpoint.SupportsRemoteDesktopFeatures);
    }

    /// <summary>
    /// Makes sure that an enhanced session adds the VMConnect suffix to the PCB and uses the remote host name.
    /// </summary>
    [Fact]
    public void VmConnect_EnhancedSession()
    {
        RdpEndpoint endpoint = RdpEndpoint.VmConnect(new HostConnection("hv01.example.test", "DOM\\admin", "x"), VmId, enhanced: true);

        Assert.Equal(RdpSessionKind.Enhanced, endpoint.Kind);
        Assert.Equal("hv01.example.test", endpoint.Server);
        Assert.Equal(VmId + ";EnhancedMode=1", endpoint.Pcb);
        Assert.True(endpoint.SupportsRemoteDesktopFeatures);
    }

    /// <summary>
    /// Makes sure that a connection to the guest network address uses the usual Remote Desktop settings.
    /// </summary>
    [Fact]
    public void GuestNetwork_UsesUsualRemoteDesktop()
    {
        RdpEndpoint endpoint = RdpEndpoint.GuestNetwork(" 192.168.1.20 ");

        Assert.Equal(RdpSessionKind.GuestNetwork, endpoint.Kind);
        Assert.Equal("192.168.1.20", endpoint.Server);
        Assert.Equal(3389, endpoint.Port);
        Assert.Null(endpoint.Pcb);
        Assert.Null(endpoint.AuthenticationServiceClass);
        Assert.True(endpoint.NegotiateSecurityLayer);
        Assert.False(endpoint.UsesHostCredentials);
        Assert.True(endpoint.SupportsRemoteDesktopFeatures);
    }

    /// <summary>
    /// Makes sure that the factories reject bad values.
    /// </summary>
    [Fact]
    public void Factories_RejectBadValues()
    {
        Assert.ThrowsAny<ArgumentException>(() => RdpEndpoint.VmConnect(HostConnection.Local, " ", enhanced: false));
        Assert.ThrowsAny<ArgumentException>(() => RdpEndpoint.GuestNetwork(""));
        Assert.ThrowsAny<ArgumentException>(() => RdpEndpoint.GuestNetwork("10.0.0.1", 0));
        Assert.ThrowsAny<ArgumentException>(() => RdpEndpoint.GuestNetwork("10.0.0.1", 65536));
    }
}
