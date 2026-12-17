using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Makes a virtual machine from a configuration file through a planned system:
/// ImportSystemDefinition, then changes to the planned system, then ValidatePlannedSystem and RealizePlannedSystem.
/// When a step fails, the class removes the planned system and the disks that it made.
/// The import service uses this class directly. The clone service uses the subclass <see cref="WmiPlannedClone"/>.
/// </summary>
/// <remarks>
/// The progress of <see cref="Run"/> goes from 0 to 99 percent:
/// read 0-5, settings 5-6, disks 6-89, check 90-93, register 93-99.
/// </remarks>
[SupportedOSPlatform("windows")]
public class WmiPlannedImport
{
    /// <summary>The name of the disk subfolder, the same as in Hyper-V Manager.</summary>
    public const string VirtualHardDisksFolder = "Virtual Hard Disks";

    /// <summary>The overall percent when the first disk starts.</summary>
    protected const int DisksFirstPercent = 6;

    /// <summary>The overall percent when the last disk is complete.</summary>
    protected const int DisksLastPercent = 89;

    /// <summary>
    /// Makes the import for one configuration file.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="configurationFile">The full path of the .vmcx (or .xml) file on the host.</param>
    /// <param name="snapshotFolder">The folder of the snapshot files of the export.</param>
    public WmiPlannedImport(WmiHostSession session, string configurationFile, string snapshotFolder)
    {
        Session = session;
        ConfigurationFile = configurationFile;
        SnapshotFolder = snapshotFolder;
    }

    /// <summary>The full path of the configuration file on the host.</summary>
    public string ConfigurationFile { get; }

    /// <summary>The folder of the snapshot files of the export.</summary>
    public string SnapshotFolder { get; }

    /// <summary>True to give the new virtual machine a new unique ID.</summary>
    public bool GenerateNewId { get; init; }

    /// <summary>
    /// The folder for the configuration, the snapshots and the disks. Null registers the virtual machine where it is.
    /// </summary>
    public string? DestinationFolder { get; init; }

    /// <summary>
    /// How to make the new disks in <see cref="DestinationFolder"/>. Null keeps the disks where they are.
    /// </summary>
    public WmiDiskProvisioner? Disks { get; init; }

    /// <summary>The new display name, or null to keep the name.</summary>
    public string? NewName { get; init; }

    /// <summary>The host session.</summary>
    protected WmiHostSession Session { get; }

    /// <summary>
    /// Finds the configuration file to import. A file path is used as it is.
    /// For a folder, the method looks for one .vmcx file (or one .xml file on older hosts) in "Virtual Machines".
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="sourcePath">The import source on the host.</param>
    /// <returns>The full path of the configuration file.</returns>
    /// <exception cref="HyperVServiceException">There is no configuration file, or there is more than one.</exception>
    public static string FindConfigurationFile(WmiHostSession session, string sourcePath)
    {
        string source = HostOperationServiceBase.TrimSeparators(sourcePath);
        if (VmTransferServiceBase.HasConfigurationExtension(source))
        {
            return source;
        }

        string folder = Path.Combine(VmTransferServiceBase.ImportSourceFolder(source), "Virtual Machines");
        if (folder.Length < 3 || folder[1] != ':')
        {
            throw new HyperVServiceException("For a network path, select the configuration file (.vmcx) in the \"Virtual Machines\" folder.");
        }

        foreach (string extension in new[] { "vmcx", "xml" })
        {
            List<string> files = session.FindHostFiles(folder, extension);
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
    /// Runs the import. This method blocks. Call it on a background thread.
    /// </summary>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The display name of the new virtual machine.</returns>
    /// <exception cref="HyperVServiceException">A step failed.</exception>
    /// <exception cref="OperationCanceledException">The operation was stopped.</exception>
    public string Run(IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        using ManagementObject service = Session.GetSingleton("Msvm_VirtualSystemManagementService");

        ManagementBaseObject imported = WmiMethodRunner.Invoke(
            service,
            "ImportSystemDefinition",
            new Dictionary<string, object?>
            {
                ["SystemDefinitionFile"] = ConfigurationFile,
                ["SnapshotFolder"] = SnapshotFolder,
                ["GenerateNewSystemIdentifier"] = GenerateNewId,
            },
            "Reading the configuration",
            progress,
            2,
            5,
            cancellationToken);

        using ManagementObject planned = Session.GetMethodResult(imported, "ImportedSystem", "Msvm_PlannedComputerSystem")
            ?? throw new HyperVServiceException("Hyper-V read the configuration, but did not give the planned virtual machine.");
        var madeDisks = new List<string>();

        try
        {
            using ManagementObject systemSettings = Session.GetSystemSettings(planned);
            bool changed = false;

            if (DestinationFolder is not null)
            {
                MoveToDestination(planned, systemSettings, DestinationFolder);
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(NewName))
            {
                systemSettings["ElementName"] = NewName.Trim();
                changed = true;
            }

            if (changed)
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

            if (Disks is not null && DestinationFolder is not null)
            {
                ReplaceDisks(service, systemSettings, Disks, DestinationFolder, madeDisks, progress, cancellationToken);
            }

            CustomizePlannedSystem(service, systemSettings, progress, cancellationToken);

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
            Session.DeleteHostFiles(madeDisks);
            throw;
        }
    }

    /// <summary>
    /// Gives the file name of the new disk for one source disk. The default keeps the source name and
    /// changes a snapshot extension (.avhdx) to the normal extension. The caller makes the name unique.
    /// </summary>
    /// <param name="source">The path of the source disk.</param>
    /// <param name="index">The disk number, from 0.</param>
    /// <returns>The file name with the extension.</returns>
    protected virtual string DiskFileName(string source, int index) =>
        Path.GetFileNameWithoutExtension(source) + WmiDiskProvisioner.NormalExtension(Path.GetExtension(source));

    /// <summary>
    /// Changes the planned system after the disks are ready and before Hyper-V checks it.
    /// The default does nothing. <see cref="WmiPlannedClone"/> gives new MAC addresses here.
    /// </summary>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the planned system.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    protected virtual void CustomizePlannedSystem(
        ManagementObject service, ManagementObject systemSettings, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
    }

    /// <summary>
    /// Saves changed resource settings, for example a disk path or a network adapter, with ModifyResourceSettings.
    /// </summary>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="resource">The changed resource settings.</param>
    /// <param name="step">The progress text.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="percent">The overall percent of the step.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    protected static void ModifyResource(
        ManagementObject service, ManagementObject resource, string step, IProgress<VmTransferProgress>? progress, int percent, CancellationToken cancellationToken)
    {
        WmiMethodRunner.Invoke(
            service,
            "ModifyResourceSettings",
            new Dictionary<string, object?> { ["ResourceSettings"] = new[] { resource.GetText(TextFormat.WmiDtd20) } },
            step,
            progress,
            percent,
            percent,
            cancellationToken);
    }

    /// <summary>
    /// Gives a file name that is not used by another disk of the same operation: "disk.vhdx", then "disk (2).vhdx".
    /// </summary>
    /// <param name="name">The wanted file name.</param>
    /// <param name="usedNames">The names that are used. The method adds the new name.</param>
    /// <returns>The unique file name.</returns>
    public static string UniqueFileName(string name, ISet<string> usedNames)
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        string candidate = name;
        for (int n = 2; !usedNames.Add(candidate); n++)
        {
            candidate = $"{stem} ({n}){extension}";
        }

        return candidate;
    }

    /// <summary>
    /// Prepares a planned system for a new folder. The method stops when the system has snapshots,
    /// and sets the configuration, snapshot and smart paging folders to the destination folder.
    /// The caller must save <paramref name="systemSettings"/> with ModifySystemSettings.
    /// </summary>
    /// <param name="planned">The planned system.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the planned system.</param>
    /// <param name="destination">The destination folder.</param>
    /// <exception cref="HyperVServiceException">The planned system has snapshots.</exception>
    private void MoveToDestination(ManagementObject planned, ManagementObject systemSettings, string destination)
    {
        string wql = $"ASSOCIATORS OF {{{planned.Path.Path}}} WHERE AssocClass = Msvm_SnapshotOfVirtualSystem";
        foreach (ManagementObject snapshot in Session.Query(wql))
        {
            snapshot.Dispose();
            throw new HyperVServiceException(
                "This version cannot copy a virtual machine with snapshots. Use \"Register in place\", or export the virtual machine again without snapshots.");
        }

        string folder = HostOperationServiceBase.TrimSeparators(destination);
        Session.EnsureHostFolder(folder);
        Session.EnsureHostFolder(Path.Combine(folder, VirtualHardDisksFolder));

        systemSettings["ConfigurationDataRoot"] = folder;
        WmiHostSession.SetIfPresent(systemSettings, "SnapshotDataRoot", folder);
        WmiHostSession.SetIfPresent(systemSettings, "SwapFileDataRoot", folder);
    }

    /// <summary>
    /// Makes a new disk for each virtual hard disk of the planned system in "Virtual Hard Disks" of the destination folder,
    /// and changes the disk path in the planned system to the new disk.
    /// </summary>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="systemSettings">The Msvm_VirtualSystemSettingData of the planned system.</param>
    /// <param name="provisioner">Makes each new disk.</param>
    /// <param name="destination">The destination folder.</param>
    /// <param name="madeDisks">Gets the path of each new disk, so that the caller can remove them after an error.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private void ReplaceDisks(
        ManagementObject service,
        ManagementObject systemSettings,
        WmiDiskProvisioner provisioner,
        string destination,
        List<string> madeDisks,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        using ManagementObject images = Session.GetSingleton("Msvm_ImageManagementService");
        string diskFolder = Path.Combine(HostOperationServiceBase.TrimSeparators(destination), VirtualHardDisksFolder);

        List<ManagementObject> disks = Session.GetResourceSettings(systemSettings, "Msvm_StorageAllocationSettingData")
            .Where(d => Convert.ToUInt16(d["ResourceType"]) == WmiHostSession.LogicalDiskResourceType
                && d["HostResource"] is string[] { Length: > 0 } paths
                && !string.IsNullOrWhiteSpace(paths[0]))
            .ToList();

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < disks.Count; i++)
        {
            using ManagementObject disk = disks[i];
            string source = ((string[])disk["HostResource"])[0];
            string target = Path.Combine(diskFolder, UniqueFileName(DiskFileName(source, i), usedNames));
            int from = DisksFirstPercent + ((DisksLastPercent - DisksFirstPercent) * i / disks.Count);
            int to = DisksFirstPercent + ((DisksLastPercent - DisksFirstPercent) * (i + 1) / disks.Count);
            string step = provisioner.StepText(i, disks.Count);

            provisioner.Provision(Session, images, source, target, step, progress, from, to, cancellationToken);
            madeDisks.Add(target);

            disk["HostResource"] = new[] { target };
            ModifyResource(service, disk, step, progress, to, cancellationToken);
        }
    }

    /// <summary>
    /// Removes a planned system after an error. Errors of this cleanup are ignored.
    /// </summary>
    /// <param name="service">The Msvm_VirtualSystemManagementService.</param>
    /// <param name="planned">The planned system.</param>
    private static void DestroyPlannedSystem(ManagementObject service, ManagementObject planned)
    {
        // When the cleanup fails, the planned system stays. Hyper-V removes planned systems when the host restarts.
        WmiHostSession.TryCleanup(() => WmiMethodRunner.Invoke(
            service,
            "DestroySystem",
            new Dictionary<string, object?> { ["AffectedSystem"] = planned.Path.Path },
            "Removing the planned virtual machine",
            null,
            0,
            0,
            CancellationToken.None));
    }
}
