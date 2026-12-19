using HyperVmware.Services;
using HyperVmware.Services.Metering;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the resource metering service.
/// </summary>
public partial class App
{
    private static readonly Lazy<DemoVmMeteringService> DemoMetering = new(() => new DemoVmMeteringService());
    private static readonly HostServiceCache<IVmMeteringService> MeteringServices = new(c => new WmiVmMeteringService(c));

    /// <summary>
    /// Gets the resource metering service for a host. With --demo on the command line, the service is one shared
    /// <see cref="DemoVmMeteringService"/>, so that the demo state stays while the application runs.
    /// For a real host, the service of the last host is used again, so that it does not connect each time.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVmMeteringService GetMeteringService(HostConnection connection) =>
        IsDemo ? DemoMetering.Value : MeteringServices.Get(connection);
}
