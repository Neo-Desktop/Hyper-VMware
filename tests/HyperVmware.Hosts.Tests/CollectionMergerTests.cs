using System.Collections.ObjectModel;
using System.Collections.Specialized;
using HyperVmware.ViewModels;
using Xunit;

namespace HyperVmware.Hosts.Tests;

/// <summary>
/// Tests for the list merge that the hosts and the list of all virtual machines use.
/// </summary>
public class CollectionMergerTests
{
    /// <summary>A test item: a key and a mutable value.</summary>
    private sealed class Item
    {
        /// <summary>The key.</summary>
        public required string Key { get; init; }

        /// <summary>The last value from a model.</summary>
        public int Value { get; set; }
    }

    /// <summary>
    /// Merges models of the form (key, value) into a collection and counts the change events.
    /// </summary>
    /// <param name="target">The collection.</param>
    /// <param name="models">The models.</param>
    /// <param name="removed">Gets the removed items.</param>
    /// <returns>The number of collection change events.</returns>
    private static int Merge(ObservableCollection<Item> target, (string Key, int Value)[] models, List<Item>? removed = null)
    {
        int events = 0;
        NotifyCollectionChangedEventHandler handler = (_, _) => events++;
        target.CollectionChanged += handler;
        CollectionMerger.Merge(
            target,
            models,
            m => m.Key,
            i => i.Key,
            StringComparer.OrdinalIgnoreCase,
            m => new Item { Key = m.Key, Value = m.Value },
            (i, m) => i.Value = m.Value,
            i => removed?.Add(i));
        target.CollectionChanged -= handler;
        return events;
    }

    /// <summary>
    /// Makes sure that a list with the same order changes no item positions and keeps the same instances.
    /// </summary>
    [Fact]
    public void SameOrderSendsNoEvents()
    {
        var target = new ObservableCollection<Item>();
        Merge(target, new[] { ("a", 1), ("b", 2), ("c", 3) });
        Item first = target[0];

        int events = Merge(target, new[] { ("A", 10), ("b", 20), ("c", 30) });

        Assert.Equal(0, events);
        Assert.Same(first, target[0]);
        Assert.Equal(new[] { 10, 20, 30 }, target.Select(i => i.Value));
    }

    /// <summary>
    /// Makes sure that the merge adds, moves and removes items to match the new list.
    /// </summary>
    [Fact]
    public void AddsMovesAndRemoves()
    {
        var target = new ObservableCollection<Item>();
        Merge(target, new[] { ("a", 1), ("b", 2), ("c", 3), ("d", 4) });
        Item c = target[2];
        var removed = new List<Item>();

        Merge(target, new[] { ("c", 3), ("a", 1), ("e", 5) }, removed);

        Assert.Equal(new[] { "c", "a", "e" }, target.Select(i => i.Key));
        Assert.Same(c, target[0]);
        Assert.Equal(new[] { "b", "d" }, removed.Select(i => i.Key).OrderBy(k => k));
    }

    /// <summary>
    /// Makes sure that the second model with the same key is ignored.
    /// </summary>
    [Fact]
    public void DuplicateModelsAreIgnored()
    {
        var target = new ObservableCollection<Item>();
        Merge(target, new[] { ("a", 1), ("A", 2), ("b", 3) });
        Assert.Equal(new[] { "a", "b" }, target.Select(i => i.Key));
        Assert.Equal(1, target[0].Value);
    }

    /// <summary>
    /// Makes sure that an empty list removes all items.
    /// </summary>
    [Fact]
    public void EmptyListRemovesAll()
    {
        var target = new ObservableCollection<Item>();
        Merge(target, new[] { ("a", 1), ("b", 2) });
        var removed = new List<Item>();
        Merge(target, Array.Empty<(string, int)>(), removed);
        Assert.Empty(target);
        Assert.Equal(2, removed.Count);
    }

    /// <summary>
    /// Makes sure that the merge by reference makes the collection the same as a list of the same instances,
    /// as the list of all virtual machines does when a host is added or removed.
    /// </summary>
    [Fact]
    public void MergeByReferenceFollowsSource()
    {
        Item a = new() { Key = "a" }, b = new() { Key = "b" }, c = new() { Key = "c" };
        var target = new ObservableCollection<Item>();

        CollectionMerger.MergeByReference(target, new[] { a, b });
        CollectionMerger.MergeByReference(target, new[] { c, a, b });
        Assert.Equal(new[] { c, a, b }, target);

        CollectionMerger.MergeByReference(target, new[] { c, b });
        Assert.Equal(new[] { c, b }, target);
    }

    /// <summary>
    /// Makes sure that random lists always give the correct result.
    /// </summary>
    [Fact]
    public void RandomListsMatchSource()
    {
        var random = new Random(1234);
        var target = new ObservableCollection<Item>();
        for (int round = 0; round < 500; round++)
        {
            var models = Enumerable.Range(0, random.Next(0, 30))
                .Select(_ => ($"k{random.Next(0, 40)}", random.Next()))
                .ToArray();

            Merge(target, models);

            var expected = models.DistinctBy(m => m.Item1).Select(m => m.Item1).ToArray();
            Assert.Equal(expected, target.Select(i => i.Key));
        }
    }
}
