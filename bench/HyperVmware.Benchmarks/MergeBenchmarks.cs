using System.Collections.ObjectModel;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using HyperVmware.ViewModels;

namespace HyperVmware.Benchmarks;

/// <summary>
/// Compares the list merge of the first version (IndexOf for each item, and a scan for removed items)
/// with <see cref="CollectionMerger"/>, for one refresh of a host.
/// </summary>
[MemoryDiagnoser]
public class MergeBenchmarks
{
    /// <summary>A virtual machine model: an identifier and a value that changes.</summary>
    private sealed record Model(string Id, int Value);

    /// <summary>A virtual machine view model with its last model.</summary>
    private sealed class Item
    {
        /// <summary>Makes an item from a model.</summary>
        /// <param name="model">The model.</param>
        public Item(Model model) => Model = model;

        /// <summary>The last model.</summary>
        public Model Model { get; set; }
    }

    private Model[] _first = Array.Empty<Model>();
    private Model[] _next = Array.Empty<Model>();

    /// <summary>The number of virtual machines on the host.</summary>
    [Params(50, 500, 5000)]
    public int Count { get; set; }

    /// <summary>
    /// The kind of refresh: "steady" (same list, new values) or "churn" (5% removed, 5% added, so the positions move).
    /// </summary>
    [Params("steady", "churn")]
    public string Kind { get; set; } = "steady";

    /// <summary>
    /// Makes the first list and the next list.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _first = Enumerable.Range(0, Count).Select(i => new Model($"VM-{i:D6}", 0)).ToArray();
        _next = Kind == "steady"
            ? _first.Select(m => m with { Value = 1 }).ToArray()
            : _first.Where((_, i) => i % 20 != 0)
                .Concat(Enumerable.Range(0, Count / 20).Select(i => new Model($"VM-{i:D6}-new", 1)))
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .ToArray();
    }

    /// <summary>
    /// Makes a collection with the items of the first list.
    /// </summary>
    /// <returns>The collection.</returns>
    private ObservableCollection<Item> Fill() => new(_first.Select(m => new Item(m)));

    /// <summary>The merge of the first version.</summary>
    /// <returns>The number of items, so that the work is not removed.</returns>
    [Benchmark(Baseline = true)]
    public int Legacy()
    {
        ObservableCollection<Item> target = Fill();
        var byId = target.ToDictionary(v => v.Model.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _next.Length; i++)
        {
            Model model = _next[i];
            seen.Add(model.Id);
            if (byId.TryGetValue(model.Id, out Item? item))
            {
                item.Model = model;
                int oldIndex = target.IndexOf(item);
                if (oldIndex != i)
                {
                    target.Move(oldIndex, i);
                }
            }
            else
            {
                target.Insert(i, new Item(model));
            }
        }

        foreach (Item gone in target.Where(v => !seen.Contains(v.Model.Id)).ToList())
        {
            target.Remove(gone);
        }

        return target.Count;
    }

    /// <summary>The merge of <see cref="CollectionMerger"/>.</summary>
    /// <returns>The number of items, so that the work is not removed.</returns>
    [Benchmark]
    public int Merger()
    {
        ObservableCollection<Item> target = Fill();
        CollectionMerger.Merge(
            target, _next, m => m.Id, i => i.Model.Id, StringComparer.OrdinalIgnoreCase,
            m => new Item(m), (i, m) => i.Model = m);
        return target.Count;
    }

    /// <summary>Only the fill, to subtract from the two results.</summary>
    /// <returns>The number of items.</returns>
    [Benchmark]
    public int FillOnly() => Fill().Count;
}

/// <summary>
/// The entry point of the benchmarks.
/// </summary>
public static class Program
{
    /// <summary>
    /// Runs the benchmarks that the arguments select. With no arguments, runs all.
    /// </summary>
    /// <param name="args">The BenchmarkDotNet arguments, for example --filter *Merge*.</param>
    public static void Main(string[] args)
        => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args.Length == 0 ? new[] { "--filter", "*" } : args);
}
