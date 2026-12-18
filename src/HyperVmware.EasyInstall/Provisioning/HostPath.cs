namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// Path operations for paths on the Hyper-V host. The host is a Windows computer, so these methods
/// always use "\", also when the tests run on Linux.
/// </summary>
public static class HostPath
{
    /// <summary>The characters that a Windows file or folder name must not contain.</summary>
    private static readonly char[] InvalidNameChars = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    /// <summary>The path separators. The host uses "\", but paths from other systems can have "/".</summary>
    private static readonly char[] Separators = { '\\', '/' };

    /// <summary>
    /// Joins path parts with "\".
    /// </summary>
    /// <param name="parts">The parts. The first part is a folder, for example "D:\VMs".</param>
    /// <returns>The joined path.</returns>
    public static string Combine(params string[] parts)
    {
        string result = string.Empty;
        foreach (string part in parts)
        {
            string clean = part.Replace('/', '\\');
            result = result.Length == 0 ? clean : result.TrimEnd('\\') + "\\" + clean.TrimStart('\\');
        }

        return result;
    }

    /// <summary>
    /// Gives the folder part of a host path, for example "D:\VMs" for "D:\VMs\a.vmx".
    /// </summary>
    /// <param name="path">The path. "/" is also a separator.</param>
    /// <returns>The folder, without a trailing separator. The same path when it has no separator.</returns>
    public static string GetFolder(string path)
    {
        string trimmed = path.TrimEnd('\\', '/');
        int slash = trimmed.LastIndexOfAny(Separators);
        return slash > 0 ? trimmed[..slash] : trimmed;
    }

    /// <summary>
    /// Gives the file name part of a host path, for example "a.vmx" for "D:\VMs\a.vmx".
    /// </summary>
    /// <param name="path">The path. "/" is also a separator.</param>
    /// <returns>The file name.</returns>
    public static string GetFileName(string path)
    {
        string trimmed = path.TrimEnd('\\', '/');
        return trimmed[(trimmed.LastIndexOfAny(Separators) + 1)..];
    }

    /// <summary>
    /// Gives the file name part of a host path without its extension, for example "a" for "D:\VMs\a.vmx".
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The file name without the extension.</returns>
    public static string GetFileNameWithoutExtension(string path)
    {
        string name = GetFileName(path);
        int dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    /// <summary>
    /// Tells if a path is a full local path on the host, for example "D:\VMs".
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a drive path with a root.</returns>
    public static bool IsFullLocalPath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    /// <summary>
    /// Tells if a path is a full path that the host can use: a drive path or a UNC path.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a full path.</returns>
    public static bool IsFullPath(string path) => IsFullLocalPath(path) || path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>
    /// Tells if a name is a valid Windows file or folder name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name is valid.</returns>
    public static bool IsValidName(string name) =>
        name.Trim().Length > 0
        && name.Length <= 100
        && name.IndexOfAny(InvalidNameChars) < 0
        && !name.Any(char.IsControl)
        && !name.EndsWith('.')
        && !name.EndsWith(' ');

    /// <summary>
    /// Changes a local path on a remote host to the path of the administrative share,
    /// for example "D:\VMs\a.iso" on "hv01" to "\\hv01\D$\VMs\a.iso".
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="path">The local path on the host. A UNC path stays the same.</param>
    /// <returns>The UNC path.</returns>
    /// <exception cref="ArgumentException">The path is not a full path.</exception>
    public static string ToAdminShare(string host, string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return path;
        }

        if (!IsFullLocalPath(path))
        {
            throw new ArgumentException($"The path \"{path}\" is not a full path on the host.", nameof(path));
        }

        return $@"\\{host}\{char.ToUpperInvariant(path[0])}$\{path[3..].Replace('/', '\\')}";
    }
}
