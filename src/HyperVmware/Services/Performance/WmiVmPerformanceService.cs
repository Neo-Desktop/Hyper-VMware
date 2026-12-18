using System.Collections.Concurrent;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Performance;
using HyperVmware.Services.Wmi;
using HyperVmware.Usb;

namespace HyperVmware.Services.Performance;

/// <summary>
/// Reads live performance values of Hyper-V virtual machines through WMI. It works with the local host and with remote hosts.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Processor load, assigned memory and the guest operating system come from
/// Msvm_VirtualSystemManagementService.GetSummaryInformation (root\virtualization\v2).</item>
/// <item>Disk rates come from the "Hyper-V Virtual Storage Device" counters, and network rates from the
/// "Hyper-V Virtual Network Adapter" counters (root\cimv2, Win32_PerfFormattedData classes).</item>
/// <item>Guest IP addresses come from Msvm_GuestNetworkAdapterConfiguration, which the data exchange integration service fills.</item>
/// </list>
/// The service keeps its connections, the management service and the paths of each virtual machine,
/// because the summary page asks for a sample each 2 seconds.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmPerformanceService : VmPerformanceServiceBase
{
    /// <summary>The RequestedInformation value of GetSummaryInformation for the processor load in percent.</summary>
    private const uint InfoProcessorLoad = 101;

    /// <summary>The RequestedInformation value of GetSummaryInformation for the assigned memory in megabytes.</summary>
    private const uint InfoMemoryUsage = 103;

    /// <summary>The RequestedInformation value of GetSummaryInformation for the guest operating system name.</summary>
    private const uint InfoGuestOperatingSystem = 106;

    /// <summary>The RequestedInformation value of GetSummaryInformation for the free guest memory in percent.</summary>
    private const uint InfoMemoryAvailable = 112;

    /// <summary>The ResourceType of a virtual hard disk in Msvm_StorageAllocationSettingData.</summary>
    private const ushort LogicalDiskResourceType = 31;

    /// <summary>The time to keep the list of disk paths of a virtual machine. Disks seldom change.</summary>
    private static readonly TimeSpan DiskPathLifetime = TimeSpan.FromSeconds(30);

    /// <summary>The time to wait before the service tries the counter namespace again after a failure.</summary>
    private static readonly TimeSpan CounterRetryDelay = TimeSpan.FromMinutes(1);

    private readonly HostConnection _connection;
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<string, string> _settingsPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (string[] Paths, DateTime Read)> _diskPaths = new(StringComparer.OrdinalIgnoreCase);
    private ManagementScope? _scope;
    private ManagementScope? _counterScope;
    private DateTime _counterRetry = DateTime.MinValue;
    private ManagementObject? _managementService;

    /// <summary>
    /// Makes the service for one host. The service connects when it reads its first sample.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmPerformanceService(HostConnection connection)
    {
        _connection = connection;
    }

    /// <inheritdoc />
    protected override Task<VmPerformanceSample> GetSampleCoreAsync(string vmId, string vmName, bool includeGuestData, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            ManagementScope scope = Scope();
            VmPerformanceSample sample = ReadSummary(scope, vmId, includeGuestData);
            cancellationToken.ThrowIfCancellationRequested();

            if (CounterScope() is { } counters)
            {
                try
                {
                    (double read, double write) = ReadDiskRates(scope, counters, vmId);
                    (double received, double sent) = ReadNetworkRates(counters, vmId, vmName);
                    sample = sample with
                    {
                        DiskReadBytesPerSecond = read,
                        DiskWriteBytesPerSecond = write,
                        NetworkReceivedBytesPerSecond = received,
                        NetworkSentBytesPerSecond = sent,
                    };
                }
                catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
                {
                    // The counters are optional. Without them, the disk and network graphs stay at zero.
                    ForgetCounterScope();
                }
            }

            if (includeGuestData)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sample = sample with { GuestAddresses = WmiGuestAddressSource.ReadAddressTexts(scope, vmId, cancellationToken) };
            }

            return sample;
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>One GetSummaryInformation call gives the values of all the virtual machines, so the cost does not grow with the list.</remarks>
    protected override Task<IReadOnlyDictionary<string, VmPerformanceSample>> GetOverviewSamplesCoreAsync(string[] vmIds, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyDictionary<string, VmPerformanceSample>>(() =>
        {
            ManagementScope scope = Scope();
            FillSettingsPaths(scope, vmIds);
            string[] paths = vmIds
                .Select(id => _settingsPaths.TryGetValue(id, out string? path) ? path : null)
                .OfType<string>()
                .ToArray();
            var result = new Dictionary<string, VmPerformanceSample>(StringComparer.Ordinal);
            if (paths.Length == 0)
            {
                return result;
            }

            cancellationToken.ThrowIfCancellationRequested();
            ManagementObject service = ManagementService(scope);
            using ManagementBaseObject input = service.GetMethodParameters("GetSummaryInformation");
            input["SettingData"] = paths;
            input["RequestedInformation"] = new[] { InfoProcessorLoad, InfoMemoryUsage };
            using ManagementBaseObject output = service.InvokeMethod("GetSummaryInformation", input, null);
            if (Convert.ToUInt32(output["ReturnValue"]) != 0 || output["SummaryInformation"] is not ManagementBaseObject[] items)
            {
                // The settings can change, for example after an import. Read the paths again next time.
                _settingsPaths.Clear();
                return result;
            }

            foreach (ManagementBaseObject info in items)
            {
                if (info["Name"] is string id && Guid.TryParse(id, out Guid guid))
                {
                    result[guid.ToString().ToUpperInvariant()] = new VmPerformanceSample
                    {
                        CpuPercent = info["ProcessorLoad"] is { } load ? Convert.ToDouble(load) : null,
                        MemoryAssignedMB = info["MemoryUsage"] is { } memory ? Convert.ToDouble(memory) : null,
                    };
                }
            }

            return result;
        }, cancellationToken);

    /// <summary>
    /// Reads the realized settings paths of the virtual machines that are not in the cache, with one query for all of them.
    /// </summary>
    /// <param name="scope">The virtualization scope.</param>
    /// <param name="vmIds">The virtual machine GUIDs, in upper case.</param>
    private void FillSettingsPaths(ManagementScope scope, string[] vmIds)
    {
        if (vmIds.All(_settingsPaths.ContainsKey))
        {
            return;
        }

        using ManagementObjectCollection items = WmiSession.Query(scope,
            "SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = 'Microsoft:Hyper-V:System:Realized'");
        foreach (ManagementObject item in items)
        {
            using (item)
            {
                if (item["VirtualSystemIdentifier"] is string id && Guid.TryParse(id, out Guid guid))
                {
                    _settingsPaths[guid.ToString().ToUpperInvariant()] = item.Path.Path;
                }
            }
        }
    }

    /// <summary>
    /// Gets the management service of the host one time and keeps it.
    /// </summary>
    /// <param name="scope">The virtualization scope.</param>
    /// <returns>The management service.</returns>
    private ManagementObject ManagementService(ManagementScope scope)
    {
        lock (_lock)
        {
            return _managementService ??= WmiHost.GetManagementService(scope);
        }
    }

    /// <summary>
    /// Reads the processor load, the memory and the guest operating system with GetSummaryInformation.
    /// </summary>
    /// <param name="scope">The virtualization scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="includeGuestData">True to also read the guest operating system.</param>
    /// <returns>A sample with the summary values.</returns>
    private VmPerformanceSample ReadSummary(ManagementScope scope, string vmId, bool includeGuestData)
    {
        string? settingsPath = SettingsPath(scope, vmId);
        if (settingsPath is null)
        {
            return new VmPerformanceSample();
        }

        ManagementObject service = ManagementService(scope);

        uint[] requested = includeGuestData
            ? [InfoProcessorLoad, InfoMemoryUsage, InfoMemoryAvailable, InfoGuestOperatingSystem]
            : [InfoProcessorLoad, InfoMemoryUsage, InfoMemoryAvailable];

        try
        {
            using ManagementBaseObject input = service.GetMethodParameters("GetSummaryInformation");
            input["SettingData"] = new[] { settingsPath };
            input["RequestedInformation"] = requested;
            using ManagementBaseObject output = service.InvokeMethod("GetSummaryInformation", input, null);
            if (Convert.ToUInt32(output["ReturnValue"]) != 0
                || output["SummaryInformation"] is not ManagementBaseObject[] { Length: > 0 } items)
            {
                return new VmPerformanceSample();
            }

            ManagementBaseObject info = items[0];
            return new VmPerformanceSample
            {
                CpuPercent = info["ProcessorLoad"] is { } load ? Convert.ToDouble(load) : null,
                MemoryAssignedMB = info["MemoryUsage"] is { } memory ? Convert.ToDouble(memory) : null,
                GuestMemoryAvailablePercent = info["MemoryAvailable"] is { } free ? Convert.ToDouble(free) : null,
                GuestOperatingSystem = includeGuestData ? info["GuestOperatingSystem"] as string : null,
            };
        }
        catch (ManagementException)
        {
            // The settings can change, for example after an import. Read the path again next time.
            _settingsPaths.TryRemove(vmId, out _);
            throw;
        }
    }

    /// <summary>
    /// Adds the read and write rates of the virtual disks of a virtual machine.
    /// </summary>
    /// <param name="scope">The virtualization scope, to find the disk paths.</param>
    /// <param name="counters">The counter scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The read rate and the write rate in bytes for each second.</returns>
    private (double Read, double Write) ReadDiskRates(ManagementScope scope, ManagementScope counters, string vmId)
    {
        string[] paths = DiskPaths(scope, vmId);
        if (paths.Length == 0)
        {
            return (0, 0);
        }

        double read = 0, write = 0;
        using ManagementObjectCollection items = WmiSession.Query(counters,
            "SELECT Name, ReadBytesPersec, WriteBytesPersec FROM Win32_PerfFormattedData_Counters_HyperVVirtualStorageDevice");
        foreach (ManagementBaseObject item in items)
        {
            using (item)
            {
                if (item["Name"] is string name && PerfInstanceNames.IsDiskOf(name, paths))
                {
                    read += ToDouble(item["ReadBytesPersec"]);
                    write += ToDouble(item["WriteBytesPersec"]);
                }
            }
        }

        return (read, write);
    }

    /// <summary>
    /// Adds the receive and send rates of the network adapters of a virtual machine.
    /// </summary>
    /// <param name="counters">The counter scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="vmName">The display name of the virtual machine.</param>
    /// <returns>The receive rate and the send rate in bytes for each second.</returns>
    private static (double Received, double Sent) ReadNetworkRates(ManagementScope counters, string vmId, string vmName)
    {
        double received = 0, sent = 0;
        using ManagementObjectCollection items = WmiSession.Query(counters,
            "SELECT Name, BytesReceivedPersec, BytesSentPersec FROM Win32_PerfFormattedData_NvspNicStats_HyperVVirtualNetworkAdapter");
        foreach (ManagementBaseObject item in items)
        {
            using (item)
            {
                if (item["Name"] is string name && PerfInstanceNames.IsAdapterOf(name, vmId, vmName))
                {
                    received += ToDouble(item["BytesReceivedPersec"]);
                    sent += ToDouble(item["BytesSentPersec"]);
                }
            }
        }

        return (received, sent);
    }

    /// <summary>
    /// Gives the paths of the virtual hard disks of a virtual machine. The list is kept for <see cref="DiskPathLifetime"/>.
    /// </summary>
    /// <param name="scope">The virtualization scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The disk paths.</returns>
    private string[] DiskPaths(ManagementScope scope, string vmId)
    {
        DateTime now = DateTime.UtcNow;
        if (_diskPaths.TryGetValue(vmId, out var cached) && now - cached.Read < DiskPathLifetime)
        {
            return cached.Paths;
        }

        // InstanceID has the form "Microsoft:<VM GUID>\...". The disks of snapshots have the snapshot GUID.
        string prefix = $"Microsoft:{vmId}\\";
        var paths = new List<string>();
        using ManagementObjectCollection items = WmiSession.Query(scope,
            $"SELECT InstanceID, HostResource FROM Msvm_StorageAllocationSettingData WHERE ResourceType = {LogicalDiskResourceType}");
        foreach (ManagementBaseObject item in items)
        {
            using (item)
            {
                if (item["InstanceID"] is string id && id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && item["HostResource"] is string[] { Length: > 0 } resource && !string.IsNullOrWhiteSpace(resource[0]))
                {
                    paths.Add(resource[0]);
                }
            }
        }

        string[] result = paths.ToArray();
        _diskPaths[vmId] = (result, now);
        return result;
    }

    /// <summary>
    /// Gives the path of the realized Msvm_VirtualSystemSettingData of a virtual machine. The path is kept.
    /// </summary>
    /// <param name="scope">The virtualization scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The path, or null when the virtual machine does not exist.</returns>
    private string? SettingsPath(ManagementScope scope, string vmId)
    {
        if (_settingsPaths.TryGetValue(vmId, out string? path))
        {
            return path;
        }

        using ManagementObject? settings = WmiSession.First(scope,
            "SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = "
            + $"'Microsoft:Hyper-V:System:Realized' AND VirtualSystemIdentifier = '{vmId}'");
        if (settings is null)
        {
            return null;
        }

        path = settings.Path.Path;
        _settingsPaths[vmId] = path;
        return path;
    }

    /// <summary>
    /// Connects to the virtualization namespace of the host one time and keeps the scope.
    /// </summary>
    /// <returns>The connected scope.</returns>
    private ManagementScope Scope()
    {
        lock (_lock)
        {
            return _scope ??= WmiConnector.Connect(_connection, WmiConnector.VirtualizationNamespace);
        }
    }

    /// <summary>
    /// Connects to the counter namespace (root\cimv2) of the host one time and keeps the scope.
    /// After a failure, the service waits <see cref="CounterRetryDelay"/> before it tries again.
    /// </summary>
    /// <returns>The connected scope, or null when the namespace is not available now.</returns>
    private ManagementScope? CounterScope()
    {
        lock (_lock)
        {
            if (_counterScope is not null || DateTime.UtcNow < _counterRetry)
            {
                return _counterScope;
            }

            try
            {
                _counterScope = WmiConnector.Connect(_connection, WmiConnector.CimNamespace);
            }
            catch (HyperVServiceException)
            {
                _counterRetry = DateTime.UtcNow + CounterRetryDelay;
            }

            return _counterScope;
        }
    }

    /// <summary>
    /// Releases the counter scope after a failure, so that the service connects again after <see cref="CounterRetryDelay"/>.
    /// </summary>
    private void ForgetCounterScope()
    {
        lock (_lock)
        {
            _counterScope = null;
            _counterRetry = DateTime.UtcNow + CounterRetryDelay;
        }
    }

    /// <summary>
    /// Changes a WMI counter value to a number. A null value gives zero.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The number.</returns>
    private static double ToDouble(object? value) => value is null ? 0 : Convert.ToDouble(value);
}
