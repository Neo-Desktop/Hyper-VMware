using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HyperVmware.Services.Hosts;

/// <summary>
/// One host in the saved host list. The record does not hold a password.
/// See <see cref="ICredentialStore"/> for passwords.
/// </summary>
/// <param name="Host">The host name, as the user typed it.</param>
/// <param name="UserName">The user name. Null to use the current Windows account.</param>
public sealed record SavedHost(string Host, string? UserName = null);

/// <summary>
/// Reads and writes the list of remote hosts that the library shows at startup.
/// The file is JSON, in <c>%LOCALAPPDATA%\HyperVmware\hosts.json</c> by default.
/// </summary>
public sealed class HostListStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;

    /// <summary>
    /// Makes a store for a file.
    /// </summary>
    /// <param name="path">The file path. Null to use the default file.</param>
    public HostListStore(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "hosts.json");
    }

    /// <summary>The path of the file.</summary>
    public string FilePath => _path;

    /// <summary>
    /// Reads the host list. A missing or damaged file gives an empty list, so that the application can start.
    /// Items with an empty host name and items with the same host key as an earlier item are ignored.
    /// </summary>
    /// <returns>The hosts, in the saved order.</returns>
    public IReadOnlyList<SavedHost> Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return Array.Empty<SavedHost>();
            }

            using FileStream stream = File.OpenRead(_path);
            List<SavedHost>? list = JsonSerializer.Deserialize<List<SavedHost>>(stream, JsonOptions);
            return Clean(list ?? new List<SavedHost>());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Array.Empty<SavedHost>();
        }
    }

    /// <summary>
    /// Writes the host list. The method writes a temporary file and then replaces the old file,
    /// so that a failure does not damage the old list.
    /// </summary>
    /// <param name="hosts">The hosts to keep.</param>
    /// <returns>True when the write is done. False when the disk refused it.</returns>
    public bool Save(IEnumerable<SavedHost> hosts)
    {
        string temp = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using (FileStream stream = File.Create(temp))
            {
                JsonSerializer.Serialize(stream, Clean(hosts), JsonOptions);
            }

            File.Move(temp, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Removes items with an empty host name and items with a host key that an earlier item has.
    /// </summary>
    /// <param name="hosts">The items.</param>
    /// <returns>The clean list.</returns>
    private static List<SavedHost> Clean(IEnumerable<SavedHost> hosts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<SavedHost>();
        foreach (SavedHost host in hosts)
        {
            if (host is null || string.IsNullOrWhiteSpace(host.Host))
            {
                continue;
            }

            if (seen.Add(HostConnection.KeyOf(host.Host)))
            {
                string? user = string.IsNullOrWhiteSpace(host.UserName) ? null : host.UserName.Trim();
                result.Add(new SavedHost(host.Host.Trim(), user));
            }
        }

        return result;
    }
}
