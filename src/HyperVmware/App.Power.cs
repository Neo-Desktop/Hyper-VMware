using HyperVmware.Services;
using HyperVmware.Services.Power;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the power service.
/// </summary>
public partial class App
{
    private static readonly HostServiceCache<IVmPowerService> PowerServices = new(c => new WmiVmPowerService(c));

    /// <summary>
    /// Gets the power service for a host. With --demo on the command line, the service is
    /// <see cref="DemoVmPowerService"/>, which changes only the sample states.
    /// For a real host, the service of the last host is used again, so that it does not connect each time.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVmPowerService GetPowerService(HostConnection connection) =>
        IsDemo ? new DemoVmPowerService(host: connection) : PowerServices.Get(connection);
}
