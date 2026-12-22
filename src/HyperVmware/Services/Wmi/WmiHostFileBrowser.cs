using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Services.HostFiles;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Lists the files of a remote host through WMI, with the credentials of the connection. It does not need a file share.
/// A network path (\\server\share) does not go through WMI: this computer reads it with the current user.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiHostFileBrowser : IHostFileBrowser
{
    private readonly WmiHostSession _session;
    private readonly string _host;

    /// <summary>
    /// Makes the browser. It connects when it lists the first folder.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiHostFileBrowser(HostConnection connection)
    {
        _session = new WmiHostSession(connection);
        _host = connection.DisplayName;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<HostFileItem>> ListAsync(string folder, CancellationToken cancellationToken = default) => Task.Run(
        () =>
        {
            try
            {
                return HostFileItem.Sort(
                    folder.Length == 0 ? Drives()
                    : folder.StartsWith(@"\\", StringComparison.Ordinal) ? NetworkItems(folder)
                    : FolderItems(HostPaths.Trim(folder), cancellationToken));
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
            {
                throw new HyperVServiceException($"Cannot read {(folder.Length == 0 ? "the drives" : folder)} on {_host}: {ex.Message}", ex);
            }
        },
        cancellationToken);

    /// <summary>
    /// Lists the drives of the host that can have files: removable, fixed and CD drives.
    /// </summary>
    /// <returns>The drives.</returns>
    private List<HostFileItem> Drives()
    {
        const string Wql = "SELECT DeviceID FROM Win32_LogicalDisk WHERE DriveType = 2 OR DriveType = 3 OR DriveType = 5";
        return Read(Wql, d => new HostFileItem((string)d["DeviceID"] + "\\", true), CancellationToken.None);
    }

    /// <summary>
    /// Lists one folder. The queries select by drive and path, so that WMI reads only this folder and not the whole drive.
    /// </summary>
    /// <param name="folder">The full folder path, with a drive letter.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The folders and the files.</returns>
    /// <exception cref="HyperVServiceException">The folder is not on the host.</exception>
    private List<HostFileItem> FolderItems(string folder, CancellationToken cancellationToken)
    {
        if (!HostPaths.IsFull(folder))
        {
            throw new HyperVServiceException("Type a full path, for example D:\\ISO.");
        }

        string where = $"WHERE Drive = {WmiText.Quote(folder[..2])} AND Path = {WmiText.Quote(folder[2..].TrimEnd('\\') + "\\")}";
        List<HostFileItem> items = Read(
            $"SELECT Name, LastModified, Hidden, System FROM Win32_Directory {where}",
            d => IsProtected(d) ? null : new HostFileItem((string)d["Name"], true, 0, Modified(d)),
            cancellationToken);
        items.AddRange(Read(
            $"SELECT Name, FileSize, LastModified, Hidden, System FROM CIM_DataFile {where}",
            f => IsProtected(f) ? null : new HostFileItem((string)f["Name"], false, Convert.ToInt64(f["FileSize"] ?? 0L), Modified(f)),
            cancellationToken));

        // WMI gives no items and no error for a folder that is not there.
        return items.Count > 0 || _session.HostFolderExists(folder)
            ? items
            : throw new HyperVServiceException($"The folder {folder} is not on {_host}.");
    }

    /// <summary>
    /// Lists a folder of a network share.
    /// </summary>
    /// <param name="folder">The network path.</param>
    /// <returns>The folders and the files.</returns>
    private static IEnumerable<HostFileItem> NetworkItems(string folder) =>
        new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(i => i is FileInfo file
            ? new HostFileItem(file.FullName, false, file.Length, file.LastWriteTime)
            : new HostFileItem(i.FullName, true, 0, i.LastWriteTime));

    /// <summary>
    /// Runs a query and makes an item from each result.
    /// </summary>
    /// <param name="wql">The query.</param>
    /// <param name="make">Makes the item. Null leaves the result out.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The items.</returns>
    private List<HostFileItem> Read(string wql, Func<ManagementBaseObject, HostFileItem?> make, CancellationToken cancellationToken)
    {
        var items = new List<HostFileItem>();
        using ManagementObjectCollection results = WmiHostSession.Query(_session.CimScope, wql);
        foreach (ManagementBaseObject result in results)
        {
            using (result)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (make(result) is { } item)
                {
                    items.Add(item);
                }
            }
        }

        return items;
    }

    /// <summary>
    /// Tells if an item is a protected operating system file, for example "System Volume Information".
    /// A folder that is only hidden stays, because the default Hyper-V folder is in the hidden folder ProgramData.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <returns>True to leave the item out.</returns>
    private static bool IsProtected(ManagementBaseObject item) => item["Hidden"] is true && item["System"] is true;

    /// <summary>
    /// Reads the time of the last change.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <returns>The local time, or null when WMI does not give it.</returns>
    private static DateTime? Modified(ManagementBaseObject item) =>
        item["LastModified"] is string { Length: > 0 } text ? ManagementDateTimeConverter.ToDateTime(text) : null;
}
