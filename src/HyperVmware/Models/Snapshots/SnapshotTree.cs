namespace HyperVmware.Models.Snapshots;

/// <summary>
/// The type of a node in the snapshot tree.
/// </summary>
public enum SnapshotNodeKind
{
    /// <summary>The base of the tree: the virtual machine before its first checkpoint.</summary>
    Root,

    /// <summary>A checkpoint.</summary>
    Snapshot,

    /// <summary>The current state of the virtual machine (VMware: "You Are Here").</summary>
    CurrentState,
}

/// <summary>
/// One node of a <see cref="SnapshotTree"/>, with its position in the grid layout.
/// </summary>
public sealed class SnapshotTreeNode
{
    private readonly List<SnapshotTreeNode> _children = new();

    /// <summary>
    /// Makes a node.
    /// </summary>
    /// <param name="kind">The node type.</param>
    /// <param name="snapshot">The checkpoint. Null for the root and for the current state.</param>
    internal SnapshotTreeNode(SnapshotNodeKind kind, VmSnapshot? snapshot)
    {
        Kind = kind;
        Snapshot = snapshot;
    }

    /// <summary>The node type.</summary>
    public SnapshotNodeKind Kind { get; }

    /// <summary>The checkpoint. Null for the root and for the current state.</summary>
    public VmSnapshot? Snapshot { get; }

    /// <summary>The parent node. Null for the root.</summary>
    public SnapshotTreeNode? Parent { get; private set; }

    /// <summary>The child nodes, oldest first. The current state is always the last child.</summary>
    public IReadOnlyList<SnapshotTreeNode> Children => _children;

    /// <summary>The layout column: the depth in the tree. The root is in column 0.</summary>
    public int Column { get; internal set; }

    /// <summary>The layout row. The first child is in the row of its parent; each other child starts a new row.</summary>
    public int Row { get; internal set; }

    /// <summary>
    /// Adds a child node.
    /// </summary>
    /// <param name="child">The child node.</param>
    internal void Add(SnapshotTreeNode child)
    {
        child.Parent = this;
        _children.Add(child);
    }

    /// <summary>
    /// Removes a child node. The tree builder uses this to break a loop in bad host data.
    /// </summary>
    /// <param name="child">The child node.</param>
    internal void Remove(SnapshotTreeNode child)
    {
        _children.Remove(child);
        child.Parent = null;
    }

    /// <summary>
    /// Sorts the children: checkpoints by time, then by name, and the current state last.
    /// </summary>
    internal void SortChildren() => _children.Sort(CompareSiblings);

    /// <summary>
    /// Compares two sibling nodes for the display order.
    /// </summary>
    /// <param name="a">The first node.</param>
    /// <param name="b">The second node.</param>
    /// <returns>A negative number when <paramref name="a"/> comes first, a positive number when it comes last.</returns>
    private static int CompareSiblings(SnapshotTreeNode a, SnapshotTreeNode b)
    {
        if (a.Snapshot is null || b.Snapshot is null)
        {
            return (a.Snapshot is null ? 1 : 0) - (b.Snapshot is null ? 1 : 0);
        }

        int byTime = a.Snapshot.Created.CompareTo(b.Snapshot.Created);
        return byTime != 0 ? byTime : string.Compare(a.Snapshot.Name, b.Snapshot.Name, StringComparison.CurrentCultureIgnoreCase);
    }
}

/// <summary>
/// The snapshot tree of one virtual machine, as VMware Snapshot Manager shows it: a root node,
/// the checkpoints and a "You Are Here" node for the current state. The builder also calculates
/// a grid layout: the column is the depth, and each branch starts on a new row below the
/// rows that are in use.
/// </summary>
public sealed class SnapshotTree
{
    private readonly Dictionary<string, SnapshotTreeNode> _byId;

    /// <summary>
    /// Makes a tree from nodes that the builder made.
    /// </summary>
    /// <param name="root">The root node.</param>
    /// <param name="current">The current-state node.</param>
    /// <param name="byId">The checkpoint nodes, by checkpoint ID.</param>
    /// <param name="nodes">All the nodes in display order.</param>
    /// <param name="rowCount">The number of rows that the layout uses.</param>
    private SnapshotTree(
        SnapshotTreeNode root,
        SnapshotTreeNode current,
        Dictionary<string, SnapshotTreeNode> byId,
        IReadOnlyList<SnapshotTreeNode> nodes,
        int rowCount)
    {
        Root = root;
        CurrentState = current;
        _byId = byId;
        Nodes = nodes;
        RowCount = rowCount;
        ColumnCount = nodes.Count == 0 ? 0 : nodes.Max(n => n.Column) + 1;
    }

    /// <summary>The root node.</summary>
    public SnapshotTreeNode Root { get; }

    /// <summary>The current-state node ("You Are Here").</summary>
    public SnapshotTreeNode CurrentState { get; }

    /// <summary>All the nodes in depth-first display order. The root is first.</summary>
    public IReadOnlyList<SnapshotTreeNode> Nodes { get; }

    /// <summary>The number of checkpoints in the tree. Recovery checkpoints are not included.</summary>
    public int SnapshotCount => _byId.Count;

    /// <summary>The number of rows that the layout uses.</summary>
    public int RowCount { get; }

    /// <summary>The number of columns that the layout uses.</summary>
    public int ColumnCount { get; }

    /// <summary>
    /// Finds the node of a checkpoint.
    /// </summary>
    /// <param name="snapshotId">The checkpoint GUID. The comparison ignores case.</param>
    /// <returns>The node, or null when the tree does not show that checkpoint.</returns>
    public SnapshotTreeNode? Find(string? snapshotId) =>
        snapshotId is not null && _byId.TryGetValue(snapshotId, out SnapshotTreeNode? node) ? node : null;

    /// <summary>
    /// Builds the tree and its layout from the checkpoints that the host gives.
    /// Recovery checkpoints are not shown: their children move up to the nearest shown ancestor.
    /// A checkpoint with a parent that is missing goes below the root.
    /// The time is O(n log n) for n checkpoints.
    /// </summary>
    /// <param name="list">The checkpoints and the current checkpoint.</param>
    /// <returns>The tree.</returns>
    public static SnapshotTree Build(VmSnapshotList list)
    {
        var root = new SnapshotTreeNode(SnapshotNodeKind.Root, null);
        var current = new SnapshotTreeNode(SnapshotNodeKind.CurrentState, null);
        var byId = new Dictionary<string, SnapshotTreeNode>(list.Snapshots.Count, StringComparer.OrdinalIgnoreCase);
        var hiddenParents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (VmSnapshot snapshot in list.Snapshots)
        {
            if (snapshot.Kind == SnapshotKind.Recovery)
            {
                hiddenParents[snapshot.Id] = snapshot.ParentId;
            }
            else
            {
                byId[snapshot.Id] = new SnapshotTreeNode(SnapshotNodeKind.Snapshot, snapshot);
            }
        }

        foreach (SnapshotTreeNode node in byId.Values)
        {
            (ResolveVisible(node.Snapshot!.ParentId, byId, hiddenParents) ?? root).Add(node);
        }

        (ResolveVisible(list.CurrentSnapshotId, byId, hiddenParents) ?? root).Add(current);

        var ordered = new List<SnapshotTreeNode>(byId.Count + 2);
        int maxRow = Place(root, 0, 0, ordered);

        // A loop in the parent links (bad host data) leaves nodes that the root does not reach.
        // Cut each loop at its oldest node and show that node below the root.
        if (ordered.Count < byId.Count + 2)
        {
            var reached = new HashSet<SnapshotTreeNode>(ordered);
            foreach (SnapshotTreeNode lost in byId.Values.OrderBy(n => n.Snapshot!.Created))
            {
                if (reached.Contains(lost))
                {
                    continue;
                }

                lost.Parent?.Remove(lost);
                root.Add(lost);
                int start = ordered.Count;
                maxRow = Place(lost, 1, maxRow + 1, ordered);
                for (int i = start; i < ordered.Count; i++)
                {
                    reached.Add(ordered[i]);
                }
            }
        }

        return new SnapshotTree(root, current, byId, ordered, maxRow + 1);
    }

    /// <summary>
    /// Finds the nearest ancestor that the tree shows. The method goes up through recovery checkpoints.
    /// </summary>
    /// <param name="id">The ID of the parent checkpoint, or null.</param>
    /// <param name="visible">The shown checkpoint nodes, by ID.</param>
    /// <param name="hiddenParents">The parent ID of each recovery checkpoint, by ID.</param>
    /// <returns>The shown ancestor node, or null when there is none.</returns>
    private static SnapshotTreeNode? ResolveVisible(
        string? id,
        Dictionary<string, SnapshotTreeNode> visible,
        Dictionary<string, string?> hiddenParents)
    {
        // The step limit stops a loop of recovery checkpoints.
        for (int steps = 0; id is not null && steps <= hiddenParents.Count; steps++)
        {
            if (visible.TryGetValue(id, out SnapshotTreeNode? node))
            {
                return node;
            }

            if (!hiddenParents.TryGetValue(id, out id))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Sorts the children and sets the column and the row of each node below <paramref name="start"/>.
    /// The method uses a stack, not recursion, so a deep tree cannot overflow the call stack.
    /// </summary>
    /// <param name="start">The first node.</param>
    /// <param name="column">The column of the first node.</param>
    /// <param name="row">The row of the first node.</param>
    /// <param name="ordered">Gets the nodes in depth-first order.</param>
    /// <returns>The largest row in use.</returns>
    private static int Place(SnapshotTreeNode start, int column, int row, List<SnapshotTreeNode> ordered)
    {
        int maxRow = row;
        var visited = new HashSet<SnapshotTreeNode>();
        var stack = new Stack<(SnapshotTreeNode Node, int Column, int Row)>();
        stack.Push((start, column, row));

        while (stack.Count > 0)
        {
            (SnapshotTreeNode node, int nodeColumn, int nodeRow) = stack.Pop();
            if (!visited.Add(node))
            {
                continue;
            }

            // A branch starts below all the rows that are in use. The stack gives the nodes in
            // depth-first order, so the rows of the earlier branches are already known.
            if (nodeRow < 0)
            {
                nodeRow = ++maxRow;
            }

            node.Column = nodeColumn;
            node.Row = nodeRow;
            ordered.Add(node);

            node.SortChildren();
            for (int i = node.Children.Count - 1; i >= 0; i--)
            {
                stack.Push((node.Children[i], nodeColumn + 1, i == 0 ? nodeRow : -1));
            }
        }

        return maxRow;
    }
}
