using System.Runtime.Versioning;
using HyperVmware.Services;

namespace HyperVmware.Consoles;

/// <summary>
/// Makes a console for a virtual machine.
/// </summary>
public interface IConsoleFactory
{
    /// <summary>
    /// Makes a console. The console is not connected.
    /// </summary>
    /// <param name="service">The connected hypervisor service.</param>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    /// <returns>The console.</returns>
    VmConsoleBase Create(IHyperVService service, HostConnection connection, string vmId, string vmName);

    /// <summary>True when the factory can make Unity mode sessions.</summary>
    bool SupportsUnity => false;

    /// <summary>
    /// Makes a Unity mode session. The session is not connected.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The virtual machine display name.</param>
    /// <returns>The session, or null when Unity mode is not available.</returns>
    SeamlessSession? CreateUnity(HostConnection connection, string vmId, string vmName) => null;
}

/// <summary>
/// Makes snapshot (thumbnail) consoles. The demo mode uses this factory.
/// </summary>
public sealed class ThumbnailConsoleFactory : IConsoleFactory
{
    /// <inheritdoc />
    public VmConsoleBase Create(IHyperVService service, HostConnection connection, string vmId, string vmName)
        => new ThumbnailVmConsole(service, vmId, vmName);
}

/// <summary>
/// Makes Remote Desktop consoles. When the Remote Desktop control is not available,
/// the factory makes a snapshot console.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RdpConsoleFactory : IConsoleFactory
{
    /// <inheritdoc />
    public VmConsoleBase Create(IHyperVService service, HostConnection connection, string vmId, string vmName)
    {
        return RdpVmConsole.IsAvailable
            ? new RdpVmConsole(connection, vmId, vmName)
            : new ThumbnailVmConsole(service, vmId, vmName);
    }

    /// <inheritdoc />
    public bool SupportsUnity => RdpVmConsole.IsAvailable;

    /// <inheritdoc />
    public SeamlessSession? CreateUnity(HostConnection connection, string vmId, string vmName)
        => RdpVmConsole.IsAvailable ? new SeamlessSession(connection, vmId, vmName) : null;
}
