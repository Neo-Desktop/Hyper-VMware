using System.Collections.ObjectModel;

namespace HyperVmware.ViewModels;

/// <summary>
/// Merges a new list into an <see cref="ObservableCollection{T}"/> with the smallest number of change events.
/// Existing items stay the same instances, so that bindings, selections and open tabs stay the same.
/// </summary>
/// <remarks>
/// The merge is O(n) when the order does not change, which is the usual case for each refresh.
/// Each moved item costs one search from its new position.
/// </remarks>
public static class CollectionMerger
{
    /// <summary>
    /// Merges <paramref name="source"/> into <paramref name="target"/>. After the merge, <paramref name="target"/>
    /// has one item for each distinct key of <paramref name="source"/>, in the same order.
    /// </summary>
    /// <typeparam name="TItem">The type of the items in the collection.</typeparam>
    /// <typeparam name="TModel">The type of the items in the new list.</typeparam>
    /// <typeparam name="TKey">The type of the identity of an item.</typeparam>
    /// <param name="target">The collection to change.</param>
    /// <param name="source">The new list. When two models have the same key, the second is ignored.</param>
    /// <param name="modelKey">Gives the key of a model.</param>
    /// <param name="itemKey">Gives the key of an item.</param>
    /// <param name="comparer">Compares keys.</param>
    /// <param name="create">Makes the item for a new model.</param>
    /// <param name="update">Updates an existing item with its model. Null when items do not change.</param>
    /// <param name="removed">Called for each item that is removed. Null when nothing is necessary.</param>
    /// <returns>The number of items that were added, moved or removed.</returns>
    public static int Merge<TItem, TModel, TKey>(
        ObservableCollection<TItem> target,
        IReadOnlyList<TModel> source,
        Func<TModel, TKey> modelKey,
        Func<TItem, TKey> itemKey,
        IEqualityComparer<TKey> comparer,
        Func<TModel, TItem> create,
        Action<TItem, TModel>? update = null,
        Action<TItem>? removed = null)
        where TItem : class
        where TKey : notnull
    {
        var byKey = new Dictionary<TKey, TItem>(target.Count, comparer);
        foreach (TItem existing in target)
        {
            byKey.TryAdd(itemKey(existing), existing);
        }

        var placed = new HashSet<TKey>(source.Count, comparer);
        int changes = 0;
        int position = 0;

        foreach (TModel model in source)
        {
            TKey key = modelKey(model);
            if (!placed.Add(key))
            {
                continue;
            }

            if (byKey.TryGetValue(key, out TItem? item))
            {
                update?.Invoke(item, model);

                // The items before 'position' are in their final places. Thus, the item is at 'position' or after it.
                if (!ReferenceEquals(target[position], item))
                {
                    target.Move(IndexFrom(target, item, position + 1), position);
                    changes++;
                }
            }
            else
            {
                target.Insert(position, create(model));
                changes++;
            }

            position++;
        }

        // All the items to keep are now before 'position'. The remaining items are gone from the source.
        while (target.Count > position)
        {
            int last = target.Count - 1;
            TItem gone = target[last];
            target.RemoveAt(last);
            removed?.Invoke(gone);
            changes++;
        }

        return changes;
    }

    /// <summary>
    /// Merges a list of items into a collection of the same items. The identity is the object reference.
    /// </summary>
    /// <typeparam name="TItem">The type of the items.</typeparam>
    /// <param name="target">The collection to change.</param>
    /// <param name="source">The new list.</param>
    /// <returns>The number of items that were added, moved or removed.</returns>
    public static int MergeByReference<TItem>(ObservableCollection<TItem> target, IReadOnlyList<TItem> source)
        where TItem : class
        => Merge<TItem, TItem, TItem>(target, source, m => m, i => i, ReferenceEqualityComparer.Instance, m => m);

    /// <summary>
    /// Finds an item by reference, from a start index.
    /// </summary>
    /// <typeparam name="TItem">The type of the items.</typeparam>
    /// <param name="list">The list.</param>
    /// <param name="item">The item to find.</param>
    /// <param name="start">The first index to examine.</param>
    /// <returns>The index of the item.</returns>
    /// <exception cref="InvalidOperationException">The item is not in the list after <paramref name="start"/>.</exception>
    private static int IndexFrom<TItem>(IList<TItem> list, TItem item, int start)
        where TItem : class
    {
        for (int i = start; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        throw new InvalidOperationException("The collection has two items with the same key.");
    }
}
