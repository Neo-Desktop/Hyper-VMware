namespace HyperVmware.Services;

/// <summary>
/// Reads and writes one settings record for each virtual machine.
/// </summary>
/// <typeparam name="T">The settings type. A new instance holds the default settings.</typeparam>
public interface IVmStore<T>
    where T : class, new()
{
    /// <summary>
    /// Reads the settings of a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings, or the default settings when there are none.</returns>
    T Load(string host, string vmId);

    /// <summary>
    /// Writes the settings of a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>True when the settings are kept.</returns>
    bool Save(string host, string vmId, T settings);
}

/// <summary>
/// Keeps the settings in memory. Demo mode and the unit tests use it.
/// </summary>
/// <typeparam name="T">The settings type. A new instance holds the default settings.</typeparam>
public class MemoryVmStore<T> : IVmStore<T>
    where T : class, new()
{
    private readonly Dictionary<string, T> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    /// <inheritdoc />
    public T Load(string host, string vmId)
    {
        lock (_lock)
        {
            return _items.TryGetValue(Key(host, vmId), out T? settings) ? settings : new T();
        }
    }

    /// <inheritdoc />
    public bool Save(string host, string vmId, T settings)
    {
        lock (_lock)
        {
            _items[Key(host, vmId)] = settings;
            return true;
        }
    }

    /// <summary>
    /// Makes the dictionary key for a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The key "host|GUID".</returns>
    private static string Key(string host, string vmId) => $"{host}|{vmId}";
}
