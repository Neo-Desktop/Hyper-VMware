using HyperVmware.Services;

namespace HyperVmware.Displays;

/// <summary>
/// The kind of Remote Desktop session to a virtual machine.
/// </summary>
public enum RdpSessionKind
{
    /// <summary>
    /// The basic Virtual Machine Connection session: the Hyper-V host sends the video of the virtual display.
    /// It works with each guest, also before the guest operating system starts. It has one monitor.
    /// </summary>
    Basic,

    /// <summary>
    /// The enhanced Virtual Machine Connection session: Remote Desktop over VMBus to the Remote Desktop
    /// server of the guest. It needs a guest that supports it. It supports more than one monitor and RemoteApp.
    /// </summary>
    Enhanced,

    /// <summary>
    /// A usual Remote Desktop connection to the network address of the guest, on TCP port 3389.
    /// </summary>
    GuestNetwork,
}

/// <summary>
/// The address and the protocol settings for a Remote Desktop connection to a virtual machine.
/// </summary>
/// <param name="Kind">The kind of session.</param>
/// <param name="Server">The server name or address.</param>
/// <param name="Port">The TCP port.</param>
/// <param name="Pcb">The pre-connection blob, or null for a usual connection.</param>
/// <param name="AuthenticationServiceClass">The Kerberos service class, or null for the default ("TERMSRV").</param>
/// <param name="NegotiateSecurityLayer">True to negotiate the security layer. The Hyper-V console needs false.</param>
/// <param name="UsesHostCredentials">True when the connection uses the credentials of the Hyper-V host.</param>
public sealed record RdpEndpoint(
    RdpSessionKind Kind,
    string Server,
    int Port,
    string? Pcb,
    string? AuthenticationServiceClass,
    bool NegotiateSecurityLayer,
    bool UsesHostCredentials)
{
    /// <summary>The TCP port of the Hyper-V Virtual Machine Management service console.</summary>
    public const int VmConnectPort = 2179;

    /// <summary>The usual Remote Desktop TCP port.</summary>
    public const int RemoteDesktopPort = 3389;

    /// <summary>The Kerberos service class of the Hyper-V console.</summary>
    public const string VmConnectServiceClass = "Microsoft Virtual Console Service";

    /// <summary>The text that VMConnect.exe adds to the pre-connection blob for an enhanced session.</summary>
    public const string EnhancedModeSuffix = ";EnhancedMode=1";

    /// <summary>True when the session can show more than one monitor and RemoteApp windows.</summary>
    public bool SupportsRemoteDesktopFeatures => Kind != RdpSessionKind.Basic;

    /// <summary>
    /// Makes the endpoint for a Virtual Machine Connection session through the Hyper-V host.
    /// These are the same settings as VMConnect.exe uses.
    /// </summary>
    /// <param name="connection">The Hyper-V host.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="enhanced">True for an enhanced session, false for a basic session.</param>
    /// <returns>The endpoint.</returns>
    public static RdpEndpoint VmConnect(HostConnection connection, string vmId, bool enhanced)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vmId);
        return new RdpEndpoint(
            enhanced ? RdpSessionKind.Enhanced : RdpSessionKind.Basic,
            connection.IsLocal ? "localhost" : connection.Host,
            VmConnectPort,
            enhanced ? vmId + EnhancedModeSuffix : vmId,
            VmConnectServiceClass,
            NegotiateSecurityLayer: false,
            UsesHostCredentials: true);
    }

    /// <summary>
    /// Makes the endpoint for a usual Remote Desktop connection to the network address of the guest.
    /// The guest asks for its own credentials.
    /// </summary>
    /// <param name="address">The IPv4 address, IPv6 address or name of the guest.</param>
    /// <param name="port">The TCP port.</param>
    /// <returns>The endpoint.</returns>
    public static RdpEndpoint GuestNetwork(string address, int port = RemoteDesktopPort)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        return new RdpEndpoint(
            RdpSessionKind.GuestNetwork,
            address.Trim(),
            port,
            Pcb: null,
            AuthenticationServiceClass: null,
            NegotiateSecurityLayer: true,
            UsesHostCredentials: false);
    }
}
