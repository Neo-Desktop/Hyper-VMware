using HyperVmware.Models.Snapshots;

namespace HyperVmware.Tests.Snapshots;

/// <summary>
/// Tests for <see cref="SnapshotTree"/>: the structure, the order and the grid layout.
/// </summary>
public class SnapshotTreeTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 12, 0, 0);

    /// <summary>
    /// Makes a checkpoint with a fixed time.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <param name="parent">The parent ID, or null.</param>
    /// <param name="minutes">The minutes after the start time.</param>
    /// <param name="kind">The checkpoint type.</param>
    /// <returns>The checkpoint.</returns>
    internal static VmSnapshot S(string id, string? parent, int minutes, SnapshotKind kind = SnapshotKind.Standard) =>
        new(id, parent, "Name " + id, string.Empty, Start.AddMinutes(minutes), kind);

    /// <summary>
    /// Makes sure that a virtual machine without checkpoints has the root and "You Are Here" in one row.
    /// </summary>
    [Fact]
    public void Empty_HasRootAndCurrentState()
    {
        SnapshotTree tree = SnapshotTree.Build(new VmSnapshotList("vm", Array.Empty<VmSnapshot>(), null));

        Assert.Equal(2, tree.Nodes.Count);
        Assert.Same(tree.Root, tree.CurrentState.Parent);
        Assert.Equal((1, 0), (tree.CurrentState.Column, tree.CurrentState.Row));
        Assert.Equal(1, tree.RowCount);
        Assert.Equal(0, tree.SnapshotCount);
    }

    /// <summary>
    /// Makes sure that a line of checkpoints stays in row 0 and "You Are Here" follows the current checkpoint.
    /// </summary>
    [Fact]
    public void Line_StaysInOneRow()
    {
        var list = new VmSnapshotList("vm", new[] { S("b", "a", 2), S("a", null, 1), S("c", "b", 3) }, "c");
        SnapshotTree tree = SnapshotTree.Build(list);

        Assert.Equal(new[] { SnapshotNodeKind.Root, SnapshotNodeKind.Snapshot, SnapshotNodeKind.Snapshot, SnapshotNodeKind.Snapshot, SnapshotNodeKind.CurrentState },
            tree.Nodes.Select(n => n.Kind));
        Assert.All(tree.Nodes, n => Assert.Equal(0, n.Row));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, tree.Nodes.Select(n => n.Column));
        Assert.Same(tree.Find("c"), tree.CurrentState.Parent);
        Assert.Equal(5, tree.ColumnCount);
    }

    /// <summary>
    /// Makes sure that the first child stays in the row of its parent, and that each other branch
    /// starts below all the rows of the earlier branches.
    /// </summary>
    [Fact]
    public void Branches_StartBelowEarlierBranches()
    {
        //  a ─ b ─ c ─ (here)
        //  │   └ d ─ e
        //  └ f
        var list = new VmSnapshotList("vm", new[]
        {
            S("a", null, 1), S("b", "a", 2), S("c", "b", 3), S("d", "b", 4), S("e", "d", 5), S("f", "a", 6),
        }, "c");
        SnapshotTree tree = SnapshotTree.Build(list);

        Assert.Equal(0, tree.Find("c")!.Row);
        Assert.Equal(0, tree.CurrentState.Row);
        Assert.Equal(1, tree.Find("d")!.Row);
        Assert.Equal(1, tree.Find("e")!.Row);
        Assert.Equal(2, tree.Find("f")!.Row);
        Assert.Equal(3, tree.RowCount);
        Assert.Equal(new[] { "a", "b", "c", "d", "e", "f" }, tree.Nodes.Where(n => n.Snapshot is not null).Select(n => n.Snapshot!.Id));
    }

    /// <summary>
    /// Makes sure that "You Are Here" is the last child, after newer checkpoints, so that the main line stays straight.
    /// </summary>
    [Fact]
    public void CurrentState_IsLastChild()
    {
        var list = new VmSnapshotList("vm", new[] { S("a", null, 1), S("b", "a", 2) }, "a");
        SnapshotTree tree = SnapshotTree.Build(list);

        Assert.Same(tree.CurrentState, tree.Find("a")!.Children[^1]);
        Assert.Equal(1, tree.CurrentState.Row);
    }

    /// <summary>
    /// Makes sure that recovery checkpoints are not shown and that their children move up.
    /// </summary>
    [Fact]
    public void RecoveryCheckpoints_AreHidden()
    {
        var list = new VmSnapshotList("vm", new[]
        {
            S("a", null, 1), S("r1", "a", 2, SnapshotKind.Recovery), S("r2", "r1", 3, SnapshotKind.Recovery), S("b", "r2", 4),
        }, "r2");
        SnapshotTree tree = SnapshotTree.Build(list);

        Assert.Null(tree.Find("r1"));
        Assert.Same(tree.Find("a"), tree.Find("b")!.Parent);
        Assert.Same(tree.Find("a"), tree.CurrentState.Parent);
        Assert.Equal(2, tree.SnapshotCount);
    }

    /// <summary>
    /// Makes sure that a checkpoint with a missing parent goes below the root, and that a missing current checkpoint is ignored.
    /// </summary>
    [Fact]
    public void MissingParent_GoesBelowRoot()
    {
        var list = new VmSnapshotList("vm", new[] { S("a", "gone", 1) }, "gone-too");
        SnapshotTree tree = SnapshotTree.Build(list);

        Assert.Same(tree.Root, tree.Find("a")!.Parent);
        Assert.Same(tree.Root, tree.CurrentState.Parent);
    }

    /// <summary>
    /// Makes sure that a loop in the parent links (bad host data) does not stop the build and that all nodes are shown.
    /// </summary>
    [Fact]
    public void ParentLoop_IsCut()
    {
        var list = new VmSnapshotList("vm", new[] { S("a", "c", 1), S("b", "a", 2), S("c", "b", 3), S("x", null, 4) }, "x");
        SnapshotTree tree = SnapshotTree.Build(list);

        Assert.Equal(6, tree.Nodes.Count);
        Assert.Same(tree.Root, tree.Find("a")!.Parent);
        Assert.Equal(tree.Nodes.Count, tree.Nodes.Select(n => (n.Column, n.Row)).Distinct().Count());
    }

    /// <summary>
    /// Makes sure that the IDs are found without regard to case.
    /// </summary>
    [Fact]
    public void Find_IgnoresCase()
    {
        SnapshotTree tree = SnapshotTree.Build(new VmSnapshotList("vm", new[] { S("ABC", null, 1) }, "abc"));

        Assert.NotNull(tree.Find("abc"));
        Assert.Same(tree.Find("ABC"), tree.CurrentState.Parent);
    }

    /// <summary>
    /// Makes sure that no two nodes have the same position in a large random tree, and that a child is always
    /// one column to the right of its parent and not above it.
    /// </summary>
    [Fact]
    public void RandomTree_HasValidLayout()
    {
        var random = new Random(1234);
        var snapshots = new List<VmSnapshot>();
        for (int i = 0; i < 500; i++)
        {
            string? parent = i == 0 ? null : "s" + random.Next(i);
            snapshots.Add(S("s" + i, parent, i));
        }

        SnapshotTree tree = SnapshotTree.Build(new VmSnapshotList("vm", snapshots, "s250"));

        Assert.Equal(502, tree.Nodes.Count);
        Assert.Equal(tree.Nodes.Count, tree.Nodes.Select(n => (n.Column, n.Row)).Distinct().Count());
        Assert.All(tree.Nodes.Where(n => n.Parent is not null), n =>
        {
            Assert.Equal(n.Parent!.Column + 1, n.Column);
            Assert.True(n.Row >= n.Parent.Row);
        });
    }
}
