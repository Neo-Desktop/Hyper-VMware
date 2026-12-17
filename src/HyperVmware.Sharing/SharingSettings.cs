using System.Text.Json.Serialization;

namespace HyperVmware.Sharing;

/// <summary>
/// One host folder that a virtual machine can use, like a VMware shared folder.
/// </summary>
/// <param name="Name">The name that the guest shows, for example "Projects". See <see cref="SharingRules.IsValidName"/>.</param>
/// <param name="HostPath">The full path of the folder on the host.</param>
/// <param name="ReadOnly">True when the guest cannot change the files.</param>
/// <param name="Enabled">False keeps the entry, but the guest does not get the folder.</param>
public sealed record SharedFolder(string Name, string HostPath, bool ReadOnly = false, bool Enabled = true);

/// <summary>
/// The sharing settings of one virtual machine: its shared folders, and the drag and drop and file copy options.
/// </summary>
public sealed record VmSharingSettings
{
    /// <summary>The settings of a virtual machine that the user did not configure.</summary>
    public static VmSharingSettings Default { get; } = new();

    /// <summary>
    /// The shared folders state. False removes the folders from the guest. The list stays.
    /// This is VMware's "Always enabled / Disabled" option.
    /// </summary>
    public bool SharedFoldersEnabled { get; init; }

    /// <summary>The shared folders.</summary>
    public IReadOnlyList<SharedFolder> Folders { get; init; } = Array.Empty<SharedFolder>();

    /// <summary>True when files that the user drops on the console go to the guest.</summary>
    public bool DragAndDropEnabled { get; init; } = true;

    /// <summary>True when the guest agent can send files to the host.</summary>
    public bool GuestToHostCopyEnabled { get; init; } = true;

    /// <summary>The folders that the guest gets now: none when sharing is off, else the enabled folders.</summary>
    [JsonIgnore]
    public IEnumerable<SharedFolder> ActiveFolders =>
        SharedFoldersEnabled ? Folders.Where(f => f.Enabled) : Enumerable.Empty<SharedFolder>();

    /// <inheritdoc />
    public bool Equals(VmSharingSettings? other) =>
        other is not null
        && SharedFoldersEnabled == other.SharedFoldersEnabled
        && DragAndDropEnabled == other.DragAndDropEnabled
        && GuestToHostCopyEnabled == other.GuestToHostCopyEnabled
        && Folders.SequenceEqual(other.Folders);

    /// <inheritdoc />
    public override int GetHashCode() =>
        HashCode.Combine(SharedFoldersEnabled, DragAndDropEnabled, GuestToHostCopyEnabled, Folders.Count);
}

/// <summary>
/// The rules for shared folder names and lists.
/// </summary>
public static class SharingRules
{
    /// <summary>The longest shared folder name.</summary>
    public const int MaxNameLength = 32;

    /// <summary>The most shared folders for one virtual machine. Windows guests use one drive letter for each folder.</summary>
    public const int MaxFolders = 20;

    /// <summary>
    /// Gives true when a name is a valid shared folder name: 1 to 32 characters, with letters, digits,
    /// spaces, '-', '_' and '.', that does not start or end with a space or a '.'.
    /// The name goes into an SMB share name and a guest mount path, so other characters are not accepted.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True for a valid name.</returns>
    public static bool IsValidName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return false;
        }

        if (name[0] is ' ' or '.' || name[^1] is ' ' or '.')
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Finds the problems in a list of shared folders.
    /// </summary>
    /// <param name="folders">The folders.</param>
    /// <returns>One text for each problem. The list is empty when the folders are correct.</returns>
    public static IReadOnlyList<string> Validate(IReadOnlyList<SharedFolder> folders)
    {
        var problems = new List<string>();
        if (folders.Count > MaxFolders)
        {
            problems.Add($"A virtual machine can have {MaxFolders} shared folders or fewer.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SharedFolder folder in folders)
        {
            if (!IsValidName(folder.Name))
            {
                problems.Add($"\"{folder.Name}\" is not a valid name. Use 1 to {MaxNameLength} letters, digits, spaces, '-', '_' or '.'.");
            }
            else if (!names.Add(folder.Name))
            {
                problems.Add($"Two shared folders have the name \"{folder.Name}\".");
            }

            if (string.IsNullOrWhiteSpace(folder.HostPath) || !Path.IsPathFullyQualified(folder.HostPath))
            {
                problems.Add($"The host path of \"{folder.Name}\" must be a full path.");
            }
        }

        return problems;
    }

    /// <summary>
    /// Makes a valid shared folder name from a host path, for example "Projects" from "D:\Work\Projects".
    /// </summary>
    /// <param name="hostPath">The host folder path.</param>
    /// <param name="existing">The names that are in use. The method adds " 2", " 3" and so on to make the name unique.</param>
    /// <returns>A valid, unique name.</returns>
    public static string SuggestName(string hostPath, IEnumerable<string> existing)
    {
        string leaf = Path.GetFileName(Path.TrimEndingDirectorySeparator(hostPath));
        if (string.IsNullOrEmpty(leaf))
        {
            // A drive root, for example "D:\". Use the drive letter.
            leaf = "Drive " + hostPath.TrimEnd('\\', '/', ':');
        }

        var builder = new System.Text.StringBuilder(leaf.Length);
        foreach (char c in leaf)
        {
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' ? c : '_');
        }

        string name = builder.ToString().Trim(' ', '.');
        if (name.Length > MaxNameLength - 3)
        {
            name = name[..(MaxNameLength - 3)].TrimEnd(' ', '.');
        }

        if (name.Length == 0)
        {
            name = "Shared";
        }

        var used = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        string candidate = name;
        for (int i = 2; used.Contains(candidate); i++)
        {
            candidate = $"{name} {i}";
        }

        return candidate;
    }
}
