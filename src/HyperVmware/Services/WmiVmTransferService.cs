using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services;

/// <summary>
/// Exports and imports Hyper-V virtual machines through WMI (namespace root\virtualization\v2).
/// The host does the file work, so the service works with local and remote hosts.
/// </summary>
/// <remarks>
/// Export: Msvm_VirtualSystemManagementService.ExportSystemDefinition.
/// Import: ImportSystemDefinition makes a planned system. For a copy, the service changes the data folders
/// of the planned system and copies each disk with Msvm_ImageManagementService.ConvertVirtualHardDisk.
/// Then ValidatePlannedSystem and RealizePlannedSystem make the real virtual machine.
/// When a step fails, the service removes the planned system.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmTransferService : VmTransferServiceBase
{
    private const string VirtualHardDisksFolder = "Virtual Hard Disks";
    private const ushort LogicalDiskResourceType = 31;
    private const ushort DifferencingDiskType = 4;
    private const ushort DynamicDiskType = 3;

    private readonly HostConnection _connection;
    private ManagementScope? _scope;
    private ManagementScope? _cimScope;

    /// <summary>
    /// Makes a service for one host. The service connects when it does the first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmTransferService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task ExportCoreAsync(
        string vmId, VmExportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject vm = GetVirtualMachine(scope, vmId);
            using ManagementObject service = GetSingleton(scope, "Msvm_VirtualSystemManagementService");
            using ManagementObject settings = GetExportSettings(scope, vm);

            settings["CopySnapshotConfiguration"] = (byte)options.Snapshots;
            settings["CopyVmStorage"] = true;
            settings["CopyVmRuntimeInformation"] = true;
            settings["CreateVmExportSubdirectory"] = options.CreateSubfolder;
            SetIfPresent(settings, "CaptureLiveState", (byte)options.LiveState);

            string folder = VmTransferServiceBase.TrimSeparators(options.DestinationFolder);
            EnsureHostFolder(folder);

            WmiMethodRunner.Invoke(
                service,
                "ExportSystemDefinition",
                new Dictionary<string, object?>
                {
                    ["ComputerSystem"] = vm.Path.Path,
                    ["ExportDirectory"] = folder,
                    ["ExportSettingData"] = settings.GetText(TextFormat.WmiDtd20),
                },
                "Exporting the virtual machine",
                progress,
                0,
                99,
                cancellationToken);
        }, cancellationToken);
    }

    /// <inheritdoc />
    protected override Task<string> ImportCoreAsync(
        VmImportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject service = GetSingleton(scope, "Msvm_VirtualSystemManagementService");

            progress?.Report(new VmTransferProgress(1, "Finding the configuration file"));
            string configFile = FindConfigurationFile(options.SourcePath);
            string exportFolder = VmTransferServiceBase.ImportSourceFolder(options.SourcePath);

            ManagementBaseObject imported = WmiMethodRunner.Invoke(
                service,
                "ImportSystemDefinition",
                new Dictionary<string, object?>
                {
                    ["SystemDefinitionFile"] = configFile,
                    ["SnapshotFolder"] = Path.Combine(exportFolder, "Snapshots"),
                    ["GenerateNewSystemIdentifier"] = options.GeneratesNewId,
                },
                "Reading the configuration",
                progress,
                2,
                5,
                cancellationToken);

            using ManagementObject planned = GetPlannedSystem(scope, imported);
            var copiedDisks = new List<string>();

            try
            {
                using ManagementObject systemSettings = GetSystemSettings(scope, planned);

                if (options.CopiesFiles)
                {
                    PrepareCopy(scope, planned, systemSettings, options.DestinationFolder!);
                }

                if (!string.IsNullOrWhiteSpace(options.NewName))
                {
                    systemSettings["ElementName"] = options.NewName.Trim();
                }

                if (options.CopiesFiles || !string.IsNullOrWhiteSpace(options.NewName))
                {
                    ModifySystemSettings(service, systemSettings, progress, cancellationToken);
                }

                if (options.CopiesFiles)
                {
                    CopyDisks(scope, service, systemSettings, options.DestinationFolder!, copiedDisks, progress, cancellationToken);
                }

                string name = systemSettings["ElementName"] as string ?? "virtual machine";
                string plannedPath = planned.Path.Path;
                WmiMethodRunner.Invoke(
                    service,
                    "ValidatePlannedSystem",
                    new Dictionary<string, object?> { ["PlannedSystem"] = plannedPath },
                    "Checking the virtual machine",
                    progress,
                    90,
                    93,
                    cancellationToken);

                WmiMethodRunner.Invoke(
                    service,
                    "RealizePlannedSystem",
                    new Dictionary<string, object?> { ["PlannedSystem"] = plannedPath },
                    "Registering the virtual machine",
                    progress,
                    93,
                    99,
                    cancellationToken);

                return name;
            }
            catch
            {
                DestroyPlannedSystem(service, planned);
                DeleteHostFiles(copiedDisks);
                throw;
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Gets the connected Hyper-V scope. Connects on the first call.
    /// </summary>
    /// <returns>The connected scope.</returns>
    private ManagementScope Scope() =>
        _scope ??= WmiConnector.Connect(_connection, WmiConnector.VirtualizationNamespace);

    /// <summary>
    /// Gets the connected root\cimv2 scope, for files and folders on the host. Connects on the first call.
    /// </summary>
    /// <returns>The connected scope.</returns>
    private ManagementScope CimScope() =>
        _cimScope ??= WmiConnector.Connect(_connection, WmiConnector.CimNamespace);

    /// <summary>
    /// Finds the configuration file to import. A file path is used as it is.
    /// For a folder, the service looks for one .vmcx file (or one .xml file on older hosts) in "Virtual Machines".
    /// </summary>
    /// <param name="sourcePath">The import source on the host.</param>
    /// <returns>The full path of the configuration file.</returns>
    /// <exception cref="HyperVServiceException">There is no configuration file, or there is more than one.</exception>
    private string FindConfigurationFile(string sourcePath)
    {
        string source = VmTransferServiceBase.TrimSeparators(sourcePath);
        if (VmTransferServiceBase.HasConfigurationExtension(source))
        {
            return source;
        }

        string folder = Path.Combine(VmTransferServiceBase.ImportSourceFolder(source), "Virtual Machines");
        if (folder.Length < 3 || folder[1] != ':')
        {
            throw new HyperVServiceException("For a network path, select the configuration file (.vmcx) in the \"Virtual Machines\" folder.");
        }

        string drive = folder[..2];
        string path = folder[2..].TrimEnd('\\') + "\\";

        foreach (string extension in new[] { "vmcx", "xml" })
        {
            string wql = $"SELECT Name FROM CIM_DataFile WHERE Drive = {WmiText.Quote(drive)} AND Path = {WmiText.Quote(path)} AND Extension = {WmiText.Quote(extension)}";
            var files = new List<string>();
            foreach (ManagementObject file in Query(CimScope(), wql))
            {
                using (file)
                {
                    files.Add((string)file["Name"]);
                }
            }

            if (files.Count == 1)
            {
                return files[0];
            }

            if (files.Count > 1)
            {
                throw new HyperVServiceException($"The folder {folder} has more than one virtual machine. Select the configuration file to import.");
            }
        }

        throw new HyperVServiceException($"No virtual machine configuration file is in {folder}. Select the folder of an export.");
    }

    /// <summary>
    /// Prepares a planned system for a copy. The method stops the import when the system has snapshots,
    /// and sets the configuration, snapshot and smart paging folders to the destination folder.
    /// The caller must save <paramref name="systemSettings"/> with ModifySystemSettings.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="planned">The planned system.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the planned system.</param>
    /// <param name="destination">The destination folder.</param>
    /// <exception cref="HyperVServiceException">The planned system has snapshots.</exception>
    private void PrepareCopy(ManagementScope scope, ManagementObject planned, ManagementObject systemSettings, string destination)
    {
        string wql = $"ASSOCIATORS OF {{{planned.Path.Path}}} WHERE AssocClass = Msvm_SnapshotOfVirtualSystem";
        foreach (ManagementObject snapshot in Query(scope, wql))
        {
            snapshot.Dispose();
            throw new HyperVServiceException(
                "This version cannot copy a virtual machine with snapshots. Use \"Register in place\", or export the virtual machine again without snapshots.");
        }

        string folder = VmTransferServiceBase.TrimSeparators(destination);
        EnsureHostFolder(folder);
        EnsureHostFolder(Path.Combine(folder, VirtualHardDisksFolder));

        systemSettings["ConfigurationDataRoot"] = folder;
        SetIfPresent(systemSettings, "SnapshotDataRoot", folder);
        SetIfPresent(systemSettings, "SwapFileDataRoot", folder);
    }

    /// <summary>
    /// Copies each virtual hard disk of a planned system to "Virtual Hard Disks" in the destination folder,
    /// and changes the disk path in the planned system to the copy.
    /// A differencing disk becomes a dynamic disk, because the copy has the data of all its parents.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the planned system.</param>
    /// <param name="destination">The destination folder.</param>
    /// <param name="copiedDisks">Gets the path of each copy, so that the caller can remove the copies after an error.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private static void CopyDisks(
        ManagementScope scope,
        ManagementObject service,
        ManagementObject systemSettings,
        string destination,
        List<string> copiedDisks,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        using ManagementObject images = GetSingleton(scope, "Msvm_ImageManagementService");
        string diskFolder = Path.Combine(VmTransferServiceBase.TrimSeparators(destination), VirtualHardDisksFolder);

        string wql = $"ASSOCIATORS OF {{{systemSettings.Path.Path}}} WHERE ResultClass = Msvm_StorageAllocationSettingData";
        List<ManagementObject> disks = Query(scope, wql).Cast<ManagementObject>()
            .Where(d => Convert.ToUInt16(d["ResourceType"]) == LogicalDiskResourceType
                && d["HostResource"] is string[] { Length: > 0 } paths
                && !string.IsNullOrWhiteSpace(paths[0]))
            .ToList();

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const int first = 6;
        const int last = 89;

        for (int i = 0; i < disks.Count; i++)
        {
            using ManagementObject disk = disks[i];
            string source = ((string[])disk["HostResource"])[0];
            string target = Path.Combine(diskFolder, UniqueFileName(source, usedNames));
            int from = first + ((last - first) * i / disks.Count);
            int to = first + ((last - first) * (i + 1) / disks.Count);
            string step = $"Copying disk {i + 1} of {disks.Count}";

            WmiMethodRunner.Invoke(
                images,
                "ConvertVirtualHardDisk",
                new Dictionary<string, object?>
                {
                    ["SourcePath"] = source,
                    ["VirtualDiskSettingData"] = CopyDiskSettings(scope, images, source, target),
                },
                step,
                progress,
                from,
                to,
                cancellationToken);
            copiedDisks.Add(target);

            disk["HostResource"] = new[] { target };
            WmiMethodRunner.Invoke(
                service,
                "ModifyResourceSettings",
                new Dictionary<string, object?> { ["ResourceSettings"] = new[] { disk.GetText(TextFormat.WmiDtd20) } },
                step,
                progress,
                to,
                to,
                cancellationToken);
        }
    }

    /// <summary>
    /// Makes the Msvm_VirtualHardDiskSettingData for a copy of a disk. The copy has the same format as the source.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="images">The Msvm_ImageManagementService.</param>
    /// <param name="source">The path of the source disk.</param>
    /// <param name="target">The path of the copy.</param>
    /// <returns>The settings as CIM-XML text.</returns>
    private static string CopyDiskSettings(ManagementScope scope, ManagementObject images, string source, string target)
    {
        ManagementBaseObject inParams = images.GetMethodParameters("GetVirtualHardDiskSettingData");
        inParams["Path"] = source;
        ManagementBaseObject result = images.InvokeMethod("GetVirtualHardDiskSettingData", inParams, null);
        string? current = result["SettingData"] as string;

        ushort type = ReadUInt16(current, "Type", DynamicDiskType);
        ushort format = ReadUInt16(current, "Format", 0);

        using var diskClass = new ManagementClass(scope, new ManagementPath("Msvm_VirtualHardDiskSettingData"), null);
        using ManagementObject settings = diskClass.CreateInstance();
        settings["Path"] = target;
        settings["Type"] = type == DifferencingDiskType ? DynamicDiskType : type;
        if (format != 0)
        {
            settings["Format"] = format;
        }

        return settings.GetText(TextFormat.WmiDtd20);
    }

    /// <summary>
    /// Reads one number property from an embedded instance in CIM-XML form.
    /// </summary>
    /// <param name="embedded">The CIM-XML text. Can be null.</param>
    /// <param name="name">The property name.</param>
    /// <param name="fallback">The value to use when the property is missing.</param>
    /// <returns>The value.</returns>
    private static ushort ReadUInt16(string? embedded, string name, ushort fallback)
    {
        IReadOnlyList<string> values = WmiText.ReadProperty(embedded is null ? null : new[] { embedded }, name);
        return values.Count > 0 && ushort.TryParse(values[0], out ushort value) ? value : fallback;
    }

    /// <summary>
    /// Gives a file name for a disk copy that is not used by another disk of the same import.
    /// </summary>
    /// <param name="source">The source disk path.</param>
    /// <param name="usedNames">The names that are used. The method adds the new name.</param>
    /// <returns>The file name, for example "disk.vhdx" or "disk (2).vhdx".</returns>
    private static string UniqueFileName(string source, HashSet<string> usedNames)
    {
        string name = Path.GetFileName(source);
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);

        // A differencing disk (.avhdx) becomes a normal disk.
        if (extension.StartsWith(".a", StringComparison.OrdinalIgnoreCase))
        {
            extension = "." + extension[2..];
        }

        string candidate = stem + extension;
        for (int n = 2; !usedNames.Add(candidate); n++)
        {
            candidate = $"{stem} ({n}){extension}";
        }

        return candidate;
    }

    /// <summary>
    /// Saves changed system settings of a planned system with ModifySystemSettings.
    /// </summary>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="systemSettings">The changed Msvm_VirtualSystemSettingData.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private static void ModifySystemSettings(
        ManagementObject service, ManagementObject systemSettings, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        WmiMethodRunner.Invoke(
            service,
            "ModifySystemSettings",
            new Dictionary<string, object?> { ["SystemSettings"] = systemSettings.GetText(TextFormat.WmiDtd20) },
            "Changing the virtual machine settings",
            progress,
            5,
            6,
            cancellationToken);
    }

    /// <summary>
    /// Removes a planned system after an error. Errors of this cleanup are ignored.
    /// </summary>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="planned">The planned system.</param>
    private static void DestroyPlannedSystem(ManagementObject service, ManagementObject planned)
    {
        try
        {
            WmiMethodRunner.Invoke(
                service,
                "DestroySystem",
                new Dictionary<string, object?> { ["AffectedSystem"] = planned.Path.Path },
                "Removing the planned virtual machine",
                null,
                0,
                0,
                CancellationToken.None);
        }
        catch (Exception ex) when (ex is HyperVServiceException or ManagementException)
        {
            // The planned system stays. Hyper-V removes planned systems when the host restarts.
        }
    }

    /// <summary>
    /// Deletes files on the host after an error. Errors of this cleanup are ignored.
    /// </summary>
    /// <param name="paths">The full paths of the files.</param>
    private void DeleteHostFiles(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            try
            {
                foreach (ManagementObject file in Query(CimScope(), $"SELECT * FROM CIM_DataFile WHERE Name = {WmiText.Quote(path)}"))
                {
                    using (file)
                    {
                        file.InvokeMethod("Delete", null);
                    }
                }
            }
            catch (Exception ex) when (ex is ManagementException or HyperVServiceException or System.Runtime.InteropServices.COMException)
            {
                // The file stays. The user can delete it.
            }
        }
    }

    /// <summary>
    /// Makes sure that a folder is on the host. When it is not, the method makes it: directly for this computer,
    /// or through the administrative share (for example \\host\D$) for a remote host.
    /// </summary>
    /// <param name="folder">The full folder path on the host.</param>
    /// <exception cref="HyperVServiceException">The folder is not there and the method cannot make it.</exception>
    private void EnsureHostFolder(string folder)
    {
        if (HostFolderExists(folder))
        {
            return;
        }

        try
        {
            string localPath = _connection.IsLocal || folder.StartsWith(@"\\", StringComparison.Ordinal)
                ? folder
                : $@"\\{_connection.Host}\{folder[0]}${folder[2..]}";
            Directory.CreateDirectory(localPath);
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
    private bool HostFolderExists(string folder)
    {
        if (folder.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        string name = VmTransferServiceBase.TrimSeparators(folder);
        foreach (ManagementObject item in Query(CimScope(), $"SELECT Name FROM Win32_Directory WHERE Name = {WmiText.Quote(name)}"))
        {
            item.Dispose();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gets one virtual machine by its unique ID.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vmId">The unique ID.</param>
    /// <returns>The Msvm_ComputerSystem.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine is not on the host.</exception>
    private static ManagementObject GetVirtualMachine(ManagementScope scope, string vmId)
    {
        string wql = $"SELECT * FROM Msvm_ComputerSystem WHERE Name = {WmiText.Quote(vmId)}";
        return Query(scope, wql).Cast<ManagementObject>().FirstOrDefault()
            ?? throw new HyperVServiceException("The virtual machine is not on the host. Refresh the list and try again.");
    }

    /// <summary>
    /// Gets the export settings of a virtual machine, with the default values from the host.
    /// When the host does not give them, the method makes a new instance.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vm">The Msvm_ComputerSystem.</param>
    /// <returns>The Msvm_VirtualSystemExportSettingData.</returns>
    private static ManagementObject GetExportSettings(ManagementScope scope, ManagementObject vm)
    {
        string wql = $"ASSOCIATORS OF {{{vm.Path.Path}}} WHERE AssocClass = Msvm_SystemExportSettingData ResultClass = Msvm_VirtualSystemExportSettingData";
        ManagementObject? existing = Query(scope, wql).Cast<ManagementObject>().FirstOrDefault();
        if (existing is not null)
        {
            return existing;
        }

        using var settingsClass = new ManagementClass(scope, new ManagementPath("Msvm_VirtualSystemExportSettingData"), null);
        return settingsClass.CreateInstance();
    }

    /// <summary>
    /// Gets the planned system that ImportSystemDefinition made. The method uses the ImportedSystem output.
    /// When the method ran as a job, it uses the job's affected element.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="outParams">The output parameters of ImportSystemDefinition.</param>
    /// <returns>The Msvm_PlannedComputerSystem.</returns>
    /// <exception cref="HyperVServiceException">The planned system cannot be found.</exception>
    private static ManagementObject GetPlannedSystem(ManagementScope scope, ManagementBaseObject outParams)
    {
        if (outParams["ImportedSystem"] is string path && path.Length > 0)
        {
            var planned = new ManagementObject(scope, new ManagementPath(path), null);
            planned.Get();
            return planned;
        }

        if (outParams["Job"] is string jobPath && jobPath.Length > 0)
        {
            string wql = $"ASSOCIATORS OF {{{jobPath}}} WHERE ResultClass = Msvm_PlannedComputerSystem";
            ManagementObject? planned = Query(scope, wql).Cast<ManagementObject>().FirstOrDefault();
            if (planned is not null)
            {
                return planned;
            }
        }

        throw new HyperVServiceException("Hyper-V read the configuration, but did not give the planned virtual machine.");
    }

    /// <summary>
    /// Gets the Msvm_VirtualSystemSettingData of a computer system or a planned system.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="system">The system.</param>
    /// <returns>The system settings.</returns>
    /// <exception cref="HyperVServiceException">The settings cannot be found.</exception>
    private static ManagementObject GetSystemSettings(ManagementScope scope, ManagementObject system)
    {
        string wql = $"ASSOCIATORS OF {{{system.Path.Path}}} WHERE AssocClass = Msvm_SettingsDefineState ResultClass = Msvm_VirtualSystemSettingData";
        return Query(scope, wql).Cast<ManagementObject>().FirstOrDefault()
            ?? throw new HyperVServiceException("Cannot read the settings of the imported virtual machine.");
    }

    /// <summary>
    /// Gets the one instance of a service class, for example Msvm_VirtualSystemManagementService.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="className">The class name.</param>
    /// <returns>The service instance.</returns>
    /// <exception cref="HyperVServiceException">The service is not on the host.</exception>
    private static ManagementObject GetSingleton(ManagementScope scope, string className) =>
        Query(scope, $"SELECT * FROM {className}").Cast<ManagementObject>().FirstOrDefault()
        ?? throw new HyperVServiceException($"The Hyper-V service {className} is not available on the host.");

    /// <summary>
    /// Sets a property only when the class has it. Older hosts do not have some properties.
    /// </summary>
    /// <param name="target">The instance.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The value.</param>
    private static void SetIfPresent(ManagementBaseObject target, string name, object value)
    {
        if (target.Properties.Cast<PropertyData>().Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            target[name] = value;
        }
    }

    /// <summary>
    /// Runs a WQL query and gives the results.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results of the query.</returns>
    private static ManagementObjectCollection Query(ManagementScope scope, string wql)
    {
        var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(wql));
        return searcher.Get();
    }
}
