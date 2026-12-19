using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Reads and writes the AutoProtect settings of each virtual machine.
/// </summary>
public interface IAutoProtectStore
{
    /// <summary>
    /// Reads the settings of a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings, or <see cref="AutoProtectSettings.Off"/> when there are none.</returns>
    AutoProtectSettings Load(string host, string vmId);

    /// <summary>
    /// Writes the settings of a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>True when the settings are kept.</returns>
    bool Save(string host, string vmId, AutoProtectSettings settings);
}

/// <summary>
/// Keeps the AutoProtect settings of each virtual machine as JSON files. The folder is
/// %LOCALAPPDATA%\HyperVmware\AutoProtect\&lt;host&gt;\&lt;vm id&gt;.json.
/// </summary>
public sealed class AutoProtectStore : VmJsonFileStore<AutoProtectSettings>, IAutoProtectStore
{
    /// <summary>
    /// Makes a store in the default folder of the current user.
    /// </summary>
    public AutoProtectStore()
        : this(DefaultRoot("AutoProtect"))
    {
    }

    /// <summary>
    /// Makes a store in a specified folder.
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    public AutoProtectStore(string root)
        : base(root)
    {
    }
}

/// <summary>
/// Keeps the AutoProtect settings in memory. Demo mode and the unit tests use it.
/// </summary>
public sealed class MemoryAutoProtectStore : IAutoProtectStore
{
    private readonly Dictionary<string, AutoProtectSettings> _items = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    /// <inheritdoc />
    public AutoProtectSettings Load(string host, string vmId)
    {
        lock (_lock)
        {
            return _items.TryGetValue(Key(host, vmId), out AutoProtectSettings? settings) ? settings : AutoProtectSettings.Off;
        }
    }

    /// <inheritdoc />
    public bool Save(string host, string vmId, AutoProtectSettings settings)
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
    private static string Key(string host, string vmId) => $"{host.ToLowerInvariant()}|{vmId.ToUpperInvariant()}";
}
