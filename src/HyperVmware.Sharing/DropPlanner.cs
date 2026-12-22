namespace HyperVmware.Sharing;

/// <summary>
/// The path style of the guest operating system.
/// </summary>
public enum GuestPathStyle
{
    /// <summary>Windows: '\' between the folders, for example C:\Users\Public\Desktop.</summary>
    Windows,

    /// <summary>Linux and other UNIX-like systems: '/' between the folders.</summary>
    Posix,
}

/// <summary>
/// One file to copy from the host to the guest.
/// </summary>
/// <param name="SourcePath">The full path of the file on the host.</param>
/// <param name="GuestPath">The full path of the file in the guest.</param>
/// <param name="Size">The file size in bytes.</param>
/// <param name="Overwrite">True to replace an existing guest file. False makes the copy fail when the guest file exists.</param>
public sealed record FileCopyItem(string SourcePath, string GuestPath, long Size, bool Overwrite = false);

/// <summary>
/// Changes a list of dropped files and folders into a list of single files to copy to the guest.
/// Hyper-V copies one file in each operation, so the folders must be expanded.
/// </summary>
public static class DropPlanner
{
    /// <summary>The most files in one drop. A larger drop is refused, so a drop of a disk root does not start a very long copy.</summary>
    public const int DefaultMaxFiles = 10_000;

    /// <summary>
    /// Expands the dropped items. Folders are copied with their structure. Links to other folders are not followed.
    /// Files that cannot be read are skipped.
    /// </summary>
    /// <param name="hostPaths">The dropped files and folders.</param>
    /// <param name="guestFolder">The guest folder that gets the items.</param>
    /// <param name="style">The path style of the guest.</param>
    /// <param name="maxFiles">The most files.</param>
    /// <returns>The files, in the order of the drop.</returns>
    /// <exception cref="InvalidOperationException">The drop has more than <paramref name="maxFiles"/> files.</exception>
    public static IReadOnlyList<FileCopyItem> Plan(
        IEnumerable<string> hostPaths, string guestFolder, GuestPathStyle style, int maxFiles = DefaultMaxFiles)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device,
            ReturnSpecialDirectories = false,
        };

        var items = new List<FileCopyItem>();
        foreach (string hostPath in hostPaths)
        {
            string trimmed = Path.TrimEndingDirectorySeparator(hostPath);
            var directory = new DirectoryInfo(trimmed);
            if (directory.Exists)
            {
                string baseName = directory.Name.Length > 0 ? directory.Name : "Drive";
                foreach (FileInfo file in directory.EnumerateFiles("*", options))
                {
                    string relative = Path.GetRelativePath(directory.FullName, file.FullName);
                    Add(items, file, JoinGuest(guestFolder, style, baseName, relative), maxFiles);
                }
            }
            else
            {
                var file = new FileInfo(trimmed);
                if (file.Exists)
                {
                    Add(items, file, JoinGuest(guestFolder, style, file.Name), maxFiles);
                }
            }
        }

        return items;
    }

    /// <summary>
    /// Joins a guest folder and relative host parts with the separator of the guest.
    /// </summary>
    /// <param name="guestFolder">The guest folder.</param>
    /// <param name="style">The path style of the guest.</param>
    /// <param name="parts">The parts. A part can contain host separators.</param>
    /// <returns>The guest path.</returns>
    public static string JoinGuest(string guestFolder, GuestPathStyle style, params string[] parts)
    {
        char separator = style == GuestPathStyle.Windows ? '\\' : '/';
        var builder = new System.Text.StringBuilder(guestFolder.TrimEnd('\\', '/'));
        if (builder.Length == 0 && style == GuestPathStyle.Posix)
        {
            // The root folder "/".
            builder.Append('/');
        }

        foreach (string part in parts)
        {
            foreach (string piece in part.Split('\\', '/'))
            {
                if (piece.Length == 0)
                {
                    continue;
                }

                if (builder.Length > 0 && builder[^1] != separator)
                {
                    builder.Append(separator);
                }

                builder.Append(piece);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Adds one file and checks the limit.
    /// </summary>
    /// <param name="items">The list.</param>
    /// <param name="file">The host file.</param>
    /// <param name="guestPath">The guest path.</param>
    /// <param name="maxFiles">The most files.</param>
    /// <exception cref="InvalidOperationException">The limit is reached.</exception>
    private static void Add(List<FileCopyItem> items, FileInfo file, string guestPath, int maxFiles)
    {
        if (items.Count >= maxFiles)
        {
            throw new InvalidOperationException($"The drop has more than {maxFiles} files. Copy a smaller folder, or use a shared folder.");
        }

        items.Add(new FileCopyItem(file.FullName, guestPath, file.Length));
    }
}
