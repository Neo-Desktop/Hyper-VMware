using HyperVmware.Services;
using HyperVmware.Services.Performance;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the performance services.
/// </summary>
public partial class App
{
    private static readonly Dictionary<HostConnection, IVmPerformanceService> PerformanceServices = new();

    /// <summary>
    /// Gets the performance service for a host. With --demo on the command line, the service is
    /// <see cref="DemoVmPerformanceService"/>, which gives sample values.
    /// For a real host, each connection keeps its service, because the service keeps its WMI connections and paths.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVmPerformanceService GetPerformanceService(HostConnection connection)
    {
        lock (PerformanceServices)
        {
            if (!PerformanceServices.TryGetValue(connection, out IVmPerformanceService? service))
            {
                service = IsDemo ? new DemoVmPerformanceService() : new WmiVmPerformanceService(connection);
                PerformanceServices[connection] = service;
            }

            return service;
        }
    }
}
