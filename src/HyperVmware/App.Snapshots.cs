using HyperVmware.Services;
using HyperVmware.Services.Snapshots;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the checkpoint (snapshot) service.
/// </summary>
public partial class App
{
    private static readonly Lazy<DemoSnapshotService> DemoSnapshots = new(() => WatchReplacedState(new DemoSnapshotService()));
    private static readonly HostServiceCache<ISnapshotService> SnapshotServices = new(c => WatchReplacedState(new WmiSnapshotService(c)));

    /// <summary>
    /// Gets the checkpoint service for a host. With --demo on the command line, the service is one shared
    /// <see cref="DemoSnapshotService"/>, so that the sample checkpoints stay while the application runs.
    /// For a real host, the service of the last host is used again, so that it does not connect each time.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static ISnapshotService GetSnapshotService(HostConnection connection) =>
        IsDemo ? DemoSnapshots.Value : SnapshotServices.Get(connection);
}
