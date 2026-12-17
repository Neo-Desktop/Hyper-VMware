using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services;

/// <summary>
/// Makes full clones and linked clones of Hyper-V virtual machines through WMI (namespace root\virtualization\v2).
/// The host does all file work, so the service works with local and remote hosts.
/// </summary>
/// <remarks>
/// Steps:
/// 1. Get a stable source: an existing snapshot, a new snapshot (Msvm_VirtualSystemSnapshotService.CreateSnapshot),
///    or, for a full clone of a virtual machine that is off, the current disks.
/// 2. Export only the configuration of the source to a temporary folder (ExportSystemDefinition with CopyVmStorage off).
///    The export refers to the disks of the source. It does not copy them.
/// 3. Import the configuration as a planned system with a new unique ID (<see cref="WmiPlannedClone"/>).
///    Each disk becomes a full copy (<see cref="FullCopyDiskProvisioner"/>) or a differencing disk whose parent is the
///    snapshot disk (<see cref="DifferencingDiskProvisioner"/>).
/// 4. Remove the temporary folder, and the temporary snapshot of a full clone.
/// When a step fails, the service removes the planned system, the new disks, the temporary folder and the new snapshot.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmCloneService : VmCloneServiceBase
{
    /// <summary>Msvm_VirtualSystemSettingData.VirtualSystemType of a normal snapshot.</summary>
    private const string SnapshotSystemType = "Microsoft:Hyper-V:Snapshot:Realized";

    /// <summary>CreateSnapshot SnapshotType: a full snapshot (the type that Checkpoint-VM makes).</summary>
    private const ushort FullSnapshotType = 2;

    /// <summary>CopySnapshotConfiguration: export only the current state.</summary>
    private const byte ExportNoSnapshots = 1;

    /// <summary>CopySnapshotConfiguration: export one snapshot as the state of a new virtual machine.</summary>
    private const byte ExportOneSnapshot = 2;

    private readonly WmiHostSession _session;

    /// <summary>
    /// Makes a service for one host. The service connects when it does the first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmCloneService(HostConnection connection)
    {
        _session = new WmiHostSession(connection);
    }

    /// <inheritdoc />
    protected override Task<IReadOnlyList<VmSnapshotInfo>> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        return Task.Run<IReadOnlyList<VmSnapshotInfo>>(() =>
        {
            string wql = "SELECT InstanceID, ElementName, CreationTime, Parent FROM Msvm_VirtualSystemSettingData"
                + $" WHERE VirtualSystemIdentifier = {WmiText.Quote(vmId)} AND VirtualSystemType = {WmiText.Quote(SnapshotSystemType)}";

            var list = new List<VmSnapshotInfo>();
            foreach (ManagementObject item in _session.Query(wql))
            {
                using (item)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    DateTime created = item["CreationTime"] is string dmtf && dmtf.Length > 0
                        ? ManagementDateTimeConverter.ToDateTime(dmtf)
                        : DateTime.MinValue;
                    string? parent = item["Parent"] is string parentPath ? WmiText.ReadPathKey(parentPath, "InstanceID") : null;
                    list.Add(new VmSnapshotInfo((string)item["InstanceID"], item["ElementName"] as string ?? "Snapshot", created, parent));
                }
            }

            return list.OrderBy(s => s.Created).ToList();
        }, cancellationToken);
    }

    /// <inheritdoc />
    protected override Task<VmCloneResult> CloneCoreAsync(
        string vmId,
        VmCloneOptions options,
        CloneSourcePlan plan,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            string name = options.Name.Trim();
            string destination = TrimSeparators(options.DestinationFolder);
            string staging = Path.Combine(destination, $".clone-{Guid.NewGuid():N}");

            using ManagementObject vm = _session.GetVirtualMachine(vmId);
            ManagementObject? snapshot = null;
            ManagementObject? madeSnapshot = null;

            try
            {
                _session.EnsureHostFolder(destination);

                // 1. A stable source: 0-8 percent.
                switch (plan)
                {
                    case CloneSourcePlan.ExistingSnapshot:
                        snapshot = GetSnapshot(vmId, options.SnapshotId!);
                        break;
                    case CloneSourcePlan.NewSnapshotKept:
                    case CloneSourcePlan.TemporarySnapshot:
                        snapshot = madeSnapshot = CreateSnapshot(vm, SnapshotNameFor(plan, name)!, progress, cancellationToken);
                        break;
                }

                // 2. The configuration of the source: 8-12 percent.
                ExportConfiguration(vm, snapshot, staging, progress, cancellationToken);
                string configFile = WmiPlannedImport.FindConfigurationFile(_session, staging);

                // 3. The new virtual machine: 12-95 percent.
                var import = new WmiPlannedClone(_session, configFile, Path.Combine(staging, "Snapshots"), name)
                {
                    DestinationFolder = destination,
                    Disks = options.Type == VmCloneType.Linked ? new DifferencingDiskProvisioner() : new FullCopyDiskProvisioner(),
                };
                string cloneName = import.Run(new ScaledProgress(progress, 12, 95), cancellationToken);

                // 4. A full clone does not need the temporary snapshot: 95-99 percent.
                string? warning = null;
                if (plan == CloneSourcePlan.TemporarySnapshot && madeSnapshot is not null)
                {
                    warning = TryDestroySnapshot(madeSnapshot, progress)
                        ? null
                        : $"The clone is complete, but the temporary snapshot \"{SnapshotNameFor(plan, name)}\" of the source cannot be removed. Delete it in Hyper-V Manager.";

                    // The snapshot is not needed now. Do not remove it again after an error.
                    madeSnapshot = null;
                }

                return new VmCloneResult(cloneName, plan == CloneSourcePlan.NewSnapshotKept ? SnapshotNameFor(plan, name) : null, warning);
            }
            catch
            {
                if (madeSnapshot is not null)
                {
                    TryDestroySnapshot(madeSnapshot, null);
                }

                throw;
            }
            finally
            {
                _session.DeleteHostFolder(staging);

                // A snapshot that the clone made is also in "snapshot", so one Dispose is sufficient.
                snapshot?.Dispose();
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Gets one snapshot of a virtual machine by its InstanceID.
    /// </summary>
    /// <param name="vmId">The unique ID of the virtual machine.</param>
    /// <param name="snapshotId">The InstanceID of the snapshot.</param>
    /// <returns>The Msvm_VirtualSystemSettingData of the snapshot.</returns>
    /// <exception cref="HyperVServiceException">The snapshot is not on the host, or it is not a snapshot of this virtual machine.</exception>
    private ManagementObject GetSnapshot(string vmId, string snapshotId)
    {
        string wql = $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE InstanceID = {WmiText.Quote(snapshotId)}";
        ManagementObject? snapshot = _session.Query(wql).Cast<ManagementObject>().FirstOrDefault();
        if (snapshot is null
            || !string.Equals(snapshot["VirtualSystemIdentifier"] as string, vmId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(snapshot["VirtualSystemType"] as string, SnapshotSystemType, StringComparison.Ordinal))
        {
            snapshot?.Dispose();
            throw new HyperVServiceException("The snapshot is not on the host. Close the wizard, then try again.");
        }

        return snapshot;
    }

    /// <summary>
    /// Makes a full snapshot of a virtual machine and gives it a name. The virtual machine can be on or off.
    /// Hyper-V uses the checkpoint type of the virtual machine (production or standard).
    /// </summary>
    /// <param name="vm">The Msvm_ComputerSystem.</param>
    /// <param name="snapshotName">The name of the new snapshot.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The Msvm_VirtualSystemSettingData of the new snapshot.</returns>
    /// <exception cref="HyperVServiceException">Hyper-V cannot make the snapshot, for example because checkpoints are off.</exception>
    private ManagementObject CreateSnapshot(ManagementObject vm, string snapshotName, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        using ManagementObject snapshotService = _session.GetSingleton("Msvm_VirtualSystemSnapshotService");
        ManagementBaseObject result = WmiMethodRunner.Invoke(
            snapshotService,
            "CreateSnapshot",
            new Dictionary<string, object?>
            {
                ["AffectedSystem"] = vm.Path.Path,
                ["SnapshotType"] = FullSnapshotType,
            },
            "Making a snapshot of the source",
            progress,
            1,
            7,
            cancellationToken);

        ManagementObject snapshot = _session.GetMethodResult(result, "ResultingSnapshot", "Msvm_VirtualSystemSettingData")
            ?? throw new HyperVServiceException("Hyper-V made the snapshot, but did not give it. Look in the snapshot manager, then try again.");

        try
        {
            using ManagementObject service = _session.GetSingleton("Msvm_VirtualSystemManagementService");
            snapshot["ElementName"] = snapshotName;
            WmiMethodRunner.Invoke(
                service,
                "ModifySystemSettings",
                new Dictionary<string, object?> { ["SystemSettings"] = snapshot.GetText(TextFormat.WmiDtd20) },
                "Naming the snapshot",
                progress,
                7,
                8,
                cancellationToken);
        }
        catch (HyperVServiceException)
        {
            // The name is only a help for the user. The clone can continue with the default name.
        }

        return snapshot;
    }

    /// <summary>
    /// Exports only the configuration of the source to a temporary folder. The export refers to the disks of the
    /// snapshot (or to the current disks when <paramref name="snapshot"/> is null) and does not copy them.
    /// It also does not copy the saved state, so the clone starts from off.
    /// </summary>
    /// <param name="vm">The Msvm_ComputerSystem.</param>
    /// <param name="snapshot">The snapshot to export, or null to export the current state.</param>
    /// <param name="folder">The temporary folder on the host.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private void ExportConfiguration(
        ManagementObject vm, ManagementObject? snapshot, string folder, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        using ManagementObject service = _session.GetSingleton("Msvm_VirtualSystemManagementService");
        using ManagementObject settings = WmiVmTransferService.GetExportSettings(_session, vm);

        settings["CopySnapshotConfiguration"] = snapshot is null ? ExportNoSnapshots : ExportOneSnapshot;
        if (snapshot is not null)
        {
            settings["SnapshotVirtualSystem"] = snapshot.Path.Path;
        }

        settings["CopyVmStorage"] = false;
        settings["CopyVmRuntimeInformation"] = false;
        settings["CreateVmExportSubdirectory"] = false;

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
            "Reading the configuration of the source",
            progress,
            8,
            12,
            cancellationToken);
    }

    /// <summary>
    /// Removes a snapshot that the clone made. Hyper-V merges its disk into the next disk in the chain.
    /// The method does not stop on a cancel, because a half-removed snapshot is worse than a slow end.
    /// </summary>
    /// <param name="snapshot">The Msvm_VirtualSystemSettingData of the snapshot.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <returns>True when the snapshot is removed.</returns>
    private bool TryDestroySnapshot(ManagementObject snapshot, IProgress<VmTransferProgress>? progress)
    {
        bool removed = false;
        WmiHostSession.TryCleanup(() =>
        {
            using ManagementObject snapshotService = _session.GetSingleton("Msvm_VirtualSystemSnapshotService");
            WmiMethodRunner.Invoke(
                snapshotService,
                "DestroySnapshot",
                new Dictionary<string, object?> { ["AffectedSnapshot"] = snapshot.Path.Path },
                "Removing the temporary snapshot",
                progress,
                95,
                99,
                CancellationToken.None);
            removed = true;
        });

        return removed;
    }
}
