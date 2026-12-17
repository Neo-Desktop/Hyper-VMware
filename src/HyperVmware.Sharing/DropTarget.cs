using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Sharing;

/// <summary>
/// The guest folder and path style for files that the user drops on the console.
/// </summary>
/// <param name="Folder">The guest folder.</param>
/// <param name="Style">The path style of the guest.</param>
public sealed record DropTarget(string Folder, GuestPathStyle Style)
{
    /// <summary>The folder for Windows guests without the agent. All users see the public desktop.</summary>
    public const string WindowsDefaultFolder = @"C:\Users\Public\Desktop";

    /// <summary>The folder for Linux guests without the agent.</summary>
    public const string PosixDefaultFolder = "/tmp/hyper-vmware-drops";

    /// <summary>
    /// Selects the target. The folder that the agent gives comes first. Without the agent, the
    /// operating system name from the integration services selects a default folder.
    /// </summary>
    /// <param name="agent">The connected agent, or null.</param>
    /// <param name="guestOsName">The guest operating system name from the data exchange service, or null when it is not known.</param>
    /// <returns>The target. A guest with no known operating system is taken as Windows, because most Hyper-V guests are Windows.</returns>
    public static DropTarget Resolve(GuestAgentInfo? agent, string? guestOsName)
    {
        bool windows = agent is not null
            ? agent.IsWindows
            : guestOsName is null || guestOsName.Contains("Windows", StringComparison.OrdinalIgnoreCase);
        GuestPathStyle style = windows ? GuestPathStyle.Windows : GuestPathStyle.Posix;

        if (agent?.DropFolder is { Length: > 0 } folder && IsFullPath(folder, style))
        {
            return new DropTarget(folder, style);
        }

        return new DropTarget(windows ? WindowsDefaultFolder : PosixDefaultFolder, style);
    }

    /// <summary>
    /// Gives true when a guest path is a full path for its style: "X:\..." for Windows, "/..." for POSIX.
    /// </summary>
    /// <param name="path">The guest path.</param>
    /// <param name="style">The path style.</param>
    /// <returns>True for a full path.</returns>
    private static bool IsFullPath(string path, GuestPathStyle style) =>
        style == GuestPathStyle.Windows
            ? path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\'
            : path[0] == '/';
}
