using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using HyperVmware.Services;

namespace HyperVmware.Preferences;

/// <summary>
/// Reads and writes the preferences of the user.
/// The file is JSON, in <c>%LOCALAPPDATA%\HyperVmware\preferences.json</c> by default.
/// </summary>
public sealed class PreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Makes a store for a file.
    /// </summary>
    /// <param name="path">The file path. Null to use the default file.</param>
    public PreferencesStore(string? path = null)
    {
        FilePath = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "preferences.json");
    }

    /// <summary>The path of the file.</summary>
    public string FilePath { get; }

    /// <summary>
    /// Reads the preferences. A missing or damaged file gives the defaults, so that the application can start.
    /// </summary>
    /// <returns>The preferences, after <see cref="AppPreferences.Normalize"/>.</returns>
    public AppPreferences Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppPreferences();
            }

            using FileStream stream = File.OpenRead(FilePath);
            AppPreferences? preferences = JsonSerializer.Deserialize<AppPreferences>(stream, JsonOptions);
            return (preferences ?? new AppPreferences()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new AppPreferences();
        }
    }

    /// <summary>
    /// Writes the preferences through <see cref="AtomicFile"/>, so that a failure does not damage the old file.
    /// </summary>
    /// <param name="preferences">The preferences to keep.</param>
    /// <returns>True when the write is done. False when the disk refused it.</returns>
    public bool Save(AppPreferences preferences)
    {
        try
        {
            AppPreferences clean = preferences.Normalize();
            AtomicFile.Write(FilePath, stream => JsonSerializer.Serialize(stream, clean, JsonOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
