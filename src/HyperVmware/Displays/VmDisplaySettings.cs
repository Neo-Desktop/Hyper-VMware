using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using HyperVmware.Services;

namespace HyperVmware.Displays;

/// <summary>
/// The display settings of one virtual machine: the monitor layout for full screen, the
/// programs that the user started in Unity mode, and the console session settings.
/// </summary>
public sealed record VmDisplaySettings
{
    /// <summary>The most programs that <see cref="RecentPrograms"/> keeps.</summary>
    public const int MaxRecentPrograms = 8;

    /// <summary>The monitor layout as "SelectedMonitors" text, for example "1,0". Null for the monitor that shows the window.</summary>
    public string? MonitorLayout { get; init; }

    /// <summary>The programs that the user started in Unity mode, the most recent first.</summary>
    public IReadOnlyList<SeamlessProgram> RecentPrograms { get; init; } = [];

    /// <summary>
    /// True when the console of the tab uses an enhanced session. False for a basic session, which works with each guest.
    /// </summary>
    public bool EnhancedSession { get; init; }

    /// <summary>The local resources for enhanced sessions. Null for <see cref="ConsoleResources.Default"/>.</summary>
    public ConsoleResources? Resources { get; init; }

    /// <summary>
    /// The resolution of an enhanced session in the tab, in the form "1920x1080". Null to fit the console area.
    /// </summary>
    public string? Resolution { get; init; }

    /// <summary>
    /// True to change the guest resolution when the console area changes size (VMware: Autofit Guest).
    /// Only an enhanced session with no fixed <see cref="Resolution"/> can do this.
    /// </summary>
    public bool AutofitGuest { get; init; } = true;

    /// <summary>
    /// Gives the local resources for enhanced sessions.
    /// </summary>
    /// <returns>The resources, or the default resources when none are set.</returns>
    public ConsoleResources GetResources() => Resources ?? ConsoleResources.Default;

    /// <summary>
    /// Gives the fixed resolution of an enhanced session.
    /// </summary>
    /// <returns>The resolution, or null to fit the console area (also when the text is not correct).</returns>
    public SessionResolution? GetResolution()
        => SessionResolution.TryParse(Resolution, out SessionResolution resolution) ? resolution : null;

    /// <summary>
    /// Gives the monitor layout, or null when no layout is set or the text is not correct.
    /// </summary>
    /// <returns>The layout.</returns>
    public MonitorLayout? GetLayout()
        => Displays.MonitorLayout.TryParse(MonitorLayout, out MonitorLayout? layout) ? layout : null;

    /// <summary>
    /// Gives new settings with a program at the start of <see cref="RecentPrograms"/>.
    /// A program with the same command line moves to the start. A built-in program is not added.
    /// </summary>
    /// <param name="program">The program that the user started.</param>
    /// <returns>The new settings.</returns>
    public VmDisplaySettings WithRecent(SeamlessProgram program)
    {
        if (SeamlessProgram.BuiltIn.Contains(program))
        {
            return this;
        }

        string line = program.ToCommandLine();
        var list = new List<SeamlessProgram>(MaxRecentPrograms) { program };
        foreach (SeamlessProgram old in RecentPrograms)
        {
            if (list.Count == MaxRecentPrograms)
            {
                break;
            }

            if (!string.Equals(old.ToCommandLine(), line, StringComparison.OrdinalIgnoreCase))
            {
                list.Add(old);
            }
        }

        return this with { RecentPrograms = list };
    }
}

/// <summary>
/// Keeps the display settings of each virtual machine as JSON files. The folder is
/// %LOCALAPPDATA%\HyperVmware\Displays\&lt;host&gt;\&lt;vm id&gt;.json.
/// </summary>
public sealed class VmDisplaySettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _root;

    /// <summary>
    /// Makes a store in the default folder of the current user.
    /// </summary>
    public VmDisplaySettingsStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperVmware", "Displays"))
    {
    }

    /// <summary>
    /// Makes a store in a specified folder.
    /// </summary>
    /// <param name="root">The folder for the files.</param>
    public VmDisplaySettingsStore(string root)
    {
        _root = root;
    }

    /// <summary>
    /// Reads the settings of a virtual machine. A missing or damaged file gives the default settings.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings.</returns>
    public VmDisplaySettings Load(string host, string vmId)
    {
        string path = VmFilePath.For(_root, host, vmId, ".json");
        try
        {
            if (File.Exists(path))
            {
                using FileStream file = File.OpenRead(path);
                return JsonSerializer.Deserialize<VmDisplaySettings>(file, Options) ?? new VmDisplaySettings();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return new VmDisplaySettings();
    }

    /// <summary>
    /// Writes the settings of a virtual machine. Errors are ignored, because the settings are not necessary
    /// to use the application.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>True when the file is written.</returns>
    public bool Save(string host, string vmId, VmDisplaySettings settings)
    {
        string path = VmFilePath.For(_root, host, vmId, ".json");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using FileStream file = File.Create(path);
            JsonSerializer.Serialize(file, settings, Options);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
