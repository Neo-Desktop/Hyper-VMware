using HyperVmware.Services;

namespace HyperVmware.Models;

/// <summary>
/// Tells what a migration moves. The names are the names of the vSphere Migrate wizard.
/// The values are the same as Msvm_VirtualSystemMigrationSettingData.MigrationType.
/// </summary>
public enum VmMigrationScope : ushort
{
    /// <summary>
    /// Change the host only. The files stay where they are, so the new host must be able to open them
    /// (for example on an SMB share or on a cluster shared volume).
    /// </summary>
    Host = 32768,

    /// <summary>Change the storage only. The virtual machine stays on its host, and its files move to a new folder.</summary>
    Storage = 32769,

    /// <summary>Change the host and the storage. The files are copied to a folder on the new host (shared-nothing migration).</summary>
    HostAndStorage = 32771,
}

/// <summary>
/// Tells how Hyper-V moves a virtual machine. The power state of the virtual machine sets the mode.
/// </summary>
public enum VmMigrationMode
{
    /// <summary>The virtual machine runs during the move (live migration, as vMotion).</summary>
    Live,

    /// <summary>The virtual machine is suspended. The saved state moves with it, and it resumes on the new host.</summary>
    SavedState,

    /// <summary>The virtual machine is off. Only the configuration and the files move.</summary>
    Offline,
}

/// <summary>
/// The settings of one migration.
/// </summary>
/// <param name="Scope">What the migration moves.</param>
/// <param name="DestinationHost">
/// The computer name of the new host, as the source host can find it on the network. Not used for <see cref="VmMigrationScope.Storage"/>.
/// </param>
/// <param name="DestinationFolder">
/// The folder for the files, on the new host (or on the same host for <see cref="VmMigrationScope.Storage"/>).
/// Not used for <see cref="VmMigrationScope.Host"/>.
/// </param>
/// <param name="KeepSourceFiles">True to keep a copy of the virtual hard disks in the old location. Only for a move of the storage.</param>
public sealed record VmMigrationOptions(
    VmMigrationScope Scope,
    string? DestinationHost = null,
    string? DestinationFolder = null,
    bool KeepSourceFiles = false)
{
    /// <summary>True when the migration changes the host.</summary>
    public bool MovesHost => Scope != VmMigrationScope.Storage;

    /// <summary>True when the migration moves the files to <see cref="DestinationFolder"/>.</summary>
    public bool MovesStorage => Scope != VmMigrationScope.Host;
}

/// <summary>
/// The rules of a migration: the mode for each power state, the checks of the settings and the texts.
/// The class does not use WPF or WMI, so that the unit tests can run on each operating system.
/// </summary>
public static class VmMigrationRules
{
    /// <summary>The name of the subfolder for the virtual hard disks, as Hyper-V Manager uses it.</summary>
    public const string DiskFolderName = "Virtual Hard Disks";

    /// <summary>
    /// Gives the migration mode for a power state.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <returns>The mode, or null when the state does not permit a migration (for example during a start or a save).</returns>
    public static VmMigrationMode? ModeFor(VmState state) => state switch
    {
        VmState.Running or VmState.Paused => VmMigrationMode.Live,
        VmState.Saved => VmMigrationMode.SavedState,
        VmState.Off => VmMigrationMode.Offline,
        _ => null,
    };

    /// <summary>
    /// Gives a sentence that tells the user how the virtual machine moves.
    /// </summary>
    /// <param name="mode">The mode, or null when no migration is possible.</param>
    /// <returns>The sentence.</returns>
    public static string ModeText(VmMigrationMode? mode) => mode switch
    {
        VmMigrationMode.Live => "The virtual machine is running. It moves while it runs (live migration). The guest does not stop.",
        VmMigrationMode.SavedState => "The virtual machine is suspended. Its saved state moves with it, and you can resume it on the new host.",
        VmMigrationMode.Offline => "The virtual machine is off. Only its configuration and its files move.",
        _ => "The virtual machine is changing its state. Wait until it is running, suspended or off, then try again.",
    };

    /// <summary>
    /// Checks the settings of a migration before it starts.
    /// </summary>
    /// <param name="state">The power state of the virtual machine.</param>
    /// <param name="sourceHost">The name of the host that has the virtual machine now.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The problem text for the user, or null when the settings are correct.</returns>
    public static string? Check(VmState state, string sourceHost, VmMigrationOptions options)
    {
        if (!Enum.IsDefined(options.Scope))
        {
            return "Select what to move.";
        }

        if (ModeFor(state) is null)
        {
            return ModeText(null);
        }

        if (options.MovesHost)
        {
            if (string.IsNullOrWhiteSpace(options.DestinationHost))
            {
                return "Select the destination host.";
            }

            if (HostConnection.KeyOf(options.DestinationHost) == HostConnection.KeyOf(sourceHost))
            {
                return "The destination host is the host of the virtual machine. Select a different host, or move only the storage.";
            }
        }

        if (options.MovesStorage)
        {
            if (string.IsNullOrWhiteSpace(options.DestinationFolder))
            {
                return "Type the destination folder.";
            }

            if (!HostPaths.IsFull(options.DestinationFolder))
            {
                return "The destination folder must be a full path on the host, for example D:\\Hyper-V\\Web01.";
            }
        }

        return null;
    }

    /// <summary>
    /// Gives the new paths of the virtual hard disks when the storage moves to a folder: each disk goes into the
    /// "Virtual Hard Disks" subfolder of the folder. When two disks have the same file name, the second one gets a number,
    /// for example "data (2).vhdx". Case is ignored, because Windows paths ignore case.
    /// </summary>
    /// <param name="folder">The destination folder on the host.</param>
    /// <param name="diskPaths">The current paths of the disks, in the order of the virtual machine settings.</param>
    /// <returns>The new paths, in the same order.</returns>
    public static IReadOnlyList<string> PlanDiskPaths(string folder, IReadOnlyList<string> diskPaths)
    {
        string diskFolder = HostPaths.Combine(folder, DiskFolderName);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new string[diskPaths.Count];
        for (int i = 0; i < diskPaths.Count; i++)
        {
            string name = HostPaths.FileName(diskPaths[i]);
            if (name.Length == 0)
            {
                name = $"disk{i + 1}.vhdx";
            }

            string unique = name;
            int dot = name.LastIndexOf('.');
            string stem = dot > 0 ? name[..dot] : name;
            string extension = dot > 0 ? name[dot..] : string.Empty;
            for (int n = 2; !used.Add(unique); n++)
            {
                unique = $"{stem} ({n}){extension}";
            }

            result[i] = HostPaths.Combine(diskFolder, unique);
        }

        return result;
    }

    /// <summary>
    /// Gives the result text of a migration for the dialog, for example "Moved Web01 to HV02."
    /// </summary>
    /// <param name="vmName">The name of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The text.</returns>
    public static string ResultText(string vmName, VmMigrationOptions options) => options.Scope switch
    {
        VmMigrationScope.Storage => $"Moved the files of \"{vmName}\" to {HostPaths.Trim(options.DestinationFolder ?? string.Empty)}.",
        VmMigrationScope.HostAndStorage => $"Moved \"{vmName}\" and its files to {options.DestinationHost?.Trim()}.",
        _ => $"Moved \"{vmName}\" to {options.DestinationHost?.Trim()}.",
    };
}
