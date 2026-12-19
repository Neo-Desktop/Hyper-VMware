namespace HyperVmware.Library;

/// <summary>
/// The virtual machines that the user selects in the Home list or in the library tree.
/// The selection keeps the order in which the items were selected, and it has an anchor for a Shift+click range.
/// </summary>
/// <remarks>
/// The rules are the rules of the library in VMware Workstation:
/// <list type="bullet">
/// <item>A click selects one item. Ctrl+click adds or removes one item. Shift+click selects all items from the anchor to the clicked item.</item>
/// <item>A command of a context menu acts on all selected items when the clicked item is in the selection. Otherwise it acts on the clicked item only.</item>
/// </list>
/// The class compares items by reference. Contains is a hash lookup, so a selection of thousands of items stays fast.
/// </remarks>
/// <typeparam name="T">The virtual machine type.</typeparam>
public sealed class VmSelection<T>
    where T : class
{
    private readonly List<T> _items = new();
    private readonly HashSet<T> _set = new(ReferenceEqualityComparer.Instance);
    private readonly Action<T, bool>? _mark;

    /// <summary>
    /// Makes an empty selection.
    /// </summary>
    /// <param name="mark">Gets each item that is added (true) or removed (false), for example to show the selection in a tree. Can be null.</param>
    public VmSelection(Action<T, bool>? mark = null)
    {
        _mark = mark;
    }

    /// <summary>Occurs after the selected items change.</summary>
    public event EventHandler? Changed;

    /// <summary>The selected items, in the order of the selection.</summary>
    public IReadOnlyList<T> Items => _items;

    /// <summary>The number of selected items.</summary>
    public int Count => _items.Count;

    /// <summary>True when more than one item is selected.</summary>
    public bool IsMultiple => _items.Count > 1;

    /// <summary>The item where a Shift+click range starts: the last item that the user clicked without Shift. Null when there is none.</summary>
    public T? Anchor { get; private set; }

    /// <summary>
    /// Gives true when the item is selected.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>True when the item is in the selection.</returns>
    public bool Contains(T item) => _set.Contains(item);

    /// <summary>
    /// Selects one item only (a click without Ctrl or Shift). The item becomes the anchor.
    /// </summary>
    /// <param name="item">The item.</param>
    public void Select(T item)
    {
        Anchor = item;
        SetItems(new[] { item });
    }

    /// <summary>
    /// Adds the item to the selection, or removes it when it is selected (Ctrl+click). The item becomes the anchor.
    /// </summary>
    /// <param name="item">The item.</param>
    public void Toggle(T item)
    {
        Anchor = item;
        if (_set.Remove(item))
        {
            _items.Remove(item);
            _mark?.Invoke(item, false);
        }
        else
        {
            _set.Add(item);
            _items.Add(item);
            _mark?.Invoke(item, true);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Selects all items from the anchor to the target, in the order of the view (Shift+click). The anchor does not change.
    /// When there is no anchor, or the anchor is not in the view, only the target is selected and it becomes the anchor.
    /// </summary>
    /// <param name="target">The clicked item.</param>
    /// <param name="order">The items in the order of the view. An item that shows two times counts at its first place.</param>
    public void SelectRange(T target, IReadOnlyList<T> order)
    {
        int from = Anchor is null ? -1 : IndexOf(order, Anchor);
        int to = IndexOf(order, target);
        if (from < 0 || to < 0)
        {
            Select(target);
            return;
        }

        int step = from <= to ? 1 : -1;
        var range = new List<T>(Math.Abs(to - from) + 1);
        for (int i = from; ; i += step)
        {
            range.Add(order[i]);
            if (i == to)
            {
                break;
            }
        }

        SetItems(range);
    }

    /// <summary>
    /// Makes the selection agree with a list, for example the selected rows of a list view.
    /// The anchor stays when it is in the list. Otherwise the first item becomes the anchor.
    /// </summary>
    /// <param name="items">The selected items, in order.</param>
    public void Replace(IEnumerable<T> items)
    {
        SetItems(items);
        if (Anchor is null || !_set.Contains(Anchor))
        {
            Anchor = _items.Count > 0 ? _items[0] : null;
        }
    }

    /// <summary>
    /// Removes all items from the selection.
    /// </summary>
    public void Clear()
    {
        Anchor = null;
        SetItems(Array.Empty<T>());
    }

    /// <summary>
    /// Removes the items that do not agree with a condition, for example the virtual machines that are deleted after a refresh.
    /// </summary>
    /// <param name="keep">Gives true for each item to keep.</param>
    public void Retain(Func<T, bool> keep)
    {
        if (_items.TrueForAll(i => keep(i)))
        {
            return;
        }

        SetItems(_items.Where(keep).ToList());
        if (Anchor is not null && !_set.Contains(Anchor))
        {
            Anchor = _items.Count > 0 ? _items[0] : null;
        }
    }

    /// <summary>
    /// Gives the items that a command acts on.
    /// </summary>
    /// <param name="clicked">The item of the clicked row or tree item, or null when the command does not come from an item (toolbar, menu or key).</param>
    /// <param name="single">The item to use when the selection has one item or none: the item of the open tab, or else the selected item. Can be null.</param>
    /// <returns>
    /// A copy of the selection when the clicked item is selected, or when there is no clicked item and more than one item is selected.
    /// Else the clicked item, or else the single item. An empty list when there is no item.
    /// </returns>
    public IReadOnlyList<T> Resolve(T? clicked, T? single)
    {
        if (clicked is not null)
        {
            return IsMultiple && _set.Contains(clicked) ? _items.ToArray() : new[] { clicked };
        }

        if (IsMultiple)
        {
            return _items.ToArray();
        }

        return single is null ? Array.Empty<T>() : new[] { single };
    }

    /// <summary>
    /// Changes the selection to a list of items. Only the items that are added or removed get a mark.
    /// The <see cref="Changed"/> event occurs only when the selection changes.
    /// </summary>
    /// <param name="items">The new items. Duplicates are ignored.</param>
    private void SetItems(IEnumerable<T> items)
    {
        var next = new List<T>();
        var nextSet = new HashSet<T>(ReferenceEqualityComparer.Instance);
        foreach (T item in items)
        {
            if (nextSet.Add(item))
            {
                next.Add(item);
            }
        }

        if (next.Count == _items.Count && SameOrder(next))
        {
            return;
        }

        foreach (T old in _items)
        {
            if (!nextSet.Contains(old))
            {
                _mark?.Invoke(old, false);
            }
        }

        foreach (T item in next)
        {
            if (!_set.Contains(item))
            {
                _mark?.Invoke(item, true);
            }
        }

        _items.Clear();
        _items.AddRange(next);
        _set.Clear();
        _set.UnionWith(next);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Gives true when a list has the same items as the selection, in the same order.
    /// </summary>
    /// <param name="next">The list. It has the same count as the selection.</param>
    /// <returns>True when all items are the same.</returns>
    private bool SameOrder(List<T> next)
    {
        for (int i = 0; i < next.Count; i++)
        {
            if (!ReferenceEquals(next[i], _items[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Finds the first place of an item in a list, by reference.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="item">The item.</param>
    /// <returns>The index, or -1 when the list does not have the item.</returns>
    private static int IndexOf(IReadOnlyList<T> list, T item)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}
