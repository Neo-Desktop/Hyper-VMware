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
/// Export: Msvm_VirtualSystemManagementService.ExportSystemDefinition. To export one snapshot as a new virtual machine,
/// CopySnapshotConfiguration is 2 and SnapshotVirtualSystem is the path of the snapshot settings.
/// Import: <see cref="WmiPlannedImport"/> makes a planned system with ImportSystemDefinition. For a copy, it changes the data folders
/// of the planned system and copies each disk with <see cref="FullCopyDiskProvisioner"/>. When there are snapshots, it copies
/// the disk files without a change, so that the snapshots stay.
/// Then ValidatePlannedSystem and RealizePlannedSystem make the real virtual machine.
/// When a step fails, it removes the planned system.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmTransferService : VmTransferServiceBase
{
    private readonly WmiHostSession _session;

    /// <summary>
    /// Makes a service for one host. The service connects when it does the first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmTransferService(HostConnection connection)
    {
        _session = new WmiHostSession(connection);
    }

    /// <inheritdoc />
    protected override Task ExportCoreAsync(
        string vmId, VmExportOptions options, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            using ManagementObject vm = _session.GetVirtualMachine(vmId);
            using ManagementObject service = _session.GetSingleton("Msvm_VirtualSystemManagementService");
            using ManagementObject settings = GetExportSettings(_session, vm);
            using ManagementObject? snapshot = options.SnapshotId is { } snapshotId ? _session.GetSnapshot(vmId, snapshotId) : null;

            settings["CopySnapshotConfiguration"] = (byte)options.Snapshots;
            if (snapshot is not null)
            {
                // Export one snapshot: the snapshot becomes the current state of the exported virtual machine.
                settings["SnapshotVirtualSystem"] = snapshot.Path.Path;
            }

            settings["CopyVmStorage"] = true;
            settings["CopyVmRuntimeInformation"] = true;
            settings["CreateVmExportSubdirectory"] = options.CreateSubfolder;
            WmiHostSession.SetIfPresent(settings, "CaptureLiveState", (byte)options.LiveState);

            string folder = TrimSeparators(options.DestinationFolder);
            _session.EnsureHostFolder(folder);

            WmiMethodRunner.Invoke(
                service,
                "ExportSystemDefinition",
                new Dictionary<string, object?>
                {
                    ["ComputerSystem"] = vm.Path.Path,
                    ["ExportDirectory"] = folder,
                    ["ExportSettingData"] = settings.GetText(TextFormat.WmiDtd20),
                },
                snapshot is null ? "Exporting the virtual machine" : "Exporting the snapshot",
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
            progress?.Report(new VmTransferProgress(1, "Finding the configuration file"));
            string configFile = WmiPlannedImport.FindConfigurationFile(_session, options.SourcePath);
            string exportFolder = ImportSourceFolder(options.SourcePath);

            var import = new WmiPlannedImport(_session, configFile, System.IO.Path.Combine(exportFolder, "Snapshots"))
            {
                GenerateNewId = options.GeneratesNewId,
                DestinationFolder = options.CopiesFiles ? options.DestinationFolder : null,
                Disks = options.CopiesFiles ? new FullCopyDiskProvisioner() : null,
                NewName = options.NewName,
                CopiesSnapshots = true,
                ReconnectsSwitches = true,
                SwitchSelection = options.SwitchSelection,
            };

            return import.Run(progress, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>
    /// Gets the export settings of a virtual machine, with the default values from the host.
    /// When the host does not give them, the method makes a new instance.
    /// The clone service also uses this method for its configuration-only export.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="vm">The Msvm_ComputerSystem.</param>
    /// <returns>The Msvm_VirtualSystemExportSettingData.</returns>
    internal static ManagementObject GetExportSettings(WmiHostSession session, ManagementObject vm)
    {
        string wql = $"ASSOCIATORS OF {{{vm.Path.Path}}} WHERE AssocClass = Msvm_SystemExportSettingData ResultClass = Msvm_VirtualSystemExportSettingData";
        ManagementObject? existing = session.Query(wql).Cast<ManagementObject>().FirstOrDefault();
        if (existing is not null)
        {
            return existing;
        }

        using var settingsClass = new ManagementClass(session.Scope, new ManagementPath("Msvm_VirtualSystemExportSettingData"), null);
        return settingsClass.CreateInstance();
    }
}
