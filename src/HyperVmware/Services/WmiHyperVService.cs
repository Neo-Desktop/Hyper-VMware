using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Services.Wmi;
using static HyperVmware.Services.WmiHost;

namespace HyperVmware.Services;

/// <summary>
/// Reads Hyper-V virtual machines through the WMI namespace root\virtualization\v2.
/// This service works with the local host and with remote hosts.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiHyperVService : IHyperVService
{
    private const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";

    private readonly HostConnection _connection;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _settingsPaths = new(StringComparer.OrdinalIgnoreCase);
    private ManagementScope? _scope;
    private ManagementObject? _managementService;

    /// <summary>
    /// Makes a new service for one host. The service does not connect until
    /// <see cref="ConnectAsync"/> is called.
    /// </summary>
    /// <param name="connection">The host and the credentials to use.</param>
    public WmiHyperVService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <summary>The host and the credentials of this service.</summary>
    public HostConnection Connection => _connection;

    /// <summary>The connected WMI scope. Null until <see cref="ConnectAsync"/> completes. Other services of the same host use it.</summary>
    internal ManagementScope? Scope => _scope;

    /// <inheritdoc />
    public string HostDisplayName => _connection.IsLocal ? Environment.MachineName : _connection.Host;

    /// <inheritdoc />
    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() => { _scope = WmiHost.Connect(_connection, HostDisplayName); }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<VirtualMachine>> GetVirtualMachinesAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<VirtualMachine>>(() =>
        {
            ManagementScope scope = _scope
                ?? throw new HyperVServiceException("The service is not connected. Call ConnectAsync first.");

            try
            {
                var settings = ReadSystemSettings(scope);
                var memory = ReadResourceSettings(scope, "Msvm_MemorySettingData");
                var processors = ReadResourceSettings(scope, "Msvm_ProcessorSettingData");
                var security = ReadOptionalSettings(scope, "Msvm_SecuritySettingData");

                var result = new List<VirtualMachine>();
                foreach (ManagementObject system in Query(scope, "SELECT * FROM Msvm_ComputerSystem"))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using (system)
                    {
                        string id = system["Name"] as string ?? string.Empty;

                        // The host itself is also an Msvm_ComputerSystem. Only virtual machines have a GUID name.
                        if (!Guid.TryParse(id, out _))
                        {
                            continue;
                        }

                        result.Add(BuildVirtualMachine(id, system, settings, memory, processors, security));
                    }
                }

                result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
                return result;
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
            {
                throw new HyperVServiceException($"Cannot read virtual machines from {HostDisplayName}: {ex.Message}", ex);
            }
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<VmThumbnail?> GetThumbnailAsync(string vmId, int width, int height, CancellationToken cancellationToken = default)
    {
        return Task.Run<VmThumbnail?>(() =>
        {
            ManagementScope scope = _scope
                ?? throw new HyperVServiceException("The service is not connected. Call ConnectAsync first.");

            // The identifier goes into a WQL query. Accept only a GUID, so that the query text is safe.
            string? id = SafeGuid(vmId);
            if (id is null)
            {
                return null;
            }

            try
            {
                // The VNC server asks for many pictures each second. Keep the management service and the
                // settings path of each virtual machine, so that each picture needs one WMI call only.
                ManagementObject? service = _managementService ??= WmiSession.First(scope, "SELECT * FROM Msvm_VirtualSystemManagementService");
                if (service is null)
                {
                    return null;
                }

                if (!_settingsPaths.TryGetValue(id, out string? settingsPath))
                {
                    using ManagementObject? settings = WmiSession.First(scope,
                        "SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = "
                        + $"'{RealizedSystemType}' AND VirtualSystemIdentifier = '{id}'");
                    if (settings is null)
                    {
                        return null;
                    }

                    settingsPath = settings.Path.Path;
                    _settingsPaths[id] = settingsPath;
                }

                using ManagementBaseObject input = service.GetMethodParameters("GetVirtualSystemThumbnailImage");
                input["TargetSystem"] = settingsPath;
                input["WidthPixels"] = (ushort)width;
                input["HeightPixels"] = (ushort)height;

                using ManagementBaseObject output = service.InvokeMethod("GetVirtualSystemThumbnailImage", input, null);
                uint code = Convert.ToUInt32(output["ReturnValue"]);
                if (code != 0 || output["ImageData"] is not byte[] data || data.Length < width * height * 2)
                {
                    return null;
                }

                return new VmThumbnail(width, height, data);
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
            {
                // The host gives no picture in some states (for example, off). This is not an error for the user.
                // Forget the cached path, because the settings can change (for example, after an import).
                _settingsPaths.TryRemove(id, out _);
                return null;
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Makes a <see cref="VirtualMachine"/> from one Msvm_ComputerSystem instance and the settings that apply to it.
    /// </summary>
    /// <param name="id">The virtual machine GUID.</param>
    /// <param name="system">The Msvm_ComputerSystem instance.</param>
    /// <param name="settings">The realized system settings, keyed by virtual machine GUID.</param>
    /// <param name="memory">The memory settings, keyed by virtual machine GUID.</param>
    /// <param name="processors">The processor settings, keyed by virtual machine GUID.</param>
    /// <param name="security">The security settings, keyed by virtual machine GUID. Empty on hosts without them.</param>
    /// <returns>The virtual machine data.</returns>
    private static VirtualMachine BuildVirtualMachine(
        string id,
        ManagementBaseObject system,
        IReadOnlyDictionary<string, SystemSettings> settings,
        IReadOnlyDictionary<string, ManagementBaseObject> memory,
        IReadOnlyDictionary<string, ManagementBaseObject> processors,
        IReadOnlyDictionary<string, ManagementBaseObject> security)
    {
        settings.TryGetValue(id, out SystemSettings? vssd);
        memory.TryGetValue(id, out ManagementBaseObject? mem);
        processors.TryGetValue(id, out ManagementBaseObject? cpu);
        security.TryGetValue(id, out ManagementBaseObject? sec);

        var state = (VmState)WmiSession.ToUInt16(system["EnabledState"]);
        ulong onTimeMs = ToUInt64(system["OnTimeInMilliseconds"]);

        return new VirtualMachine
        {
            Id = id,
            Name = system["ElementName"] as string ?? id,
            State = Enum.IsDefined(state) ? state : VmState.Other,
            Uptime = state == VmState.Running ? TimeSpan.FromMilliseconds(onTimeMs) : TimeSpan.Zero,
            ProcessorCount = (int)ToUInt64(cpu?["VirtualQuantity"]),
            MemoryMB = (long)ToUInt64(mem?["VirtualQuantity"]),
            DynamicMemory = mem?["DynamicMemoryEnabled"] is true,
            Generation = vssd?.Generation ?? 0,
            ConfigurationVersion = vssd?.Version ?? string.Empty,
            Notes = vssd?.Notes ?? string.Empty,
            Health = HealthText(WmiSession.ToUInt16(system["HealthState"])),
            Protection = VmProtectionRules.From(
                sec?["TpmEnabled"] is true,
                sec?["EncryptStateAndVmMigrationTraffic"] is true,
                ReadOptional(sec, "ShieldingRequested") is true),

            // Msvm_ComputerSystem has the replication values, so the summary page shows them without an extra query.
            Replication = VmReplicationStatus.FromWmi(
                WmiSession.ToUInt16(ReadOptional(system, "ReplicationMode")),
                WmiSession.ToUInt16(ReadOptional(system, "ReplicationState")),
                WmiSession.ToUInt16(ReadOptional(system, "ReplicationHealth"))),
        };
    }

    /// <summary>
    /// Reads the realized Msvm_VirtualSystemSettingData of all virtual machines.
    /// Snapshot settings are not included.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The settings, keyed by virtual machine GUID.</returns>
    private static Dictionary<string, SystemSettings> ReadSystemSettings(ManagementScope scope)
    {
        var map = new Dictionary<string, SystemSettings>(StringComparer.OrdinalIgnoreCase);
        string wql = $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = '{RealizedSystemType}'";

        foreach (ManagementObject item in Query(scope, wql))
        {
            using (item)
            {
                if (item["VirtualSystemIdentifier"] is not string vmId)
                {
                    continue;
                }

                string subType = item["VirtualSystemSubType"] as string ?? string.Empty;
                int generation = subType.EndsWith(":2", StringComparison.Ordinal) ? 2
                    : subType.EndsWith(":1", StringComparison.Ordinal) ? 1
                    : 0;
                string notes = item["Notes"] is string[] lines ? string.Join(Environment.NewLine, lines) : string.Empty;

                map[vmId] = new SystemSettings(generation, item["Version"] as string ?? string.Empty, notes);
            }
        }

        return map;
    }

    /// <summary>
    /// Reads one class of resource setting data (for example memory) and keys it by virtual machine GUID.
    /// Only the settings of the running configuration are kept. Snapshot settings are not included.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="className">The WMI class name, for example Msvm_MemorySettingData.</param>
    /// <returns>The settings, keyed by virtual machine GUID.</returns>
    private static Dictionary<string, ManagementBaseObject> ReadResourceSettings(ManagementScope scope, string className)
    {
        var map = new Dictionary<string, ManagementBaseObject>(StringComparer.OrdinalIgnoreCase);

        foreach (ManagementObject item in Query(scope, $"SELECT * FROM {className}"))
        {
            // InstanceID has the form "Microsoft:<GUID>\<resource id>". For a realized
            // virtual machine, <GUID> is the virtual machine GUID. For a snapshot it is
            // the snapshot GUID, which does not match a virtual machine.
            string? vmId = ParseOwnerId(item["InstanceID"] as string);
            if (vmId is not null)
            {
                map.TryAdd(vmId, item);
            }
        }

        return map;
    }

    /// <summary>
    /// Reads a class of setting data like <see cref="ReadResourceSettings"/>, but gives an empty map when the host
    /// does not have the class (for example, an older host or a host without the security service).
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="className">The WMI class name, for example Msvm_SecuritySettingData.</param>
    /// <returns>The settings, keyed by virtual machine GUID.</returns>
    private static Dictionary<string, ManagementBaseObject> ReadOptionalSettings(ManagementScope scope, string className)
    {
        try
        {
            return ReadResourceSettings(scope, className);
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.NotFound)
        {
            return new Dictionary<string, ManagementBaseObject>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Reads a property that older hosts do not have.
    /// </summary>
    /// <param name="item">The WMI object, or null.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null when the object or the property does not exist.</returns>
    private static object? ReadOptional(ManagementBaseObject? item, string name)
    {
        if (item is null)
        {
            return null;
        }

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
    /// Gets the owner GUID from a setting InstanceID of the form "Microsoft:&lt;GUID&gt;\...".
    /// </summary>
    /// <param name="instanceId">The InstanceID value.</param>
    /// <returns>The GUID text, or null when the value has a different form.</returns>
    private static string? ParseOwnerId(string? instanceId)
    {
        const string prefix = "Microsoft:";
        if (instanceId is null || !instanceId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string rest = instanceId[prefix.Length..];
        int slash = rest.IndexOf('\\');
        string candidate = slash >= 0 ? rest[..slash] : rest;
        return Guid.TryParse(candidate, out _) ? candidate : null;
    }

    /// <summary>
    /// Changes a CIM HealthState value to a short text.
    /// </summary>
    /// <param name="healthState">The HealthState value.</param>
    /// <returns>The text to show to the user.</returns>
    private static string HealthText(ushort healthState) => healthState switch
    {
        5 => "OK",
        20 => "Major failure",
        25 => "Critical failure",
        _ => "Unknown",
    };

    /// <summary>
    /// The values from Msvm_VirtualSystemSettingData that the UI uses.
    /// </summary>
    /// <param name="Generation">The virtual machine generation, or zero.</param>
    /// <param name="Version">The configuration version.</param>
    /// <param name="Notes">The notes text.</param>
    private sealed record SystemSettings(int Generation, string Version, string Notes);
}
