using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace HyperVmware.Library;

/// <summary>
/// Changes an observable collection to agree with a new list, with few change events.
/// Items that stay keep their place in the UI, so the selection and the expanded state of tree items stay the same.
/// </summary>
public static class CollectionSync
{
    /// <summary>
    /// Changes <paramref name="target"/> so that it holds the items of <paramref name="desired"/> in the same order.
    /// The method compares items by reference. It removes the items that are not in the new list,
    /// then moves or inserts the other items.
    /// </summary>
    /// <remarks>
    /// When nothing changes, the method sends no events and the time is linear. When one item changes place, the method moves only that item.
    /// A move or an insert costs a search of the rest of the collection.
    /// </remarks>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="target">The collection to change.</param>
    /// <param name="desired">The new items, without duplicates.</param>
    /// <returns>True when the collection changed.</returns>
    public static bool Apply<T>(ObservableCollection<T> target, IReadOnlyList<T> desired)
        where T : class
    {
        if (SameItems(target, desired))
        {
            return false;
        }

        var keep = new HashSet<T>(desired, ReferenceEqualityComparer.Instance);
        for (int i = target.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        Dictionary<T, int>? wanted = null;
        for (int i = 0; i < desired.Count; i++)
        {
            T item = desired[i];
            if (i < target.Count && ReferenceEquals(target[i], item))
            {
                continue;
            }

            int old = IndexOf(target, item, i + 1);
            if (old == i + 1)
            {
                // The item at i is out of place, not the desired item. For example, a renamed item moves
                // down the list. Move that one item to its new place, so that the items after it do not each move.
                wanted ??= IndexMap(desired);
                target.Move(i, Math.Min(wanted[target[i]], target.Count - 1));
                i--;
            }
            else if (old >= 0)
            {
                target.Move(old, i);
            }
            else
            {
                target.Insert(i, item);
            }
        }

        return true;
    }

    /// <summary>
    /// Makes a map from each item to its index in a list.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="list">The list.</param>
    /// <returns>The index of each item, by reference.</returns>
    private static Dictionary<T, int> IndexMap<T>(IReadOnlyList<T> list)
        where T : class
    {
        var map = new Dictionary<T, int>(list.Count, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < list.Count; i++)
        {
            map[list[i]] = i;
        }

        return map;
    }

    /// <summary>
    /// Tells if a collection holds the same items as a list, in the same order.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="target">The collection.</param>
    /// <param name="desired">The list.</param>
    /// <returns>True when the items are the same.</returns>
    private static bool SameItems<T>(ObservableCollection<T> target, IReadOnlyList<T> desired)
        where T : class
    {
        if (target.Count != desired.Count)
        {
            return false;
        }

        for (int i = 0; i < desired.Count; i++)
        {
            if (!ReferenceEquals(target[i], desired[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Finds an item by reference, from a start index.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="list">The collection.</param>
    /// <param name="item">The item.</param>
    /// <param name="start">The first index to examine.</param>
    /// <returns>The index, or -1 when the item is not there.</returns>
    private static int IndexOf<T>(ObservableCollection<T> list, T item, int start)
        where T : class
    {
        for (int i = start; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}
