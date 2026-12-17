using System.IO;
using System.Text.Json;

namespace HyperVmware.Library;

/// <summary>
/// Reads and writes the library data of a host.
/// </summary>
public interface ILibraryStore
{
    /// <summary>
    /// Reads the library data of a host.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The data, or null when there is no data or the data is not good.</returns>
    LibraryData? Load(string host);

    /// <summary>
    /// Writes the library data of a host. Errors are ignored, because the application can work without the file.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="data">The data.</param>
    void Save(string host, LibraryData data);
}

/// <summary>
/// Keeps the library data in memory only. Demo mode and the tests use this store.
/// </summary>
public sealed class MemoryLibraryStore : ILibraryStore
{
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public LibraryData? Load(string host)
    {
        return _files.TryGetValue(host, out string? json) ? JsonLibraryStore.Deserialize(json) : null;
    }

    /// <inheritdoc />
    public void Save(string host, LibraryData data) => _files[host] = JsonLibraryStore.Serialize(data);
}

/// <summary>
/// Keeps the library data of each host in a JSON file:
/// %LOCALAPPDATA%\HyperVmware\Library\&lt;host&gt;.json.
/// </summary>
/// <remarks>
/// Hyper-V has no place for folders and tags, so the data stays on this computer.
/// The store writes a temporary file first and then replaces the old file, so a crash cannot leave half a file.
/// </remarks>
public sealed class JsonLibraryStore : ILibraryStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _root;

    /// <summary>
    /// Makes a store in the default folder of the current user.
    /// </summary>
    public JsonLibraryStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "Library"))
    {
    }

    /// <summary>
    /// Makes a store in a specified folder.
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    public JsonLibraryStore(string root)
    {
        _root = root;
    }

    /// <inheritdoc />
    public LibraryData? Load(string host)
    {
        try
        {
            string path = PathFor(host);
            return File.Exists(path) ? Deserialize(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Save(string host, LibraryData data)
    {
        try
        {
            string path = PathFor(host);
            Directory.CreateDirectory(_root);
            string temp = path + ".tmp";
            File.WriteAllText(temp, Serialize(data));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Changes library data to JSON text.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <returns>The JSON text.</returns>
    public static string Serialize(LibraryData data) => JsonSerializer.Serialize(data, Options);

    /// <summary>
    /// Reads library data from JSON text.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The data, or null when the text is not good JSON library data.</returns>
    public static LibraryData? Deserialize(string json)
    {
        try
        {
            LibraryData? data = JsonSerializer.Deserialize<LibraryData>(json, Options);
            if (data is null)
            {
                return null;
            }

            // The serializer makes a dictionary that does not ignore case. Copy it to one that does.
            // When two keys are different only in case, the first one stays.
            var entries = new Dictionary<string, LibraryEntry>(StringComparer.OrdinalIgnoreCase);
            foreach ((string vmId, LibraryEntry? entry) in data.VirtualMachines ?? new Dictionary<string, LibraryEntry>())
            {
                if (entry is not null)
                {
                    entries.TryAdd(vmId, entry);
                }
            }

            data.Folders = data.Folders?.Where(f => f is not null).ToList() ?? new List<LibraryFolder>();
            data.VirtualMachines = entries;
            return data;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gives the file path for a host. Characters that are not permitted in a file name are replaced with "_".
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The full file path.</returns>
    private string PathFor(string host)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string name = new(host.ToLowerInvariant().Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
        return Path.Combine(_root, name + ".json");
    }
}
