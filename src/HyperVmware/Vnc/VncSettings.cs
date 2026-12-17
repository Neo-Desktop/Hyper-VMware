using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HyperVmware.Vnc;

/// <summary>
/// The VNC settings of one virtual machine, as in the VMware "Remote Display" settings.
/// </summary>
/// <param name="Enabled">True when the server runs.</param>
/// <param name="Port">The TCP port. 5900 is the VNC default.</param>
/// <param name="Password">The VNC password. Only the first 8 characters are used. Empty means no password.</param>
/// <param name="LocalOnly">True to listen on this computer only (127.0.0.1).</param>
public sealed record VncSettings(bool Enabled, int Port, string Password, bool LocalOnly)
{
    /// <summary>The first VNC port.</summary>
    public const int DefaultPort = 5900;

    /// <summary>The settings for a virtual machine that has no saved settings.</summary>
    public static VncSettings Default { get; } = new(false, DefaultPort, string.Empty, false);
}

/// <summary>
/// Keeps the VNC settings of all virtual machines in %LOCALAPPDATA%\HyperVmware\vnc.json.
/// The passwords are encrypted for the current Windows user with DPAPI.
/// </summary>
public sealed class VncSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Dictionary<string, StoredSettings> _items;

    /// <summary>
    /// Makes a store in the default file of the current user.
    /// </summary>
    public VncSettingsStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "vnc.json"))
    {
    }

    /// <summary>
    /// Makes a store in a specified file and reads the file.
    /// </summary>
    /// <param name="path">The JSON file path.</param>
    public VncSettingsStore(string path)
    {
        _path = path;
        _items = Load(path);
    }

    /// <summary>
    /// Gives the settings of a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings, or <see cref="VncSettings.Default"/> when there are none.</returns>
    public VncSettings Get(string host, string vmId)
    {
        if (!_items.TryGetValue(Key(host, vmId), out StoredSettings? item))
        {
            return VncSettings.Default;
        }

        return new VncSettings(item.Enabled, item.Port, Unprotect(item.Password), item.LocalOnly);
    }

    /// <summary>
    /// Gives the virtual machine GUIDs of a host that have VNC on.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <returns>The GUIDs.</returns>
    public IEnumerable<string> EnabledOn(string host)
    {
        string prefix = host.ToLowerInvariant() + "|";
        return _items.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal) && p.Value.Enabled)
            .Select(p => p.Key[prefix.Length..])
            .ToList();
    }

    /// <summary>
    /// Saves the settings of a virtual machine and writes the file.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The settings.</param>
    public void Set(string host, string vmId, VncSettings settings)
    {
        _items[Key(host, vmId)] = new StoredSettings
        {
            Enabled = settings.Enabled,
            Port = settings.Port,
            Password = Protect(settings.Password),
            LocalOnly = settings.LocalOnly,
        };

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_items, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The settings stay in memory for this session.
        }
    }

    /// <summary>
    /// Makes the dictionary key for a virtual machine.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The key "host|GUID".</returns>
    private static string Key(string host, string vmId) => $"{host.ToLowerInvariant()}|{vmId.ToUpperInvariant()}";

    /// <summary>
    /// Reads the file. A missing or bad file gives an empty store.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <returns>The stored items.</returns>
    private static Dictionary<string, StoredSettings> Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, StoredSettings>>(File.ReadAllText(path)) ?? new()
                : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    /// <summary>
    /// Encrypts a password for the current user.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <returns>The encrypted password as Base64, or an empty text.</returns>
    private static string Protect(string password)
    {
        if (string.IsNullOrEmpty(password) || !OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(data);
    }

    /// <summary>
    /// Decrypts a password that <see cref="Protect"/> encrypted.
    /// </summary>
    /// <param name="value">The encrypted password as Base64.</param>
    /// <returns>The password, or an empty text when it cannot be decrypted.</returns>
    private static string Unprotect(string value)
    {
        if (string.IsNullOrEmpty(value) || !OperatingSystem.IsWindows())
        {
            return string.Empty;
        }

        try
        {
            byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The form of one item in the JSON file.
    /// </summary>
    private sealed class StoredSettings
    {
        /// <summary>True when the server runs.</summary>
        public bool Enabled { get; set; }

        /// <summary>The TCP port.</summary>
        public int Port { get; set; }

        /// <summary>The password, encrypted with DPAPI, as Base64.</summary>
        public string Password { get; set; } = string.Empty;

        /// <summary>True to listen on this computer only.</summary>
        public bool LocalOnly { get; set; }
    }
}
