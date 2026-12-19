using System.Globalization;
using BenchmarkDotNet.Attributes;
using HyperVmware.SettingsRules;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the VLAN list read of <see cref="VlanIdList"/> (a bit set of all 4094 identifiers) with a simple read
/// that adds each identifier to a list and then sorts the list and removes duplicates.
/// The inputs are a trunk list with ranges, a list of single identifiers and the full range.
/// </summary>
[MemoryDiagnoser]
public class VlanListBenchmarks
{
    private string _text = string.Empty;

    /// <summary>The kind of list: "ranges", "singles" or "full".</summary>
    [Params("ranges", "singles", "full")]
    public string Kind { get; set; } = "ranges";

    /// <summary>
    /// Makes the input text for the kind of list.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(7);
        _text = Kind switch
        {
            "singles" => string.Join(',', Enumerable.Range(0, 1000).Select(_ => random.Next(1, 4095))),
            "full" => "1-4094",
            _ => string.Join(',', Enumerable.Range(0, 200).Select(i => $"{i * 20 + 1}-{i * 20 + 10}")),
        };
    }

    /// <summary>The read of <see cref="VlanIdList.TryParse"/>.</summary>
    /// <returns>The number of identifiers.</returns>
    [Benchmark(Baseline = true)]
    public int BitSet()
    {
        VlanIdList.TryParse(_text, out ushort[] ids);
        return ids.Length;
    }

    /// <summary>A read with a list, a sort and a distinct.</summary>
    /// <returns>The number of identifiers.</returns>
    [Benchmark]
    public int SortAndDistinct()
    {
        var list = new List<int>();
        foreach (string item in _text.Split(','))
        {
            int dash = item.IndexOf('-', 1);
            int first = int.Parse(dash < 0 ? item : item[..dash], CultureInfo.InvariantCulture);
            int last = dash < 0 ? first : int.Parse(item[(dash + 1)..], CultureInfo.InvariantCulture);
            for (int id = first; id <= last; id++)
            {
                list.Add(id);
            }
        }

        return list.Distinct().Order().Select(i => (ushort)i).ToArray().Length;
    }
}
