using HyperVmware.Library;
using Xunit;

namespace HyperVmware.Library.Tests;

/// <summary>
/// Tests of the multiple selection of virtual machines: click, Ctrl+click, Shift+click, the marks for the view
/// and the items that a command acts on.
/// </summary>
public sealed class VmSelectionTests
{
    private static readonly TestVm A = new("1", "A");
    private static readonly TestVm B = new("2", "B");
    private static readonly TestVm C = new("3", "C");
    private static readonly TestVm D = new("4", "D");
    private static readonly TestVm[] View = { A, B, C, D };

    /// <summary>
    /// A click selects one item. Ctrl+click adds an item, and a second Ctrl+click removes it.
    /// </summary>
    [Fact]
    public void Toggle_AddsAndRemoves()
    {
        var selection = new VmSelection<TestVm>();
        selection.Select(A);
        selection.Toggle(C);
        Assert.Equal(new[] { A, C }, selection.Items);
        Assert.True(selection.IsMultiple);

        selection.Toggle(A);
        Assert.Equal(new[] { C }, selection.Items);
        Assert.Same(A, selection.Anchor);
    }

    /// <summary>
    /// Shift+click selects the items from the anchor to the clicked item, in both directions. The anchor stays.
    /// </summary>
    [Fact]
    public void SelectRange_UsesAnchorInBothDirections()
    {
        var selection = new VmSelection<TestVm>();
        selection.Select(B);
        selection.SelectRange(D, View);
        Assert.Equal(new[] { B, C, D }, selection.Items);

        selection.SelectRange(A, View);
        Assert.Equal(new[] { B, A }, selection.Items);
        Assert.Same(B, selection.Anchor);
    }

    /// <summary>
    /// Without an anchor in the view, Shift+click selects only the clicked item, and it becomes the anchor.
    /// </summary>
    [Fact]
    public void SelectRange_WithoutAnchorSelectsTarget()
    {
        var selection = new VmSelection<TestVm>();
        selection.SelectRange(C, View);
        Assert.Equal(new[] { C }, selection.Items);
        Assert.Same(C, selection.Anchor);
    }

    /// <summary>
    /// Only the items that change get a mark, and the change event occurs only when the selection changes.
    /// </summary>
    [Fact]
    public void Marks_OnlyChangedItems()
    {
        var marks = new List<string>();
        var selection = new VmSelection<TestVm>((vm, on) => marks.Add($"{vm.Name}{(on ? "+" : "-")}"));
        int changes = 0;
        selection.Changed += (_, _) => changes++;

        selection.Replace(new[] { A, B });
        selection.Replace(new[] { A, B });
        selection.Replace(new[] { B, C, C });

        Assert.Equal(new[] { "A+", "B+", "A-", "C+" }, marks);
        Assert.Equal(2, changes);
        Assert.Equal(new[] { B, C }, selection.Items);
        Assert.Same(B, selection.Anchor);
    }

    /// <summary>
    /// Retain removes the deleted items and moves the anchor when the anchor is deleted.
    /// </summary>
    [Fact]
    public void Retain_RemovesItemsAndAnchor()
    {
        var selection = new VmSelection<TestVm>();
        selection.Select(A);
        selection.Toggle(B);
        selection.Toggle(C);
        selection.Retain(vm => vm != C);

        Assert.Equal(new[] { A, B }, selection.Items);
        Assert.Same(A, selection.Anchor);
    }

    /// <summary>
    /// A command acts on the selection when the clicked item is selected, and on the clicked item only when it is not.
    /// A command without a clicked item acts on a multiple selection, or else on the single item.
    /// </summary>
    [Fact]
    public void Resolve_FollowsWorkstationRules()
    {
        var selection = new VmSelection<TestVm>();
        selection.Replace(new[] { A, B });

        Assert.Equal(new[] { A, B }, selection.Resolve(B, D));
        Assert.Equal(new[] { C }, selection.Resolve(C, D));
        Assert.Equal(new[] { A, B }, selection.Resolve(null, D));

        selection.Select(A);
        Assert.Equal(new[] { D }, selection.Resolve(null, D));
        Assert.Equal(new[] { A }, selection.Resolve(A, D));
        selection.Clear();
        Assert.Empty(selection.Resolve(null, null));
    }

    /// <summary>
    /// The items of a command are a copy, so that a change of the selection during the command does not change them.
    /// </summary>
    [Fact]
    public void Resolve_GivesCopy()
    {
        var selection = new VmSelection<TestVm>();
        selection.Replace(new[] { A, B });
        IReadOnlyList<TestVm> targets = selection.Resolve(null, null);
        selection.Clear();
        Assert.Equal(new[] { A, B }, targets);
    }
}
