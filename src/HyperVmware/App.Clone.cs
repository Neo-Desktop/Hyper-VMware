using HyperVmware.Services;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the clone service.
/// </summary>
public partial class App
{
    /// <summary>
    /// Makes the clone service for a host. With --demo on the command line,
    /// the service is <see cref="DemoVmCloneService"/>, which does not change the host.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVmCloneService CreateCloneService(HostConnection connection) =>
        IsDemo ? new DemoVmCloneService() : new WmiVmCloneService(connection);
}
