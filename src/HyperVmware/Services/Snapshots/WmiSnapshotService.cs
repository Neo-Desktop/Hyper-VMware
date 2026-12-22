using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Reads and changes Hyper-V checkpoints through WMI (namespace root\virtualization\v2).
/// It uses Msvm_VirtualSystemSnapshotService to take, apply and delete checkpoints, and
/// Msvm_VirtualSystemManagementService to rename them. All the methods run on a background thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiSnapshotService : SnapshotServiceBase
{
    private const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";
    private const string SnapshotTypePrefix = "Microsoft:Hyper-V:Snapshot:";
    private const string StandardSnapshotType = "Microsoft:Hyper-V:Snapshot:Realized";

    /// <summary>The SnapshotType value of CreateSnapshot for a full checkpoint.</summary>
    private const ushort FullSnapshot = 2;

    /// <summary>The RequestedState value of RequestStateChange that turns a virtual machine off.</summary>
    private const ushort StateOff = 3;

    private readonly HostConnection _connection;
    private readonly object _scopeLock = new();
    private ManagementScope? _scope;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiSnapshotService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task<VmSnapshotList> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken) =>
        Task.Run(() => ReadSnapshots(Scope(), vmId, cancellationToken), cancellationToken);

    /// <inheritdoc />
    protected override Task<string> TakeCoreAsync(string vmId, string name, string notes, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject system = GetComputerSystem(scope, vmId);
            using ManagementObject service = GetSingleton(scope, "Msvm_VirtualSystemSnapshotService");

            using ManagementBaseObject output = WmiMethodRunner.Invoke(
                service,
                "CreateSnapshot",
                new Dictionary<string, object?> { ["AffectedSystem"] = system.Path.Path, ["SnapshotType"] = FullSnapshot },
                "Take snapshot",
                null,
                0,
                100,
                cancellationToken);

            // When the method runs as a job, ResultingSnapshot is empty. The new checkpoint is then the
            // parent of the current state, because a new checkpoint always becomes the current checkpoint.
            string? id = SnapshotWmiText.FromObjectPath(output["ResultingSnapshot"] as string)
                ?? ReadCurrentSnapshotId(scope, vmId)
                ?? throw new HyperVServiceException("The host made the snapshot, but did not give its ID.");

            using ManagementObject settings = GetSnapshotSettings(scope, vmId, id);
            Rename(scope, settings, name, notes, cancellationToken);
            return id;
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task ApplyCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken) =>
        ApplyAsync(vmId, snapshotId, onlyWhenOff: false, cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// Hyper-V refuses ApplySnapshot for a virtual machine that is on. Thus, a start between the state check and the call
    /// gives an error and does not lose data.
    /// </remarks>
    protected override Task ApplyWhenOffCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken) =>
        ApplyAsync(vmId, snapshotId, onlyWhenOff: true, cancellationToken);

    /// <summary>
    /// Goes to a checkpoint.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="onlyWhenOff">True to give an error when the virtual machine is not off. False to turn it off first.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    private Task ApplyAsync(string vmId, string snapshotId, bool onlyWhenOff, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject settings = GetSnapshotSettings(scope, vmId, snapshotId);
            using ManagementObject system = GetComputerSystem(scope, vmId);

            // Hyper-V applies a checkpoint only when the virtual machine is off or saved.
            // VMware also discards the running state when it reverts, so turn the machine off first.
            var state = (VmState)Convert.ToUInt16(system["EnabledState"] ?? 0);
            if (onlyWhenOff && state != VmState.Off)
            {
                throw NotOffError();
            }

            if (state is not (VmState.Off or VmState.Saved))
            {
                WmiMethodRunner.Invoke(
                    system,
                    "RequestStateChange",
                    new Dictionary<string, object?> { ["RequestedState"] = StateOff },
                    "Turn off the virtual machine",
                    null,
                    0,
                    50,
                    cancellationToken).Dispose();
            }

            using ManagementObject service = GetSingleton(scope, "Msvm_VirtualSystemSnapshotService");
            WmiMethodRunner.Invoke(
                service,
                "ApplySnapshot",
                new Dictionary<string, object?> { ["Snapshot"] = settings.Path.Path },
                "Go to snapshot",
                null,
                50,
                100,
                cancellationToken).Dispose();
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task DeleteCoreAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject settings = GetSnapshotSettings(scope, vmId, snapshotId);
            using ManagementObject service = GetSingleton(scope, "Msvm_VirtualSystemSnapshotService");

            // DestroySnapshot merges the differencing disk into the children. DestroySnapshotTree deletes the subtree.
            (string method, string parameter) = includeChildren
                ? ("DestroySnapshotTree", "SnapshotSettingData")
                : ("DestroySnapshot", "AffectedSnapshot");

            WmiMethodRunner.Invoke(
                service,
                method,
                new Dictionary<string, object?> { [parameter] = settings.Path.Path },
                "Delete snapshot",
                null,
                0,
                100,
                cancellationToken).Dispose();
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task UpdateCoreAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            using ManagementObject settings = GetSnapshotSettings(scope, vmId, snapshotId);
            Rename(scope, settings, name, notes, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<VmThumbnail?> GetThumbnailCoreAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken) =>
        Task.Run(() => WmiThumbnails.Read(Scope(), SnapshotSettingsQuery(snapshotId), width, height), cancellationToken);

    /// <summary>
    /// Reads all the Msvm_VirtualSystemSettingData of one virtual machine with one query:
    /// the realized settings (its Parent is the current checkpoint) and the checkpoints.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The checkpoints.</returns>
    private static VmSnapshotList ReadSnapshots(ManagementScope scope, string vmId, CancellationToken cancellationToken)
    {
        var snapshots = new List<VmSnapshot>();
        string? currentId = null;
        bool found = false;

        // IsAutomaticSnapshot is not on hosts before Windows 10 version 1709. A query that names it fails there, so get all the properties.
        string wql = "SELECT * "
            + $"FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemIdentifier = '{vmId}'";

        foreach (ManagementObject item in WmiSession.Query(scope, wql))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (item)
            {
                string type = item["VirtualSystemType"] as string ?? string.Empty;
                string? parentId = SnapshotWmiText.FromObjectPath(item["Parent"] as string);

                if (type == RealizedSystemType)
                {
                    found = true;
                    currentId = parentId;
                    continue;
                }

                if (!type.StartsWith(SnapshotTypePrefix, StringComparison.Ordinal)
                    || SnapshotWmiText.FromInstanceId(item["InstanceID"] as string) is not { } id)
                {
                    continue;
                }

                snapshots.Add(new VmSnapshot(
                    id,
                    parentId,
                    item["ElementName"] as string ?? id,
                    item["Notes"] is string[] lines ? string.Join(Environment.NewLine, lines) : string.Empty,
                    ToLocalTime(item["CreationTime"] as string),
                    type == StandardSnapshotType ? SnapshotKind.Standard : SnapshotKind.Recovery,
                    WmiObjects.ReadBool(item, "IsAutomaticSnapshot")));
            }
        }

        if (!found)
        {
            throw new HyperVServiceException("The virtual machine does not exist. Another user or program possibly deleted it.");
        }

        return new VmSnapshotList(vmId, snapshots, currentId);
    }

    /// <summary>
    /// Reads the checkpoint that the current state of a virtual machine comes from.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The checkpoint GUID, or null when there is none.</returns>
    private static string? ReadCurrentSnapshotId(ManagementScope scope, string vmId)
    {
        using ManagementObject? realized = WmiSession.First(scope,
            $"SELECT Parent FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = '{RealizedSystemType}' AND VirtualSystemIdentifier = '{vmId}'");
        return SnapshotWmiText.FromObjectPath(realized?["Parent"] as string);
    }

    /// <summary>
    /// Sets the name and the description of a checkpoint with ModifySystemSettings.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="settings">The Msvm_VirtualSystemSettingData of the checkpoint.</param>
    /// <param name="name">The new name.</param>
    /// <param name="notes">The new description.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private static void Rename(ManagementScope scope, ManagementObject settings, string name, string notes, CancellationToken cancellationToken)
    {
        settings["ElementName"] = name;
        settings["Notes"] = new[] { notes };

        using ManagementObject service = GetSingleton(scope, "Msvm_VirtualSystemManagementService");
        WmiMethodRunner.Invoke(
            service,
            "ModifySystemSettings",
            new Dictionary<string, object?> { ["SystemSettings"] = settings.GetText(TextFormat.CimDtd20) },
            "Rename snapshot",
            null,
            0,
            100,
            cancellationToken).Dispose();
    }

    /// <summary>
    /// Gets the Msvm_VirtualSystemSettingData of a checkpoint and checks that it belongs to the virtual machine.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <returns>The settings object.</returns>
    /// <exception cref="HyperVServiceException">The checkpoint does not exist.</exception>
    private static ManagementObject GetSnapshotSettings(ManagementScope scope, string vmId, string snapshotId)
    {
        ManagementObject? settings = WmiSession.First(scope, SnapshotSettingsQuery(snapshotId));
        if (settings is null
            || !string.Equals(settings["VirtualSystemIdentifier"] as string, vmId, StringComparison.OrdinalIgnoreCase)
            || !(settings["VirtualSystemType"] as string ?? string.Empty).StartsWith(SnapshotTypePrefix, StringComparison.Ordinal))
        {
            settings?.Dispose();
            throw new HyperVServiceException("The snapshot does not exist. Another user or program possibly deleted it.");
        }

        return settings;
    }

    /// <summary>
    /// Makes the WQL query that finds the settings of a checkpoint.
    /// </summary>
    /// <param name="snapshotId">The checkpoint GUID. The base class checked that it is a GUID.</param>
    /// <returns>The query text.</returns>
    private static string SnapshotSettingsQuery(string snapshotId) =>
        "SELECT * FROM Msvm_VirtualSystemSettingData WHERE InstanceID = "
        + WmiText.Quote(SnapshotWmiText.ToInstanceId(Guid.Parse(snapshotId)));

    /// <summary>
    /// Gets the Msvm_ComputerSystem of a virtual machine.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The computer system object.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine does not exist.</exception>
    private static ManagementObject GetComputerSystem(ManagementScope scope, string vmId) =>
        WmiSession.First(scope, $"SELECT * FROM Msvm_ComputerSystem WHERE Name = '{vmId}'")
        ?? throw new HyperVServiceException("The virtual machine does not exist. Another user or program possibly deleted it.");

    /// <summary>
    /// Gets the single instance of a Hyper-V service class.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="className">The class name.</param>
    /// <returns>The service object.</returns>
    /// <exception cref="HyperVServiceException">The host does not have the service.</exception>
    private static ManagementObject GetSingleton(ManagementScope scope, string className) =>
        WmiSession.First(scope, $"SELECT * FROM {className}")
        ?? throw new HyperVServiceException($"The host does not have the Hyper-V service {className}.");

    /// <summary>
    /// Changes a CIM datetime text to local time.
    /// </summary>
    /// <param name="value">The CIM datetime text, or null.</param>
    /// <returns>The local time, or <see cref="DateTime.MinValue"/> when the value is missing or not correct.</returns>
    private static DateTime ToLocalTime(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return DateTime.MinValue;
        }

        try
        {
            return ManagementDateTimeConverter.ToDateTime(value);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or FormatException)
        {
            return DateTime.MinValue;
        }
    }

    /// <summary>
    /// Gets the connected scope. Connects the first time.
    /// </summary>
    /// <returns>The connected scope.</returns>
    private ManagementScope Scope()
    {
        lock (_scopeLock)
        {
            return _scope ??= WmiConnector.Connect(_connection, WmiConnector.VirtualizationNamespace);
        }
    }
}
