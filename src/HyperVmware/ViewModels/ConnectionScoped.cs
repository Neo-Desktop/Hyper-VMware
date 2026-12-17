using HyperVmware.Services;

namespace HyperVmware.ViewModels;

/// <summary>
/// Keeps one service for the current host connection. When the connection changes, the next call makes a new service.
/// </summary>
/// <typeparam name="T">The service type.</typeparam>
public sealed class ConnectionScoped<T>
    where T : class
{
    private readonly Func<HostConnection, T> _factory;
    private T? _service;
    private HostConnection? _connection;

    /// <summary>
    /// Makes the holder.
    /// </summary>
    /// <param name="factory">Makes a service for a connection.</param>
    public ConnectionScoped(Func<HostConnection, T> factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Gets the service for a connection.
    /// </summary>
    /// <param name="connection">The current connection.</param>
    /// <returns>The service. It is the same object while the connection stays the same.</returns>
    public T Get(HostConnection connection)
    {
        if (_service is null || !Equals(_connection, connection))
        {
            (_service as IDisposable)?.Dispose();
            _service = _factory(connection);
            _connection = connection;
        }

        return _service;
    }
}
