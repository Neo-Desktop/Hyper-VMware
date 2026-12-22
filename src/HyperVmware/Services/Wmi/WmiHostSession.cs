using System.IO;
using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// The WMI connections to one Hyper-V host, and the common queries and file operations on the host.
/// The export, import and clone services share this class, so that each service does only its own work.
/// The class connects when an operation needs a connection.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiHostSession
{
    /// <summary>The ResourceType of a virtual hard disk (Msvm_StorageAllocationSettingData).</summary>
    public const ushort LogicalDiskResourceType = 31;

    /// <summary>Msvm_VirtualSystemSettingData.VirtualSystemType of a normal snapshot.</summary>
    public const string SnapshotSystemType = "Microsoft:Hyper-V:Snapshot:Realized";

    private readonly HostConnection _connection;
    private ManagementScope? _scope;
    private ManagementScope? _cimScope;

    /// <summary>
    /// Makes a session for one host.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiHostSession(HostConnection connection)
    {
        _connection = connection;
    }

    /// <summary>The connected root\virtualization\v2 scope. Connects on the first use.</summary>
    public ManagementScope Scope => _scope ??= WmiConnector.Connect(_connection, WmiConnector.VirtualizationNamespace);

    /// <summary>The connected root\cimv2 scope, for files and folders on the host. Connects on the first use.</summary>
    public ManagementScope CimScope => _cimScope ??= WmiConnector.Connect(_connection, WmiConnector.CimNamespace);

    /// <summary>
    /// Runs a WQL query and gives the results.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results of the query.</returns>
    public static ManagementObjectCollection Query(ManagementScope scope, string wql)
    {
        var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(wql));
        return searcher.Get();
    }

    /// <summary>
    /// Runs a WQL query in the Hyper-V scope and gives the results.
    /// </summary>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results of the query.</returns>
    public ManagementObjectCollection Query(string wql) => Query(Scope, wql);

    /// <summary>
    /// Gets the one instance of a service class, for example Msvm_VirtualSystemManagementService.
    /// </summary>
    /// <param name="className">The class name.</param>
    /// <returns>The service instance.</returns>
    /// <exception cref="HyperVServiceException">The service is not on the host.</exception>
    public ManagementObject GetSingleton(string className) =>
        Query($"SELECT * FROM {className}").Cast<ManagementObject>().FirstOrDefault()
        ?? throw new HyperVServiceException($"The Hyper-V service {className} is not available on the host.");

    /// <summary>
    /// Gets one virtual machine by its unique ID.
    /// </summary>
    /// <param name="vmId">The unique ID.</param>
    /// <returns>The Msvm_ComputerSystem.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine is not on the host.</exception>
    public ManagementObject GetVirtualMachine(string vmId)
    {
        string wql = $"SELECT * FROM Msvm_ComputerSystem WHERE Name = {WmiText.Quote(vmId)}";
        return Query(wql).Cast<ManagementObject>().FirstOrDefault()
            ?? throw new HyperVServiceException("The virtual machine is not on the host. Refresh the list and try again.");
    }

    /// <summary>
    /// Gets one snapshot of a virtual machine by its InstanceID. The clone and the export of one snapshot use it.
    /// </summary>
    /// <param name="vmId">The unique ID of the virtual machine.</param>
    /// <param name="snapshotId">The InstanceID of the snapshot.</param>
    /// <returns>The Msvm_VirtualSystemSettingData of the snapshot. The caller must dispose it.</returns>
    /// <exception cref="HyperVServiceException">The snapshot is not on the host, or it is not a snapshot of this virtual machine.</exception>
    public ManagementObject GetSnapshot(string vmId, string snapshotId)
    {
        string wql = $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE InstanceID = {WmiText.Quote(snapshotId)}";
        ManagementObject? snapshot = Query(wql).Cast<ManagementObject>().FirstOrDefault();
        if (snapshot is null
            || !string.Equals(snapshot["VirtualSystemIdentifier"] as string, vmId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(snapshot["VirtualSystemType"] as string, SnapshotSystemType, StringComparison.Ordinal))
        {
            snapshot?.Dispose();
            throw new HyperVServiceException("The snapshot is not on the host. Refresh the snapshots, then try again.");
        }

        return snapshot;
    }

    /// <summary>
    /// Gets the Msvm_VirtualSystemSettingData of a computer system or a planned system.
    /// </summary>
    /// <param name="system">The system.</param>
    /// <returns>The system settings.</returns>
    /// <exception cref="HyperVServiceException">The settings cannot be found.</exception>
    public ManagementObject GetSystemSettings(ManagementObject system)
    {
        string wql = $"ASSOCIATORS OF {{{system.Path.Path}}} WHERE AssocClass = Msvm_SettingsDefineState ResultClass = Msvm_VirtualSystemSettingData";
        return Query(wql).Cast<ManagementObject>().FirstOrDefault()
            ?? throw new HyperVServiceException("Cannot read the settings of the virtual machine.");
    }

    /// <summary>
    /// Gets the resource settings of one class that a system settings object has, for example all the
    /// Msvm_StorageAllocationSettingData of a virtual machine.
    /// </summary>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData.</param>
    /// <param name="resultClass">The class of the resource settings.</param>
    /// <returns>The resource settings. The caller must dispose them.</returns>
    public List<ManagementObject> GetResourceSettings(ManagementObject systemSettings, string resultClass)
    {
        string wql = $"ASSOCIATORS OF {{{systemSettings.Path.Path}}} WHERE ResultClass = {resultClass}";
        return Query(wql).Cast<ManagementObject>().ToList();
    }

    /// <summary>
    /// Gets the object of a WMI path that a method gives, or the first affected element of its job when the method ran as a job.
    /// </summary>
    /// <param name="outParams">The output parameters of the method.</param>
    /// <param name="outputName">The name of the output reference, for example "ImportedSystem".</param>
    /// <param name="resultClass">The class of the object, for the job query.</param>
    /// <returns>The object, or null when the method and its job do not give it.</returns>
    public ManagementObject? GetMethodResult(ManagementBaseObject outParams, string outputName, string resultClass)
    {
        if (outParams[outputName] is string path && path.Length > 0)
        {
            var result = new ManagementObject(Scope, new ManagementPath(path), null);
            result.Get();
            return result;
        }

        if (outParams["Job"] is string jobPath && jobPath.Length > 0)
        {
            string wql = $"ASSOCIATORS OF {{{jobPath}}} WHERE ResultClass = {resultClass}";
            return Query(wql).Cast<ManagementObject>().FirstOrDefault();
        }

        return null;
    }

    /// <summary>
    /// Sets a property only when the class has it. Older hosts do not have some properties.
    /// </summary>
    /// <param name="target">The instance.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The value.</param>
    public static void SetIfPresent(ManagementBaseObject target, string name, object value)
    {
        if (target.Properties.Cast<PropertyData>().Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            target[name] = value;
        }
    }

    /// <summary>
    /// Makes sure that a folder is on the host. When it is not, the method makes it: directly for this computer,
    /// or through the administrative share (for example \\host\D$) for a remote host.
    /// </summary>
    /// <param name="folder">The full folder path on the host.</param>
    /// <exception cref="HyperVServiceException">The folder is not there and the method cannot make it.</exception>
    public void EnsureHostFolder(string folder)
    {
        if (HostFolderExists(folder))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(LocalAccessPath(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Check again below and give a clear message.
        }

        if (!HostFolderExists(folder))
        {
            throw new HyperVServiceException($"The folder {folder} is not on {_connection.Host} and cannot be made. Make the folder on the host, then try again.");
        }
    }

    /// <summary>
    /// Gives true when a folder is on the host. A network path (\\server\share) is always true,
    /// because WMI cannot see it. Hyper-V gives an error later when it is not correct.
    /// </summary>
    /// <param name="folder">The full folder path on the host.</param>
    /// <returns>True when the folder is there.</returns>
    public bool HostFolderExists(string folder)
    {
        if (folder.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        string name = HostOperationServiceBase.TrimSeparators(folder);
        foreach (ManagementObject item in Query(CimScope, $"SELECT Name FROM Win32_Directory WHERE Name = {WmiText.Quote(name)}"))
        {
            item.Dispose();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gives true when a file is on the host. A network path (\\server\share) is always false,
    /// because WMI cannot see it. Hyper-V gives an error later when the file is there.
    /// </summary>
    /// <param name="path">The full file path on the host.</param>
    /// <returns>True when the file is there.</returns>
    public bool HostFileExists(string path)
    {
        foreach (ManagementObject item in Query(CimScope, $"SELECT Name FROM CIM_DataFile WHERE Name = {WmiText.Quote(path)}"))
        {
            item.Dispose();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gives the full paths of the files in one folder on the host, for example the .vmcx files in "Virtual Machines".
    /// </summary>
    /// <param name="folder">The full folder path on the host. It must start with a drive letter.</param>
    /// <param name="extension">The file extension without the dot, for example "vmcx".</param>
    /// <returns>The file paths.</returns>
    public List<string> FindHostFiles(string folder, string extension)
    {
        string drive = folder[..2];
        string path = folder[2..].TrimEnd('\\') + "\\";
        string wql = $"SELECT Name FROM CIM_DataFile WHERE Drive = {WmiText.Quote(drive)} AND Path = {WmiText.Quote(path)} AND Extension = {WmiText.Quote(extension)}";

        var files = new List<string>();
        foreach (ManagementObject file in Query(CimScope, wql))
        {
            using (file)
            {
                files.Add((string)file["Name"]);
            }
        }

        return files;
    }

    /// <summary>
    /// Copies one file on the host. For a remote host, the host does the copy, so that the data does not go through this computer.
    /// Then the copy has no progress and cannot stop. A network path (\\server\share) goes through this computer.
    /// </summary>
    /// <param name="source">The full path of the source file.</param>
    /// <param name="target">The full path of the new file. The file must not exist.</param>
    /// <param name="percent">Gets the percent complete.</param>
    /// <param name="cancellationToken">Token to stop the copy.</param>
    /// <exception cref="HyperVServiceException">The source is not on the host, or the host cannot copy it.</exception>
    /// <exception cref="IOException">The copy failed.</exception>
    /// <exception cref="OperationCanceledException">The copy was stopped.</exception>
    public void CopyHostFile(string source, string target, Action<int> percent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_connection.IsLocal || IsNetworkPath(source) || IsNetworkPath(target))
        {
            NativeFileCopy.Copy(LocalAccessPath(source), LocalAccessPath(target), percent, cancellationToken);
            return;
        }

        using ManagementObject file = Query(CimScope, $"SELECT * FROM CIM_DataFile WHERE Name = {WmiText.Quote(source)}").Cast<ManagementObject>().FirstOrDefault()
            ?? throw new HyperVServiceException($"The file {source} is not on {_connection.Host}.");
        using ManagementBaseObject input = file.GetMethodParameters("Copy");
        input["FileName"] = target;
        using ManagementBaseObject result = file.InvokeMethod("Copy", input, null);
        uint code = Convert.ToUInt32(result["ReturnValue"]);
        if (code != 0)
        {
            throw new HyperVServiceException($"The host cannot copy {source} to {target} (CIM_DataFile error {code}).");
        }

        percent(100);
    }

    /// <summary>
    /// Deletes files on the host after an error. Errors of this cleanup are ignored.
    /// </summary>
    /// <param name="paths">The full paths of the files.</param>
    public void DeleteHostFiles(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            TryCleanup(() => DeleteHostFile(path));
        }
    }

    /// <summary>
    /// Deletes one file on the host. A file that is not there is not an error.
    /// For this computer and for a network path the method deletes the file directly. For a remote host it uses CIM_DataFile.Delete.
    /// </summary>
    /// <param name="path">The full path of the file on the host.</param>
    /// <exception cref="IOException">The file is there and cannot be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the file is denied.</exception>
    /// <exception cref="ManagementException">The WMI call failed.</exception>
    public void DeleteHostFile(string path)
    {
        if (_connection.IsLocal || path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            File.Delete(path);
            return;
        }

        foreach (ManagementObject file in Query(CimScope, $"SELECT * FROM CIM_DataFile WHERE Name = {WmiText.Quote(path)}"))
        {
            using (file)
            using (ManagementBaseObject result = file.InvokeMethod("Delete", null, null))
            {
                uint code = Convert.ToUInt32(result["ReturnValue"]);
                if (code != 0)
                {
                    throw new IOException($"The host cannot delete {path} (CIM_DataFile error {code}).");
                }
            }
        }
    }

    /// <summary>
    /// Deletes a folder on the host with all its files and subfolders. Errors of this cleanup are ignored.
    /// The clone service uses it to remove its temporary export.
    /// </summary>
    /// <param name="folder">The full folder path on the host.</param>
    public void DeleteHostFolder(string folder)
    {
        string name = HostOperationServiceBase.TrimSeparators(folder);
        if (name.StartsWith(@"\\", StringComparison.Ordinal))
        {
            // WMI cannot see network paths. Use the share directly.
            TryCleanup(() => Directory.Delete(name, recursive: true));
            return;
        }

        TryCleanup(() =>
        {
            string reference = $"Win32_Directory.Name={WmiText.Quote(name)}";
            foreach (ManagementObject file in Query(CimScope, $"ASSOCIATORS OF {{{reference}}} WHERE AssocClass = CIM_DirectoryContainsFile Role = GroupComponent"))
            {
                using (file)
                {
                    file.InvokeMethod("Delete", null);
                }
            }

            foreach (ManagementObject sub in Query(CimScope, $"ASSOCIATORS OF {{{reference}}} WHERE AssocClass = Win32_SubDirectory Role = GroupComponent"))
            {
                using (sub)
                {
                    DeleteHostFolder((string)sub["Name"]);
                }
            }

            foreach (ManagementObject dir in Query(CimScope, $"SELECT * FROM Win32_Directory WHERE Name = {WmiText.Quote(name)}"))
            {
                using (dir)
                {
                    dir.InvokeMethod("Delete", null);
                }
            }
        });
    }

    /// <summary>
    /// Runs a cleanup action and ignores its WMI, COM and file errors. A cleanup must not hide the first error.
    /// </summary>
    /// <param name="action">The cleanup action.</param>
    public static void TryCleanup(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is ManagementException or HyperVServiceException or System.Runtime.InteropServices.COMException
            or IOException or UnauthorizedAccessException)
        {
            // The item stays. The user can remove it.
        }
    }

    /// <summary>
    /// Gives true for a network path (\\server\share).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a network path.</returns>
    private static bool IsNetworkPath(string path) => path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>
    /// Gives the path that this computer uses to get to a file or folder on the host: the same path for this computer
    /// and for a network path, and the administrative share (for example \\host\D$\...) for a remote host.
    /// </summary>
    /// <param name="path">The full path on the host.</param>
    /// <returns>The path for this computer.</returns>
    private string LocalAccessPath(string path) =>
        _connection.IsLocal || IsNetworkPath(path)
            ? path
            : $@"\\{_connection.Host}\{path[0]}${path[2..]}";
}
