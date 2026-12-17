using System.Text.Json;
using System.Text.Json.Serialization;

namespace HyperVmware.Sharing;

/// <summary>
/// Keeps the sharing settings of the virtual machines of one host in a JSON file.
/// </summary>
/// <remarks>
/// The file is in the profile of the user, because each user of the application has their own settings.
/// The store reads the file one time and keeps the data in memory. Each change writes the full file
/// to a temporary file first, then replaces the old file. Thus, a crash does not leave a damaged file.
/// </remarks>
public sealed class SharingSettingsStore
{
    private readonly string _path;
    private readonly object _lock = new();
    private Dictionary<Guid, VmSharingSettings>? _settings;

    /// <summary>
    /// Makes a store for one host.
    /// </summary>
    /// <param name="directory">The folder of the settings files.</param>
    /// <param name="hostName">The host name. Each host has its own file.</param>
    public SharingSettingsStore(string directory, string hostName)
    {
        _path = Path.Combine(directory, $"sharing-{FileKey(hostName)}.json");
    }

    /// <summary>The full path of the settings file.</summary>
    public string FilePath => _path;

    /// <summary>Occurs after the settings of a virtual machine change. The argument is the virtual machine GUID.</summary>
    public event EventHandler<Guid>? Changed;

    /// <summary>
    /// Gets the settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings, or <see cref="VmSharingSettings.Default"/> when the virtual machine has none.</returns>
    public VmSharingSettings Get(Guid vmId)
    {
        lock (_lock)
        {
            return Load().GetValueOrDefault(vmId) ?? VmSharingSettings.Default;
        }
    }

    /// <summary>
    /// Gives the GUIDs of all virtual machines that have settings.
    /// </summary>
    /// <returns>The GUIDs.</returns>
    public IReadOnlyList<Guid> GetVmIds()
    {
        lock (_lock)
        {
            return Load().Keys.ToList();
        }
    }

    /// <summary>
    /// Saves the settings of a virtual machine. Default settings remove the entry.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The new settings.</param>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Set(Guid vmId, VmSharingSettings settings)
    {
        lock (_lock)
        {
            Dictionary<Guid, VmSharingSettings> all = Load();
            if (settings.Equals(VmSharingSettings.Default))
            {
                if (!all.Remove(vmId))
                {
                    return;
                }
            }
            else if (all.TryGetValue(vmId, out VmSharingSettings? old) && old.Equals(settings))
            {
                return;
            }
            else
            {
                all[vmId] = settings;
            }

            Save(all);
        }

        Changed?.Invoke(this, vmId);
    }

    /// <summary>
    /// Reads the file at the first call. A missing or damaged file gives an empty list.
    /// </summary>
    /// <returns>The settings of all virtual machines. Call this only while the lock is held.</returns>
    private Dictionary<Guid, VmSharingSettings> Load()
    {
        if (_settings is not null)
        {
            return _settings;
        }

        try
        {
            using FileStream stream = File.OpenRead(_path);
            _settings = JsonSerializer.Deserialize(stream, SharingJsonContext.Default.DictionaryGuidVmSharingSettings) ?? new();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            _settings = new();
        }

        return _settings;
    }

    /// <summary>
    /// Writes all settings to the file through a temporary file.
    /// </summary>
    /// <param name="all">The settings of all virtual machines.</param>
    private void Save(Dictionary<Guid, VmSharingSettings> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            JsonSerializer.Serialize(stream, all, SharingJsonContext.Default.DictionaryGuidVmSharingSettings);
        }

        File.Move(temporary, _path, overwrite: true);
    }

    /// <summary>
    /// Makes a file name part from a host name. Characters that are not letters, digits, '-' or '.' change to '_'.
    /// </summary>
    /// <param name="hostName">The host name.</param>
    /// <returns>The file name part, in lowercase.</returns>
    private static string FileKey(string hostName)
    {
        string name = string.IsNullOrWhiteSpace(hostName) || hostName == "." ? "localhost" : hostName.Trim();
        return string.Create(name.Length, name, static (span, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char c = char.ToLowerInvariant(source[i]);
                span[i] = char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_';
            }
        });
    }
}

/// <summary>
/// The System.Text.Json source generator context for the sharing types. It avoids reflection at run time.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Dictionary<Guid, VmSharingSettings>))]
internal sealed partial class SharingJsonContext : JsonSerializerContext
{
}
