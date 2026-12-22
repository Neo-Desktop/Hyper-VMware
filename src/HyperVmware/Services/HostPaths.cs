namespace HyperVmware.Services;

/// <summary>
/// The rules for paths on a Hyper-V host. The paths are Windows paths on the host, also when the user interface
/// runs on a different computer, so the class does not use <see cref="System.IO.Path"/> of the local computer.
/// The class does not use WPF or WMI, so that the unit tests can run on each operating system.
/// </summary>
public static class HostPaths
{
    /// <summary>
    /// Removes the spaces at the ends and the trailing path separators. A drive root (for example "D:\") keeps its separator.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The path without trailing separators.</returns>
    public static string Trim(string path)
    {
        string trimmed = path.Trim().TrimEnd('\\', '/');
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }

    /// <summary>
    /// Gives true when a path is a full path on the host: a drive path (for example "D:\VMs") or a UNC path
    /// (for example "\\server\share"). A path on the host must be full, because the host has a different current folder.
    /// </summary>
    /// <param name="path">The path. Null or empty gives false.</param>
    /// <returns>True for a full path.</returns>
    public static bool IsFull(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string p = path.Trim();
        bool driveRooted = p.Length >= 3 && char.IsAsciiLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/');
        bool uncRooted = p.StartsWith(@"\\", StringComparison.Ordinal) && p.Length > 2;
        return driveRooted || uncRooted;
    }

    /// <summary>
    /// Joins a folder and a name with a backslash.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="name">The name of a file or a subfolder.</param>
    /// <returns>The joined path.</returns>
    public static string Combine(string folder, string name)
    {
        string f = Trim(folder);
        return f.EndsWith('\\') ? f + name : f + "\\" + name;
    }

    /// <summary>
    /// Gives the folder that has a file or a folder.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>The parent folder. Empty for a drive root and for a network share, because they have no parent folder.</returns>
    public static string Parent(string path)
    {
        string trimmed = Trim(path).Replace('/', '\\');
        int slash = trimmed.LastIndexOf('\\');
        if (slash < 0 || slash == trimmed.Length - 1)
        {
            return string.Empty;
        }

        // The parent of "\\server\share" is not a folder: the text before the last separator is only "\\server".
        bool network = trimmed.StartsWith(@"\\", StringComparison.Ordinal);
        return network && trimmed.IndexOf('\\', 2) is var share && (share < 0 || share == slash) ? string.Empty : Trim(trimmed[..slash]);
    }

    /// <summary>
    /// Gives the file name part of a Windows path: the text after the last "\" or "/".
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The file name.</returns>
    public static string FileName(string path)
    {
        int slash = path.LastIndexOfAny(new[] { '\\', '/' });
        return slash < 0 ? path : path[(slash + 1)..];
    }
}
