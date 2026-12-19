using BenchmarkDotNet.Attributes;
using HyperVmware.Metering;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the batched resource metering read (four host-wide queries, one join in <see cref="MeteringReportBuilder"/>)
/// with one read for each virtual machine (four queries for each virtual machine, each followed by a join of its rows).
/// On a real host each query is a WMI round trip of approximately 5 to 50 ms, so the number of queries is the important value:
/// 4 for the batched read, 4 × <see cref="Vms"/> for the per-VM read. This benchmark measures only the CPU time of the joins.
/// </summary>
[MemoryDiagnoser]
public class MeteringBenchmarks
{
    private const int ValuesPerVm = 10;
    private const int AclsPerVm = 4;

    private string[] _ids = Array.Empty<string>();
    private MeteringStateRow[] _states = Array.Empty<MeteringStateRow>();
    private MeteringValueRow[] _values = Array.Empty<MeteringValueRow>();
    private MeteringAclRow[] _acls = Array.Empty<MeteringAclRow>();
    private Dictionary<string, (MeteringStateRow[] States, MeteringValueRow[] Values, MeteringAclRow[] Acls)> _perVm = new();

    /// <summary>The number of virtual machines on the host.</summary>
    [Params(10, 100, 1000)]
    public int Vms { get; set; }

    /// <summary>
    /// Makes the rows that a host with <see cref="Vms"/> metered virtual machines gives: ten values of the system
    /// and four metered port rules with one value each, for each virtual machine.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        string[] names =
        {
            "Aggregated Average CPU Utilization", "Aggregated Average Memory Utilization", "Aggregated Minimum Memory Utilization",
            "Aggregated Maximum Memory Utilization", "Maximum Disk Allocation", "Aggregated Disk Data Read",
            "Aggregated Disk Data Written", "Aggregated Normalized I/O Count", "Average Disk Latency", "Aggregated Average CPU Utilization",
        };
        var random = new Random(42);
        _ids = Enumerable.Range(0, Vms).Select(_ => Guid.NewGuid().ToString().ToUpperInvariant()).ToArray();
        var states = new List<MeteringStateRow>();
        var values = new List<MeteringValueRow>();
        var acls = new List<MeteringAclRow>();
        foreach (string id in _ids)
        {
            string system = $"\\\\HV\\root\\virtualization\\v2:Msvm_ComputerSystem.CreationClassName=\"Msvm_ComputerSystem\",Name=\"{id}\"";
            states.Add(new MeteringStateRow(system, 2));
            for (int v = 0; v < ValuesPerVm; v++)
            {
                values.Add(new MeteringValueRow(system, names[v], random.Next(1, 100000).ToString(), "00000001020304.000000:000"));
            }

            for (int a = 0; a < AclsPerVm; a++)
            {
                string instance = $"Microsoft:{id}\\{a}";
                acls.Add(new MeteringAclRow(instance, a % 2 == 0 ? "0.0.0.0" : "::", 0));
                string path = $"\\\\HV\\root\\virtualization\\v2:Msvm_EthernetSwitchPortAclSettingData.InstanceID=\"Microsoft:{id}\\\\{a}\"";
                values.Add(new MeteringValueRow(path, a < 2 ? "Filtered Incoming Network Traffic" : "Filtered Outgoing Network Traffic", "12", null));
            }
        }

        // Shuffle, because WMI gives the rows in no fixed order.
        _states = states.OrderBy(_ => random.Next()).ToArray();
        _values = values.OrderBy(_ => random.Next()).ToArray();
        _acls = acls.OrderBy(_ => random.Next()).ToArray();

        // The rows that the per-VM queries give: the host filters them, so the client gets only the rows of one virtual machine.
        _perVm = _ids.ToDictionary(
            id => id,
            id => (
                _states.Where(s => MeteringReportBuilder.VmIdOf(s.ElementPath, out _) == id).ToArray(),
                _values.Where(v => MeteringReportBuilder.VmIdOf(v.ElementPath, out _) == id).ToArray(),
                _acls.Where(a => MeteringReportBuilder.VmIdOfInstanceId(a.InstanceId) == id).ToArray()));
    }

    /// <summary>One join of the host-wide rows for all the virtual machines (4 queries on a real host).</summary>
    /// <returns>The number of reports.</returns>
    [Benchmark(Baseline = true)]
    public int Batched() => MeteringReportBuilder.Build(_ids, _states, _values, _acls).Count;

    /// <summary>One join for each virtual machine with its own rows (4 queries for each virtual machine on a real host).</summary>
    /// <returns>The number of reports.</returns>
    [Benchmark]
    public int PerVm()
    {
        int count = 0;
        foreach (string id in _ids)
        {
            (MeteringStateRow[] states, MeteringValueRow[] values, MeteringAclRow[] acls) = _perVm[id];
            count += MeteringReportBuilder.Build(new[] { id }, states, values, acls).Count;
        }

        return count;
    }
}
