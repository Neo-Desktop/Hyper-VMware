using System.Collections.ObjectModel;

namespace HyperVmware.ViewModels.Library;

/// <summary>
/// The kinds of nodes in the library tree, other than virtual machines. The view uses the kind to select the context menu.
/// </summary>
public enum LibraryNodeKind
{
    /// <summary>The host: the root of the folder tree.</summary>
    Host,

    /// <summary>A folder.</summary>
    Folder,

    /// <summary>The "Tags" node that holds one node for each tag.</summary>
    TagGroup,

    /// <summary>A tag. It holds the virtual machines with the tag.</summary>
    Tag,
}

/// <summary>
/// The base class of the library tree nodes. A node has a name, an icon, children and a drop rule.
/// The children are nodes and <see cref="VmItemViewModel"/> items. The virtual machine items are the same
/// instances as in <see cref="MainViewModel.VirtualMachines"/>.
/// </summary>
public abstract class LibraryNodeViewModel : ObservableObject
{
    private bool _isExpanded = true;

    /// <summary>
    /// Makes a node.
    /// </summary>
    /// <param name="owner">The library view model that owns the node.</param>
    protected LibraryNodeViewModel(LibraryViewModel owner)
    {
        Owner = owner;
    }

    /// <summary>The kind of node.</summary>
    public abstract LibraryNodeKind Kind { get; }

    /// <summary>The display name.</summary>
    public abstract string Name { get; }

    /// <summary>The Segoe icon glyph.</summary>
    public abstract string Glyph { get; }

    /// <summary>A short text after the name, for example the number of virtual machines. Null for no text.</summary>
    public virtual string? CountText => null;

    /// <summary>The child nodes and virtual machines, in display order.</summary>
    public ObservableCollection<object> Children { get; } = new();

    /// <summary>True when the tree shows the children.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>The library view model that owns the node.</summary>
    protected LibraryViewModel Owner { get; }

    /// <summary>
    /// Tells if an item can be dropped on this node. The default is false.
    /// </summary>
    /// <param name="item">The dragged item: a <see cref="VmItemViewModel"/> or a <see cref="FolderNodeViewModel"/>.</param>
    /// <returns>True when <see cref="Drop"/> can accept the item.</returns>
    public virtual bool CanDrop(object item) => false;

    /// <summary>
    /// Does the operation for an item that the user drops on this node. The default does nothing.
    /// </summary>
    /// <param name="item">The dropped item.</param>
    public virtual void Drop(object item)
    {
    }

    /// <summary>
    /// Sends a change event for the name and the count text, after the data changes.
    /// </summary>
    public void RefreshText()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(CountText));
    }
}

/// <summary>
/// A node that holds folders and virtual machines: the host or a folder.
/// A virtual machine or a folder that is dropped on it moves into it.
/// </summary>
public abstract class ContainerNodeViewModel : LibraryNodeViewModel
{
    /// <summary>
    /// Makes a container node.
    /// </summary>
    /// <param name="owner">The library view model that owns the node.</param>
    protected ContainerNodeViewModel(LibraryViewModel owner)
        : base(owner)
    {
    }

    /// <summary>The folder identifier of the container. Null for the host (the top level).</summary>
    public abstract string? FolderId { get; }

    /// <inheritdoc />
    public override bool CanDrop(object item) => item switch
    {
        VmItemViewModel vm => Owner.Library.GetFolderId(vm.Id) != FolderId,
        FolderNodeViewModel folder => folder != this
            && Owner.Library.FindFolder(folder.FolderId)?.ParentId != FolderId
            && Owner.Library.CanMoveFolder(folder.FolderId, FolderId),
        _ => false,
    };

    /// <inheritdoc />
    public override void Drop(object item)
    {
        switch (item)
        {
            case VmItemViewModel vm:
                Owner.MoveVm(vm, FolderId);
                break;
            case FolderNodeViewModel folder:
                Owner.MoveFolder(folder, FolderId);
                break;
        }
    }
}

/// <summary>
/// The root node of the folder tree. It shows the host name.
/// </summary>
public sealed class HostNodeViewModel : ContainerNodeViewModel
{
    /// <summary>
    /// Makes the host node.
    /// </summary>
    /// <param name="owner">The library view model that owns the node.</param>
    public HostNodeViewModel(LibraryViewModel owner)
        : base(owner)
    {
    }

    /// <inheritdoc />
    public override LibraryNodeKind Kind => LibraryNodeKind.Host;

    /// <inheritdoc />
    public override string Name => Owner.HostName;

    /// <inheritdoc />
    public override string Glyph => "\uE770";

    /// <inheritdoc />
    public override string? FolderId => null;
}

/// <summary>
/// A folder node.
/// </summary>
public sealed class FolderNodeViewModel : ContainerNodeViewModel
{
    private readonly string _folderId;

    /// <summary>
    /// Makes a folder node.
    /// </summary>
    /// <param name="owner">The library view model that owns the node.</param>
    /// <param name="folderId">The folder identifier.</param>
    public FolderNodeViewModel(LibraryViewModel owner, string folderId)
        : base(owner)
    {
        _folderId = folderId;
    }

    /// <inheritdoc />
    public override LibraryNodeKind Kind => LibraryNodeKind.Folder;

    /// <inheritdoc />
    public override string Name => Owner.Library.FindFolder(_folderId)?.Name ?? string.Empty;

    /// <inheritdoc />
    public override string Glyph => "\uE8B7";

    /// <inheritdoc />
    public override string FolderId => _folderId;
}

/// <summary>
/// The "Tags" node. It holds one <see cref="TagNodeViewModel"/> for each tag in use.
/// </summary>
public sealed class TagGroupNodeViewModel : LibraryNodeViewModel
{
    /// <summary>
    /// Makes the tag group node. It is collapsed at the start.
    /// </summary>
    /// <param name="owner">The library view model that owns the node.</param>
    public TagGroupNodeViewModel(LibraryViewModel owner)
        : base(owner)
    {
        IsExpanded = false;
    }

    /// <inheritdoc />
    public override LibraryNodeKind Kind => LibraryNodeKind.TagGroup;

    /// <inheritdoc />
    public override string Name => "Tags";

    /// <inheritdoc />
    public override string Glyph => "\uE8EC";
}

/// <summary>
/// A tag node. It holds the virtual machines with the tag. A virtual machine that is dropped on it gets the tag.
/// </summary>
public sealed class TagNodeViewModel : LibraryNodeViewModel
{
    private string _tag;

    /// <summary>
    /// Makes a tag node. It is collapsed at the start.
    /// </summary>
    /// <param name="owner">The library view model that owns the node.</param>
    /// <param name="tag">The tag.</param>
    public TagNodeViewModel(LibraryViewModel owner, string tag)
        : base(owner)
    {
        _tag = tag;
        IsExpanded = false;
    }

    /// <inheritdoc />
    public override LibraryNodeKind Kind => LibraryNodeKind.Tag;

    /// <inheritdoc />
    public override string Name => _tag;

    /// <inheritdoc />
    public override string Glyph => "\uE8EC";

    /// <inheritdoc />
    public override string? CountText => $"({Children.Count})";

    /// <summary>The tag.</summary>
    public string Tag => _tag;

    /// <inheritdoc />
    public override bool CanDrop(object item) =>
        item is VmItemViewModel vm && !vm.Tags.Contains(_tag, StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override void Drop(object item)
    {
        if (item is VmItemViewModel vm)
        {
            Owner.AddTag(vm, _tag);
        }
    }

    /// <summary>
    /// Changes the display form of the tag, for example when the first virtual machine with "Web" gets the tag "web".
    /// </summary>
    /// <param name="tag">The tag in its new form. It is equal to the old form when case is ignored.</param>
    public void SetTag(string tag)
    {
        if (_tag != tag)
        {
            _tag = tag;
            RefreshText();
        }
    }
}
