using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Models.Replication;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Replication;

/// <summary>
/// The Hyper-V Replica operations of a host, through WMI (namespace root\virtualization\v2).
/// <list type="bullet">
/// <item>Msvm_ComputerSystem gives the role, the state and the health (ReplicationMode, ReplicationState, ReplicationHealth).
/// Its RequestReplicationStateChange method pauses, resumes and prepares a planned failover.</item>
/// <item>Msvm_ReplicationSettingData has the replication settings of a virtual machine.</item>
/// <item>Msvm_ReplicationService: CreateReplicationRelationship, StartReplication, RemoveReplicationRelationship,
/// TestReplicaSystem, InitiateFailover, CommitFailover, RevertFailover, ReverseReplicationRelationship,
/// ModifyServiceSettings, AddAuthorizationEntry and RemoveAuthorizationEntry.</item>
/// <item>Msvm_ReplicationServiceSettingData and Msvm_ReplicationAuthorizationSettingData have the Replica server settings.</item>
/// </list>
/// All the work runs on a background thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiReplicationService : ReplicationServiceBase
{
    /// <summary>The ReplicationMode value of a test virtual machine.</summary>
    private const ushort TestReplicaMode = 3;

    /// <summary>The RequestedState value of RequestStateChange that turns a virtual machine off.</summary>
    private const ushort PowerOff = 3;

    /// <summary>The EnabledState value of a virtual machine that is off.</summary>
    private const ushort EnabledStateOff = 3;

    private readonly HostConnection _connection;
    private readonly object _sessionLock = new();
    private WmiHostSession? _session;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiReplicationService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task<ReplicaServerSettings> GetServerSettingsCoreAsync(CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject settings = ServerSettingsObject(session);
            return ReplicationWmiValues.ServerFrom(name => Read(settings, name), ReadAuthorization(session));
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task SetServerSettingsCoreAsync(ReplicaServerSettings current, ReplicaServerSettings settings, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject service = session.GetSingleton("Msvm_ReplicationService");
            using (ManagementObject data = ServerSettingsObject(session))
            {
                Apply(data, ReplicationWmiValues.ServerProperties(settings));
                Invoke(service, "ModifyServiceSettings", new() { ["SettingData"] = data.GetText(TextFormat.CimDtd20) }, "Changing the Replica server settings", cancellationToken);
            }

            // Remove the entries that are not in the new list or that changed, then add the new and changed entries.
            var wanted = settings.Authorization.ToDictionary(e => e.PrimaryServer, StringComparer.OrdinalIgnoreCase);
            var existing = current.Authorization.ToDictionary(e => e.PrimaryServer, StringComparer.OrdinalIgnoreCase);
            foreach (ReplicaAuthorizationEntry old in current.Authorization)
            {
                if (!wanted.TryGetValue(old.PrimaryServer, out ReplicaAuthorizationEntry? entry) || !SameEntry(entry, old))
                {
                    Invoke(service, "RemoveAuthorizationEntry", new() { ["AllowedPrimaryHostSystem"] = old.PrimaryServer }, $"Removing {old.PrimaryServer}", cancellationToken);
                }
            }

            using var entryClass = new ManagementClass(session.Scope, new ManagementPath("Msvm_ReplicationAuthorizationSettingData"), null);
            foreach (ReplicaAuthorizationEntry entry in settings.Authorization)
            {
                if (existing.TryGetValue(entry.PrimaryServer, out ReplicaAuthorizationEntry? old) && SameEntry(entry, old))
                {
                    continue;
                }

                session.EnsureHostFolder(entry.StorageLocation);
                using ManagementObject data = entryClass.CreateInstance();
                Apply(data, ReplicationWmiValues.AuthorizationProperties(entry));
                Invoke(service, "AddAuthorizationEntry", new() { ["AuthorizationEntry"] = data.GetText(TextFormat.CimDtd20) }, $"Adding {entry.PrimaryServer}", cancellationToken);
            }
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task<VmReplicationInfo> GetReplicationCoreAsync(string vmId, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject system = session.GetVirtualMachine(vmId);
            return ReadInfo(session, vmId, system);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task CreateRelationshipCoreAsync(VmReplicationInfo info, VmReplicationSettings settings, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject system = session.GetVirtualMachine(info.VmId);
            using ManagementObject service = session.GetSingleton("Msvm_ReplicationService");
            using ManagementObject data = ReplicationSettingsObject(session, system);
            Apply(data, ReplicationWmiValues.SettingsProperties(settings));
            if (Read(data, "IncludedDisks") is not string[] { Length: > 0 })
            {
                // Replicate all the virtual hard disks, as Enable-VMReplication does by default.
                WmiHostSession.SetIfPresent(data, "IncludedDisks", HardDiskPaths(session, system));
            }

            Invoke(
                service,
                "CreateReplicationRelationship",
                new() { ["ComputerSystem"] = system.Path.Path, ["ReplicationSettingData"] = data.GetText(TextFormat.CimDtd20) },
                ReplicationActionText.Step(ReplicationAction.Enable),
                cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task StartInitialReplicationCoreAsync(VmReplicationInfo info, InitialReplication initial, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            if (initial.Method == InitialReplicationMethod.Export)
            {
                session.EnsureHostFolder(initial.ExportPath);
            }

            using ManagementObject system = session.GetVirtualMachine(info.VmId);
            using ManagementObject service = session.GetSingleton("Msvm_ReplicationService");
            Invoke(
                service,
                "StartReplication",
                new()
                {
                    ["ComputerSystem"] = system.Path.Path,
                    ["InitialReplicationType"] = (ushort)initial.Method,
                    ["InitialReplicationExportLocation"] = initial.Method == InitialReplicationMethod.Export ? initial.ExportPath : null,
                    ["StartTime"] = initial.StartTime is { } start ? ManagementDateTimeConverter.ToDmtfDateTime(start) : null,
                },
                ReplicationActionText.Step(ReplicationAction.StartInitialReplication),
                cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task ReverseCoreAsync(VmReplicationInfo info, VmReplicationSettings settings, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            using ManagementObject system = session.GetVirtualMachine(info.VmId);
            using ManagementObject service = session.GetSingleton("Msvm_ReplicationService");
            using ManagementObject data = ReplicationSettingsObject(session, system);
            Apply(data, ReplicationWmiValues.SettingsProperties(settings));
            Invoke(
                service,
                "ReverseReplicationRelationship",
                new() { ["ComputerSystem"] = system.Path.Path, ["ReplicationSettingData"] = data.GetText(TextFormat.CimDtd20) },
                ReplicationActionText.Step(ReplicationAction.Reverse),
                cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task RunActionCoreAsync(VmReplicationInfo info, ReplicationAction action, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            WmiHostSession session = Session();
            string step = ReplicationActionText.Step(action);
            if (ReplicationWmiValues.RequestedState(action) is { } requested)
            {
                using ManagementObject vm = session.GetVirtualMachine(info.VmId);
                Invoke(vm, "RequestReplicationStateChange", new() { ["RequestedState"] = requested }, step, cancellationToken);
                return;
            }

            if (action == ReplicationAction.StopTestFailover)
            {
                DeleteTestSystem(session, info.TestVmId!, cancellationToken);
                return;
            }

            if (action == ReplicationAction.StartInitialReplication)
            {
                StartInitialReplicationCoreAsync(info, InitialReplication.Now, cancellationToken).GetAwaiter().GetResult();
                return;
            }

            string method = action switch
            {
                ReplicationAction.Remove => "RemoveReplicationRelationship",
                ReplicationAction.TestFailover => "TestReplicaSystem",
                ReplicationAction.Failover => "InitiateFailover",
                ReplicationAction.CompleteFailover => "CommitFailover",
                ReplicationAction.CancelFailover => "RevertFailover",
                _ => throw new HyperVServiceException($"Cannot {ReplicationActionText.Verb(action)}: the operation is not known."),
            };

            using ManagementObject system = session.GetVirtualMachine(info.VmId);
            using ManagementObject service = session.GetSingleton("Msvm_ReplicationService");
            var inputs = new Dictionary<string, object?> { ["ComputerSystem"] = system.Path.Path };
            if (action is ReplicationAction.TestFailover or ReplicationAction.Failover)
            {
                // No snapshot: use the latest recovery point.
                inputs["SnapshotSettingData"] = null;
            }

            Invoke(service, method, inputs, step, cancellationToken);
        }, cancellationToken);

    /// <summary>
    /// Reads the replication data of a virtual machine from its Msvm_ComputerSystem and its Msvm_ReplicationSettingData.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="system">The Msvm_ComputerSystem.</param>
    /// <returns>The replication data.</returns>
    private static VmReplicationInfo ReadInfo(WmiHostSession session, string vmId, ManagementObject system)
    {
        string name = system["ElementName"] as string ?? vmId;
        VmReplicationStatus status = VmReplicationStatus.FromWmi(
            WmiSession.ToUInt16(Read(system, "ReplicationMode")),
            WmiSession.ToUInt16(Read(system, "ReplicationState")),
            WmiSession.ToUInt16(Read(system, "ReplicationHealth")));
        ushort enabled = WmiSession.ToUInt16(system["EnabledState"]);
        var power = (VmState)enabled;
        var info = new VmReplicationInfo
        {
            VmId = vmId,
            VmName = name,
            PowerState = enabled == EnabledStateOff ? VmState.Off : Enum.IsDefined(power) ? power : VmState.Other,
            Status = status,
            LastReplicationTime = ReadTime(Read(system, "LastReplicationTime")),
        };

        if (!status.IsEnabled)
        {
            return info;
        }

        using ManagementObject? data = FindReplicationSettings(session, vmId);
        if (data is not null)
        {
            info = info with
            {
                Settings = ReplicationWmiValues.SettingsFrom(n => Read(data, n)),
                PrimaryServer = FirstText(Read(data, "PrimaryConnectionPoint"), Read(data, "PrimaryHostSystem")),
                ReplicaServer = FirstText(Read(data, "RecoveryConnectionPoint"), Read(data, "RecoveryHostSystem")),
            };
        }

        if (status.Mode == VmReplicationMode.Replica && FindTestSystem(session, name) is { } test)
        {
            using (test)
            {
                info = info with { TestVmId = test["Name"] as string, TestVmName = test["ElementName"] as string };
            }
        }

        return info;
    }

    /// <summary>
    /// Finds the Msvm_ReplicationSettingData of the primary relationship of a virtual machine. An extended replication
    /// has a second instance with an InstanceID that ends with "\1"; the method does not take it.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings, or null. The caller disposes them.</returns>
    private static ManagementObject? FindReplicationSettings(WmiHostSession session, string vmId)
    {
        ManagementObject? found = null;
        string wql = $"SELECT * FROM Msvm_ReplicationSettingData WHERE VirtualSystemIdentifier = {WmiText.Quote(vmId)}";
        foreach (ManagementObject item in session.Query(wql))
        {
            bool extended = (item["InstanceID"] as string ?? string.Empty).EndsWith(@"\1", StringComparison.Ordinal);
            if (found is null && !extended)
            {
                found = item;
            }
            else
            {
                item.Dispose();
            }
        }

        return found;
    }

    /// <summary>
    /// Gives the Msvm_ReplicationSettingData to change: the settings of the virtual machine when it has them,
    /// or a new instance.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="system">The Msvm_ComputerSystem.</param>
    /// <returns>The settings object. The caller disposes it.</returns>
    private static ManagementObject ReplicationSettingsObject(WmiHostSession session, ManagementObject system)
    {
        if (FindReplicationSettings(session, (string)system["Name"]) is { } existing)
        {
            return existing;
        }

        using var settingsClass = new ManagementClass(session.Scope, new ManagementPath("Msvm_ReplicationSettingData"), null);
        return settingsClass.CreateInstance();
    }

    /// <summary>
    /// Finds the test virtual machine of a test failover. Hyper-V names it "[name] - Test" and gives it the test replica role.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="replicaName">The name of the Replica virtual machine.</param>
    /// <returns>The test Msvm_ComputerSystem, or null. The caller disposes it.</returns>
    private static ManagementObject? FindTestSystem(WmiHostSession session, string replicaName)
    {
        string wql = $"SELECT * FROM Msvm_ComputerSystem WHERE ReplicationMode = {TestReplicaMode} AND ElementName = {WmiText.Quote(replicaName + " - Test")}";
        try
        {
            return session.Query(wql).Cast<ManagementObject>().FirstOrDefault();
        }
        catch (ManagementException)
        {
            // An old host does not have ReplicationMode in the query.
            return null;
        }
    }

    /// <summary>
    /// Turns off and deletes the test virtual machine of a test failover (PowerShell: Stop-VMFailover).
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="testVmId">The GUID of the test virtual machine.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private static void DeleteTestSystem(WmiHostSession session, string testVmId, CancellationToken cancellationToken)
    {
        using ManagementObject test = session.GetVirtualMachine(testVmId);
        if (WmiSession.ToUInt16(Read(test, "ReplicationMode")) != TestReplicaMode)
        {
            throw new HyperVServiceException("The virtual machine is not a test virtual machine of a test failover.");
        }

        if (WmiSession.ToUInt16(test["EnabledState"]) != EnabledStateOff)
        {
            Invoke(test, "RequestStateChange", new() { ["RequestedState"] = PowerOff }, "Turning off the test virtual machine", cancellationToken);
        }

        using ManagementObject management = session.GetSingleton("Msvm_VirtualSystemManagementService");
        Invoke(management, "DestroySystem", new() { ["AffectedSystem"] = test.Path.Path }, "Deleting the test virtual machine", cancellationToken);
    }

    /// <summary>
    /// Gives the WMI paths of the virtual hard disks of a virtual machine (Msvm_StorageAllocationSettingData).
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="system">The Msvm_ComputerSystem.</param>
    /// <returns>The paths.</returns>
    private static string[] HardDiskPaths(WmiHostSession session, ManagementObject system)
    {
        using ManagementObject vssd = session.GetSystemSettings(system);
        var paths = new List<string>();
        foreach (ManagementObject disk in session.GetResourceSettings(vssd, "Msvm_StorageAllocationSettingData"))
        {
            using (disk)
            {
                if (WmiSession.ToUInt16(disk["ResourceType"]) == WmiHostSession.LogicalDiskResourceType)
                {
                    paths.Add(disk.Path.Path);
                }
            }
        }

        return paths.ToArray();
    }

    /// <summary>
    /// Gives the Msvm_ReplicationServiceSettingData of the host.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <returns>The settings object. The caller disposes it.</returns>
    /// <exception cref="HyperVServiceException">The host does not have Hyper-V Replica.</exception>
    private static ManagementObject ServerSettingsObject(WmiHostSession session) =>
        session.Query("SELECT * FROM Msvm_ReplicationServiceSettingData").Cast<ManagementObject>().FirstOrDefault()
        ?? throw new HyperVServiceException("The host does not have the Hyper-V Replica service.");

    /// <summary>
    /// Reads the authorization entries of the Replica server.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <returns>The entries, in the order of the host.</returns>
    private static List<ReplicaAuthorizationEntry> ReadAuthorization(WmiHostSession session)
    {
        var entries = new List<ReplicaAuthorizationEntry>();
        foreach (ManagementObject item in session.Query("SELECT * FROM Msvm_ReplicationAuthorizationSettingData"))
        {
            using (item)
            {
                entries.Add(ReplicationWmiValues.AuthorizationFrom(n => Read(item, n)));
            }
        }

        return entries;
    }

    /// <summary>
    /// Tells if two authorization entries have the same values. The compare ignores case.
    /// </summary>
    /// <param name="a">The first entry.</param>
    /// <param name="b">The second entry.</param>
    /// <returns>True when the entries are the same.</returns>
    private static bool SameEntry(ReplicaAuthorizationEntry a, ReplicaAuthorizationEntry b) =>
        string.Equals(a.StorageLocation, b.StorageLocation, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.TrustGroup, b.TrustGroup, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sets the properties that the WMI object has. An old host does not have some properties.
    /// </summary>
    /// <param name="target">The WMI object.</param>
    /// <param name="values">The values, by property name.</param>
    private static void Apply(ManagementBaseObject target, IReadOnlyDictionary<string, object> values)
    {
        foreach ((string name, object value) in values)
        {
            WmiHostSession.SetIfPresent(target, name, value);
        }
    }

    /// <summary>
    /// Calls a method and waits for its job. The method blocks.
    /// </summary>
    /// <param name="target">The WMI object.</param>
    /// <param name="method">The method name.</param>
    /// <param name="inputs">The input parameters.</param>
    /// <param name="step">The step text for the error message.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private static void Invoke(ManagementObject target, string method, Dictionary<string, object?> inputs, string step, CancellationToken cancellationToken) =>
        WmiMethodRunner.Invoke(target, method, inputs, step, null, 0, 100, cancellationToken).Dispose();

    /// <summary>
    /// Reads a property, or gives null when the object does not have it.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null.</returns>
    private static object? Read(ManagementBaseObject item, string name)
    {
        try
        {
            return item[name];
        }
        catch (ManagementException)
        {
            return null;
        }
    }

    /// <summary>
    /// Changes a WMI date and time to local time. The "no time" value of WMI (the year 1601) gives null.
    /// </summary>
    /// <param name="value">The WMI datetime text.</param>
    /// <returns>The local time, or null.</returns>
    private static DateTime? ReadTime(object? value)
    {
        if (value is not string { Length: > 0 } text)
        {
            return null;
        }

        try
        {
            DateTime time = ManagementDateTimeConverter.ToDateTime(text);
            return time.Year <= 1601 ? null : time;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gives the first value that is a text with characters.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The text, or an empty text.</returns>
    private static string FirstText(params object?[] values) =>
        values.OfType<string>().Select(v => v.Trim()).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

    /// <summary>
    /// Makes the host session one time and keeps it. The session connects when a query needs it.
    /// </summary>
    /// <returns>The host session.</returns>
    private WmiHostSession Session()
    {
        lock (_sessionLock)
        {
            return _session ??= new WmiHostSession(_connection);
        }
    }
}
