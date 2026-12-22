using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HyperVmware.Services;

/// <summary>
/// The base class of the stores that keep one JSON file for each virtual machine on this computer.
/// The path is &lt;root&gt;\&lt;host&gt;\&lt;vm id&gt;.json (see <see cref="VmFilePath"/>).
/// The display settings, the AutoProtect settings and the power off settings use it.
/// </summary>
/// <typeparam name="T">The settings type. A new instance holds the default settings.</typeparam>
public abstract class VmJsonFileStore<T> : IVmStore<T>
    where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _root;

    /// <summary>
    /// Makes a store in a folder.
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    protected VmJsonFileStore(string root)
    {
        _root = root;
    }

    /// <summary>
    /// Gives the default folder of a store: %LOCALAPPDATA%\HyperVmware\&lt;name&gt;.
    /// </summary>
    /// <param name="name">The folder name, for example "Displays".</param>
    /// <returns>The full folder path.</returns>
    protected static string DefaultRoot(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", name);

    /// <summary>
    /// Reads the settings of a virtual machine. A missing or damaged file gives the default settings.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings.</returns>
    public T Load(string host, string vmId)
    {
        string path = VmFilePath.For(_root, host, vmId, ".json");
        try
        {
            if (File.Exists(path))
            {
                using FileStream file = File.OpenRead(path);
                return JsonSerializer.Deserialize<T>(file, Options) ?? new T();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new T();
    }

    /// <summary>
    /// Writes the settings of a virtual machine. Errors are ignored, because the settings are not necessary
    /// to use the application.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>True when the file is written.</returns>
    public bool Save(string host, string vmId, T settings)
    {
        string path = VmFilePath.For(_root, host, vmId, ".json");
        try
        {
            AtomicFile.Write(path, stream => JsonSerializer.Serialize(stream, settings, Options));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
