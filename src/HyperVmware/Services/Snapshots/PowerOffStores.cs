using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Keeps the "When powering off" setting of each virtual machine as JSON files. The folder is
/// %LOCALAPPDATA%\HyperVmware\PowerOff\&lt;host&gt;\&lt;vm id&gt;.json.
/// </summary>
public sealed class PowerOffStore : VmJsonFileStore<PowerOffSettings>
{
    /// <summary>
    /// Makes a store.
    /// </summary>
    /// <param name="root">The folder for the files. Null for the default folder of the current user.</param>
    public PowerOffStore(string? root = null)
        : base(root ?? DefaultRoot("PowerOff"))
    {
    }
}

/// <summary>
/// Keeps the memory of the power-off monitor as JSON files, in the folder %LOCALAPPDATA%\HyperVmware\PowerOffWatch.
/// The files are separate from the settings, so that the settings dialog and the monitor do not write the same file.
/// </summary>
public sealed class PowerOffWatchStore : VmJsonFileStore<PowerOffWatch>
{
    /// <summary>
    /// Makes a store.
    /// </summary>
    /// <param name="root">The folder for the files. Null for the default folder of the current user.</param>
    public PowerOffWatchStore(string? root = null)
        : base(root ?? DefaultRoot("PowerOffWatch"))
    {
    }
}
