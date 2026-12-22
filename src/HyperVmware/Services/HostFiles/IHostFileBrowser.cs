namespace HyperVmware.Services.HostFiles;

/// <summary>
/// Lists the drives, folders and files of a Hyper-V host that is not this computer. The Windows file dialogs show only
/// the files of this computer, so the application uses its own file dialog for a remote host.
/// </summary>
public interface IHostFileBrowser
{
    /// <summary>
    /// Lists the items of a folder on the host.
    /// </summary>
    /// <param name="folder">The full folder path. Empty to list the drives of the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The items, with the folders first, and then in the order of their names.</returns>
    /// <exception cref="HyperVServiceException">The folder is not on the host, or the host does not answer.</exception>
    Task<IReadOnlyList<HostFileItem>> ListAsync(string folder, CancellationToken cancellationToken = default);
}

/// <summary>
/// One drive, folder or file on a host.
/// </summary>
/// <param name="Path">The full path on the host.</param>
/// <param name="IsFolder">True for a drive or a folder.</param>
/// <param name="SizeBytes">The size of a file. Zero for a folder.</param>
/// <param name="Modified">The time of the last change, or null when it is not known.</param>
public sealed record HostFileItem(string Path, bool IsFolder, long SizeBytes = 0, DateTime? Modified = null)
{
    /// <summary>The name to show: the file name, or the path for a drive.</summary>
    public string Name => HostPaths.Parent(Path).Length == 0 ? Path : HostPaths.FileName(Path);

    /// <summary>The icon in the Segoe MDL2 Assets font: a drive, a folder or a file.</summary>
    public string Glyph => !IsFolder ? "\uE8A5" : HostPaths.Parent(Path).Length == 0 ? "\uEDA2" : "\uE8B7";

    /// <summary>The size as text. Empty for a folder.</summary>
    public string SizeText => IsFolder ? string.Empty : $"{Math.Ceiling(SizeBytes / 1024.0):N0} KB";

    /// <summary>
    /// Puts items in the order of the file dialog: the folders first, and then by name.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The sorted items.</returns>
    public static IReadOnlyList<HostFileItem> Sort(IEnumerable<HostFileItem> items) =>
        items.OrderBy(i => i.IsFolder ? 0 : 1).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
}
