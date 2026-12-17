using HyperVmware.Services;
using HyperVmware.Services.Snapshots;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the checkpoint (snapshot) service.
/// </summary>
public partial class App
{
    private static readonly Lazy<DemoSnapshotService> DemoSnapshots = new(() => new DemoSnapshotService());
    private static (HostConnection Connection, ISnapshotService Service)? _lastSnapshotService;

    /// <summary>
    /// Gets the checkpoint service for a host. With --demo on the command line, the service is one shared
    /// <see cref="DemoSnapshotService"/>, so that the sample checkpoints stay while the application runs.
    /// For a real host, the service of the last host is used again, so that it does not connect each time.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static ISnapshotService GetSnapshotService(HostConnection connection)
    {
        if (IsDemo)
        {
            return DemoSnapshots.Value;
        }

        if (_lastSnapshotService is { } last && last.Connection == connection)
        {
            return last.Service;
        }

        var service = new WmiSnapshotService(connection);
        _lastSnapshotService = (connection, service);
        return service;
    }
}
