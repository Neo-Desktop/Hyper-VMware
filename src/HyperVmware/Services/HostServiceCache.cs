namespace HyperVmware.Services;

/// <summary>
/// Keeps the service of the last host, so that a command on the same host does not connect again.
/// The power service and the snapshot service use one cache each.
/// </summary>
/// <typeparam name="TService">The service type.</typeparam>
public sealed class HostServiceCache<TService>
    where TService : class
{
    private readonly Func<HostConnection, TService> _create;
    private readonly object _lock = new();
    private (HostConnection Connection, TService Service)? _last;

    /// <summary>
    /// Makes the cache.
    /// </summary>
    /// <param name="create">Makes a new service for a host.</param>
    public HostServiceCache(Func<HostConnection, TService> create)
    {
        _create = create;
    }

    /// <summary>
    /// Gives the service for a host: the kept service when the host is the same as the last host, or else a new service.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public TService Get(HostConnection connection)
    {
        lock (_lock)
        {
            if (_last is { } last && last.Connection == connection)
            {
                return last.Service;
            }

            TService service = _create(connection);
            _last = (connection, service);
            return service;
        }
    }
}
