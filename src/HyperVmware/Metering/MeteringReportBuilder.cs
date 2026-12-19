using System.Globalization;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Metering;

/// <summary>
/// The value types of resource metering.
/// </summary>
public enum MeteringMetric
{
    /// <summary>A value that the application does not show.</summary>
    Unknown,

    /// <summary>The average processor use, in MHz.</summary>
    AverageCpu,

    /// <summary>The average memory, in MB.</summary>
    AverageMemory,

    /// <summary>The minimum memory, in MB.</summary>
    MinimumMemory,

    /// <summary>The maximum memory, in MB.</summary>
    MaximumMemory,

    /// <summary>The largest disk allocation, in MB.</summary>
    DiskAllocation,

    /// <summary>The data that the disks read, in MB.</summary>
    DiskRead,

    /// <summary>The data that the disks wrote, in MB.</summary>
    DiskWritten,

    /// <summary>The normalized disk operations (8 KB each) for each second.</summary>
    NormalizedIo,

    /// <summary>The data that came in through a metered port rule, in MB.</summary>
    NetworkIn,

    /// <summary>The data that went out through a metered port rule, in MB.</summary>
    NetworkOut,
}

/// <summary>
/// One metric value as the host gives it: the path of the measured element (Msvm_MetricForME.Antecedent),
/// the display name of the value and the value text.
/// </summary>
/// <param name="ElementPath">The WMI path of the measured element: the computer system, a disk or a port rule.</param>
/// <param name="ElementName">The display name of the value, for example "Aggregated Average CPU Utilization".</param>
/// <param name="MetricValue">The value as text, for example "1532".</param>
/// <param name="AggregationDuration">The time that the value covers, as a CIM interval text. Null when the value has none.</param>
public sealed record MeteringValueRow(string ElementPath, string? ElementName, string? MetricValue, string? AggregationDuration);

/// <summary>
/// One metered port rule (Msvm_EthernetSwitchPortAclSettingData with Action = Meter).
/// </summary>
/// <param name="InstanceId">The InstanceID of the rule.</param>
/// <param name="RemoteAddress">The remote IP address.</param>
/// <param name="PrefixLength">The prefix length of the remote address.</param>
public sealed record MeteringAclRow(string InstanceId, string RemoteAddress, int PrefixLength);

/// <summary>
/// One metric definition link of a measured element (Msvm_MetricDefForME): the element and the collection state.
/// </summary>
/// <param name="ElementPath">The WMI path of the measured element.</param>
/// <param name="CollectionState">The MetricCollectionEnabled value: 2 is on, 3 is off.</param>
public sealed record MeteringStateRow(string ElementPath, ushort CollectionState);

/// <summary>
/// Makes the reports of many virtual machines from the rows of three host-wide queries, in one pass over each list.
/// The class has no WMI code, so the unit tests and the benchmarks run on each platform.
/// </summary>
/// <remarks>
/// The WMI names of the values are from the Hyper-V v2 provider. They are matched by words, not by the full text,
/// so that the "Aggregated" prefix and small differences between Windows versions do not matter.
/// </remarks>
public static class MeteringReportBuilder
{
    /// <summary>The MetricCollectionEnabled value for "on".</summary>
    public const ushort CollectionEnabled = 2;

    /// <summary>
    /// Finds the value type from the display name of a metric value or definition.
    /// </summary>
    /// <param name="elementName">The display name.</param>
    /// <returns>The value type, or <see cref="MeteringMetric.Unknown"/>.</returns>
    public static MeteringMetric Classify(string? elementName)
    {
        if (string.IsNullOrEmpty(elementName))
        {
            return MeteringMetric.Unknown;
        }

        bool Has(string word) => elementName.Contains(word, StringComparison.OrdinalIgnoreCase);

        if (Has("Network"))
        {
            return Has("Incoming") ? MeteringMetric.NetworkIn : Has("Outgoing") ? MeteringMetric.NetworkOut : MeteringMetric.Unknown;
        }

        if (Has("CPU"))
        {
            return Has("Average") ? MeteringMetric.AverageCpu : MeteringMetric.Unknown;
        }

        if (Has("Memory"))
        {
            return Has("Average") ? MeteringMetric.AverageMemory
                : Has("Minimum") ? MeteringMetric.MinimumMemory
                : Has("Maximum") ? MeteringMetric.MaximumMemory
                : MeteringMetric.Unknown;
        }

        if (Has("Normalized"))
        {
            return MeteringMetric.NormalizedIo;
        }

        if (Has("Disk"))
        {
            return Has("Allocation") ? MeteringMetric.DiskAllocation
                : Has("Read") ? MeteringMetric.DiskRead
                : Has("Written") || Has("Write") ? MeteringMetric.DiskWritten
                : MeteringMetric.Unknown;
        }

        return MeteringMetric.Unknown;
    }

    /// <summary>
    /// Finds the virtual machine of a measured element from its WMI path.
    /// </summary>
    /// <param name="elementPath">The WMI path.</param>
    /// <param name="isSystem">True when the element is the computer system itself, false for a device or a port rule.</param>
    /// <returns>The virtual machine GUID in upper case, or null when the path is not of a virtual machine.</returns>
    public static string? VmIdOf(string? elementPath, out bool isSystem) =>
        TryGetVmGuid(elementPath, out Guid id, out isSystem) ? id.ToString().ToUpperInvariant() : null;

    /// <summary>
    /// Finds the virtual machine GUID in a device InstanceID, for example "Microsoft:GUID\…".
    /// </summary>
    /// <param name="instanceId">The InstanceID.</param>
    /// <returns>The GUID in upper case, or null.</returns>
    public static string? VmIdOfInstanceId(string? instanceId) =>
        instanceId is not null && instanceId.StartsWith("Microsoft:", StringComparison.OrdinalIgnoreCase) && TryParseGuidAfter(instanceId, "Microsoft:", out Guid id)
            ? id.ToString().ToUpperInvariant()
            : null;

    /// <summary>
    /// Finds the virtual machine of a measured element from its WMI path, without text allocations.
    /// The join calls it for each row, so it reads the GUID directly from the path.
    /// </summary>
    /// <param name="elementPath">The WMI path.</param>
    /// <param name="id">The virtual machine GUID.</param>
    /// <param name="isSystem">True when the element is the computer system itself.</param>
    /// <returns>True when the path is of a virtual machine.</returns>
    private static bool TryGetVmGuid(string? elementPath, out Guid id, out bool isSystem)
    {
        id = Guid.Empty;
        isSystem = false;
        if (string.IsNullOrEmpty(elementPath))
        {
            return false;
        }

        if (elementPath.Contains(":Msvm_ComputerSystem.", StringComparison.OrdinalIgnoreCase))
        {
            isSystem = true;
            return TryParseGuidAfter(elementPath, ",Name=\"", out id) || TryParseGuidAfter(elementPath, ".Name=\"", out id);
        }

        return TryParseGuidAfter(elementPath, "InstanceID=\"Microsoft:", out id);
    }

    /// <summary>
    /// Reads the 36-character GUID that comes after a marker text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="marker">The text before the GUID.</param>
    /// <param name="id">The GUID.</param>
    /// <returns>True when the marker is found and a GUID follows it.</returns>
    private static bool TryParseGuidAfter(string text, string marker, out Guid id)
    {
        id = Guid.Empty;
        int at = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        int start = at + marker.Length;
        return at >= 0 && text.Length >= start + 36 && Guid.TryParseExact(text.AsSpan(start, 36), "D", out id);
    }

    /// <summary>
    /// Reads a CIM interval text "ddddddddhhmmss.mmmmmm:000".
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The time span.</param>
    /// <returns>True when the text is a correct interval.</returns>
    public static bool TryParseInterval(string? text, out TimeSpan value)
    {
        value = TimeSpan.Zero;
        if (text is null || text.Length < 25 || text[14] != '.' || text[21] != ':'
            || !int.TryParse(text.AsSpan(0, 8), NumberStyles.None, CultureInfo.InvariantCulture, out int days)
            || !int.TryParse(text.AsSpan(8, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int hours)
            || !int.TryParse(text.AsSpan(10, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
            || !int.TryParse(text.AsSpan(12, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
            || !int.TryParse(text.AsSpan(15, 6), NumberStyles.None, CultureInfo.InvariantCulture, out int micro)
            || hours > 23 || minutes > 59 || seconds > 59)
        {
            return false;
        }

        value = new TimeSpan(days, hours, minutes, seconds) + TimeSpan.FromTicks(micro * 10L);
        return true;
    }

    /// <summary>
    /// Makes the reports of the virtual machines.
    /// </summary>
    /// <param name="vmIds">The virtual machine GUIDs in upper case.</param>
    /// <param name="states">The metric definition links of all elements of the host.</param>
    /// <param name="values">The metric values of all elements of the host.</param>
    /// <param name="acls">The metered port rules of the host.</param>
    /// <returns>A report for each GUID in <paramref name="vmIds"/>, keyed by GUID.</returns>
    /// <remarks>
    /// A value of the computer system has priority. When a virtual machine has no such value, the values of its
    /// devices (for example each disk) are added together. The time is O(v + s + n + a) for v virtual machines,
    /// s links, n values and a rules.
    /// </remarks>
    public static IReadOnlyDictionary<string, VmMeteringReport> Build(
        IReadOnlyCollection<string> vmIds,
        IEnumerable<MeteringStateRow> states,
        IEnumerable<MeteringValueRow> values,
        IEnumerable<MeteringAclRow> acls)
    {
        // The key is the GUID value, so that a row needs no text for its GUID.
        var work = new Dictionary<Guid, Accumulator>(vmIds.Count);
        foreach (string id in vmIds)
        {
            if (Guid.TryParse(id, out Guid guid))
            {
                work[guid] = new Accumulator(id);
            }
        }

        foreach (MeteringStateRow state in states)
        {
            if (state.CollectionState == CollectionEnabled
                && TryGetVmGuid(state.ElementPath, out Guid vm, out bool isSystem) && isSystem
                && work.TryGetValue(vm, out Accumulator? item))
            {
                item.Enabled = true;
            }
        }

        var ranges = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (MeteringAclRow acl in acls)
        {
            ranges[acl.InstanceId] = $"{acl.RemoteAddress}/{acl.PrefixLength.ToString(CultureInfo.InvariantCulture)}";
        }

        foreach (MeteringValueRow row in values)
        {
            MeteringMetric metric = Classify(row.ElementName);
            if (metric == MeteringMetric.Unknown
                || !TryGetVmGuid(row.ElementPath, out Guid vm, out bool isSystem)
                || !work.TryGetValue(vm, out Accumulator? item)
                || !double.TryParse(row.MetricValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            {
                continue;
            }

            if (metric is MeteringMetric.NetworkIn or MeteringMetric.NetworkOut)
            {
                string range = WmiText.ReadPathKey(row.ElementPath, "InstanceID") is { } rule && ranges.TryGetValue(rule, out string? r)
                    ? r
                    : "*";
                item.AddTraffic(range, metric == MeteringMetric.NetworkIn, number);
                continue;
            }

            item.Add(metric, isSystem, number);
            if (isSystem && item.Duration is null && TryParseInterval(row.AggregationDuration, out TimeSpan duration))
            {
                item.Duration = duration;
            }
        }

        var reports = new Dictionary<string, VmMeteringReport>(work.Count, StringComparer.Ordinal);
        foreach (Accumulator item in work.Values)
        {
            reports[item.VmId] = item.ToReport();
        }

        return reports;
    }

    /// <summary>
    /// Collects the values of one virtual machine.
    /// </summary>
    private sealed class Accumulator
    {
        private const int MetricCount = (int)MeteringMetric.NetworkOut + 1;

        private readonly double?[] _system = new double?[MetricCount];
        private readonly double?[] _devices = new double?[MetricCount];
        private Dictionary<string, (double In, double Out)>? _traffic;

        /// <summary>
        /// Makes the collector of one virtual machine.
        /// </summary>
        /// <param name="vmId">The virtual machine GUID as the caller gave it.</param>
        public Accumulator(string vmId)
        {
            VmId = vmId;
        }

        /// <summary>The virtual machine GUID as the caller gave it.</summary>
        public string VmId { get; }

        /// <summary>True when metering is on.</summary>
        public bool Enabled { get; set; }

        /// <summary>The time that the values cover.</summary>
        public TimeSpan? Duration { get; set; }

        /// <summary>
        /// Adds a value. A system value replaces; device values are added together.
        /// </summary>
        /// <param name="metric">The value type.</param>
        /// <param name="isSystem">True for a value of the computer system.</param>
        /// <param name="value">The value.</param>
        public void Add(MeteringMetric metric, bool isSystem, double value)
        {
            int i = (int)metric;
            if (isSystem)
            {
                _system[i] = value;
            }
            else
            {
                _devices[i] = (_devices[i] ?? 0) + value;
            }
        }

        /// <summary>
        /// Adds network traffic of one remote range.
        /// </summary>
        /// <param name="range">The remote address range.</param>
        /// <param name="inbound">True for received data.</param>
        /// <param name="megabytes">The data in megabytes.</param>
        public void AddTraffic(string range, bool inbound, double megabytes)
        {
            _traffic ??= new Dictionary<string, (double In, double Out)>(StringComparer.OrdinalIgnoreCase);
            _traffic.TryGetValue(range, out var total);
            _traffic[range] = inbound ? (total.In + megabytes, total.Out) : (total.In, total.Out + megabytes);
        }

        /// <summary>
        /// Makes the report.
        /// </summary>
        /// <returns>The report.</returns>
        public VmMeteringReport ToReport()
        {
            double? Get(MeteringMetric metric) => _system[(int)metric] ?? _devices[(int)metric];

            return new VmMeteringReport
            {
                VmId = VmId,
                Enabled = Enabled,
                Duration = Duration,
                AverageCpuMhz = Get(MeteringMetric.AverageCpu),
                AverageMemoryMegabytes = Get(MeteringMetric.AverageMemory),
                MinimumMemoryMegabytes = Get(MeteringMetric.MinimumMemory),
                MaximumMemoryMegabytes = Get(MeteringMetric.MaximumMemory),
                TotalDiskMegabytes = Get(MeteringMetric.DiskAllocation),
                DiskReadMegabytes = Get(MeteringMetric.DiskRead),
                DiskWrittenMegabytes = Get(MeteringMetric.DiskWritten),
                AverageNormalizedIops = Get(MeteringMetric.NormalizedIo),
                Network = _traffic is null
                    ? Array.Empty<MeteredTraffic>()
                    : _traffic.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(p => new MeteredTraffic(p.Key, p.Value.In, p.Value.Out))
                        .ToList(),
            };
        }
    }
}
