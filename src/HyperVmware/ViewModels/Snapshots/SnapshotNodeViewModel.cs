using System.Globalization;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.ViewModels.Snapshots;

/// <summary>
/// One node of the snapshot tree on the canvas: the root, a checkpoint or "You Are Here".
/// The snapshot manager makes new nodes each time that it reads the tree.
/// </summary>
public sealed class SnapshotNodeViewModel
{
    /// <summary>The width of one layout column in device-independent pixels.</summary>
    public const double CellWidth = 132;

    /// <summary>The height of one layout row in device-independent pixels.</summary>
    public const double CellHeight = 84;

    /// <summary>The size of the node icon in device-independent pixels.</summary>
    public const double IconSize = 36;

    /// <summary>The space around the tree in device-independent pixels.</summary>
    public const double Margin = 12;

    /// <summary>
    /// Makes the view model of one tree node.
    /// </summary>
    /// <param name="node">The tree node with its layout position.</param>
    /// <param name="vmName">The virtual machine name. The root node shows it.</param>
    /// <param name="isCurrent">True when the current state comes from this checkpoint.</param>
    public SnapshotNodeViewModel(SnapshotTreeNode node, string vmName, bool isCurrent)
    {
        Node = node;
        IsCurrent = isCurrent;
        Name = node.Kind switch
        {
            SnapshotNodeKind.Root => vmName,
            SnapshotNodeKind.CurrentState => "You Are Here",
            _ => node.Snapshot!.Name,
        };
    }

    /// <summary>The tree node.</summary>
    public SnapshotTreeNode Node { get; }

    /// <summary>The node type.</summary>
    public SnapshotNodeKind Kind => Node.Kind;

    /// <summary>The checkpoint GUID. Null for the root and for "You Are Here".</summary>
    public string? Id => Node.Snapshot?.Id;

    /// <summary>True when the node is a checkpoint.</summary>
    public bool IsSnapshot => Node.Kind == SnapshotNodeKind.Snapshot;

    /// <summary>True when AutoProtect took the checkpoint. The view shows a clock icon.</summary>
    public bool IsAutoProtect => Node.Snapshot is { } s && AutoProtectRules.IsAutoProtect(s);

    /// <summary>True when the node is "You Are Here".</summary>
    public bool IsCurrentState => Node.Kind == SnapshotNodeKind.CurrentState;

    /// <summary>True when the current state comes from this checkpoint (VMware: the parent snapshot).</summary>
    public bool IsCurrent { get; }

    /// <summary>The label under the icon.</summary>
    public string Name { get; }

    /// <summary>The description of the checkpoint. Empty for the other nodes.</summary>
    public string Notes => Node.Snapshot?.Notes ?? string.Empty;

    /// <summary>The time when the checkpoint was made, as text. Empty for the other nodes.</summary>
    public string CreatedText =>
        Node.Snapshot is { } s && s.Created != DateTime.MinValue ? s.Created.ToString("g", CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>The Segoe MDL2 Assets glyph of the icon.</summary>
    public string Glyph => Node.Kind switch
    {
        SnapshotNodeKind.Root => "\uE7F4",
        SnapshotNodeKind.CurrentState => "\uE707",
        _ when IsAutoProtect => "\uE823",
        _ => "\uE722",
    };

    /// <summary>The tooltip text: the name, the time and the description.</summary>
    public string ToolTip => Node.Kind switch
    {
        SnapshotNodeKind.Root => $"{Name}: the base of the snapshot tree",
        SnapshotNodeKind.CurrentState => "The current state of the virtual machine",
        _ => string.Join(Environment.NewLine, new[] { Name, IsAutoProtect ? "AutoProtect snapshot" : string.Empty, CreatedText, Notes }.Where(t => t.Length > 0)),
    };

    /// <summary>The left edge of the node on the canvas.</summary>
    public double X => Margin + (Node.Column * CellWidth);

    /// <summary>The top edge of the node on the canvas.</summary>
    public double Y => Margin + (Node.Row * CellHeight);

    /// <summary>The X of the icon center.</summary>
    public double IconCenterX => X + (CellWidth / 2);

    /// <summary>The Y of the icon center.</summary>
    public double IconCenterY => Y + (IconSize / 2);
}

/// <summary>
/// One line of the snapshot tree on the canvas, from a parent node to a child node.
/// </summary>
public sealed class SnapshotEdgeViewModel
{
    /// <summary>
    /// Makes the line from a parent to a child. A child in the same row gets a straight line.
    /// A child in a lower row gets a line down from the parent and then to the right, as in VMware Snapshot Manager.
    /// </summary>
    /// <param name="parent">The parent node.</param>
    /// <param name="child">The child node.</param>
    public SnapshotEdgeViewModel(SnapshotNodeViewModel parent, SnapshotNodeViewModel child)
    {
        double half = SnapshotNodeViewModel.IconSize / 2;
        double endX = child.IconCenterX - half;
        PathData = parent.Node.Row == child.Node.Row
            ? string.Create(CultureInfo.InvariantCulture, $"M {parent.IconCenterX + half},{parent.IconCenterY} H {endX}")
            : string.Create(CultureInfo.InvariantCulture, $"M {parent.IconCenterX},{parent.IconCenterY + half} V {child.IconCenterY} H {endX}");
        IsToCurrentState = child.IsCurrentState;
    }

    /// <summary>The path geometry in WPF path markup.</summary>
    public string PathData { get; }

    /// <summary>True when the line goes to "You Are Here". The view draws it with a dashed line.</summary>
    public bool IsToCurrentState { get; }
}
