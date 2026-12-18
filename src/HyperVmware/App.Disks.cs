using HyperVmware.Services;
using HyperVmware.Services.Disks;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the disk utilities service.
/// </summary>
public partial class App
{
    /// <summary>The demo disk service. It is shared, so that the demo changes stay while the application runs.</summary>
    private static readonly Lazy<DemoVirtualDiskService> DemoDisks = new(() => new DemoVirtualDiskService());

    private static (HostConnection Connection, IVirtualDiskService Service)? _lastDiskService;

    /// <summary>
    /// Gets the disk utilities service for a host. With --demo on the command line, the service is
    /// <see cref="DemoVirtualDiskService"/>, which changes only sample data.
    /// For a real host, the service of the last host is used again, so that it does not connect each time
    /// and it keeps the drive letters of the disks that it mounted.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVirtualDiskService GetDiskService(HostConnection connection)
    {
        if (IsDemo)
        {
            return DemoDisks.Value;
        }

        if (_lastDiskService is { } last && last.Connection == connection)
        {
            return last.Service;
        }

        var service = new WmiVirtualDiskService(connection);
        _lastDiskService = (connection, service);
        return service;
    }
}
