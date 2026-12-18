using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;

namespace HyperVmware;

/// <summary>
/// The library part of the main window: the context menus of the library tree and the Home list,
/// and drag and drop of virtual machines and folders.
/// </summary>
public partial class MainWindow
{
    /// <summary>The data format for a dragged library item.</summary>
    private const string DragFormat = "HyperVmware.LibraryItem";

    /// <summary>The palette key of the background of a library node under a dragged item.</summary>
    private const string DropHighlightKey = "DropHighlightBrush";

    private Point _dragStart;
    private object? _dragItem;
    private TreeViewItem? _dropTarget;

    /// <summary>
    /// Opens the tab of the virtual machine of a context menu.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnOpenVmClick(object sender, RoutedEventArgs e)
    {
        if (TargetVm(sender) is { } vm)
        {
            _viewModel.SelectedVm = vm;
            _viewModel.OpenVmCommand.Execute(vm);
        }
    }

    /// <summary>
    /// Asks for the tags of the virtual machine of a menu item or a link, or else of the selected virtual machine.
    /// </summary>
    /// <param name="sender">The menu item or the link.</param>
    /// <param name="e">Not used.</param>
    private void OnEditTagsClick(object sender, RoutedEventArgs e)
    {
        if (TargetVm(sender) is { } vm)
        {
            _viewModel.Library.For(vm)?.EditTags(vm);
        }
    }

    /// <summary>
    /// Makes a folder in the folder of a context menu. From the library header, the method uses the selected
    /// folder, or the folder of the selected virtual machine, or the top level of the current host.
    /// </summary>
    /// <param name="sender">The menu item or the button.</param>
    /// <param name="e">Not used.</param>
    private void OnNewFolderClick(object sender, RoutedEventArgs e)
    {
        ContainerNodeViewModel? parent = (sender as FrameworkElement)?.DataContext as ContainerNodeViewModel
            ?? LibraryTree.SelectedItem as ContainerNodeViewModel
            ?? ContainerOf(LibraryTree.SelectedItem as VmItemViewModel)
            ?? _viewModel.CurrentHost?.Library.HostNode;
        LibraryViewModel? library = parent is null ? null : _viewModel.Library.For(parent);
        if (parent is null || library is not { IsLoaded: true })
        {
            return;
        }

        if (library.NewFolder(parent) is { } folder)
        {
            SelectInTree(folder);
        }
    }

    /// <summary>
    /// Gives a new name to the folder of a context menu.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnRenameFolderClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FolderNodeViewModel folder)
        {
            _viewModel.Library.For(folder)?.RenameFolder(folder);
        }
    }

    /// <summary>
    /// Deletes the folder of a context menu. Its contents move to its parent.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnDeleteFolderClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FolderNodeViewModel folder)
        {
            _viewModel.Library.For(folder)?.DeleteFolder(folder);
        }
    }

    /// <summary>
    /// Gives a new name to the selected folder or virtual machine when the user pushes F2, and deletes it when the user pushes Delete.
    /// A virtual machine is deleted from the disk after a confirmation.
    /// </summary>
    /// <param name="sender">The library tree.</param>
    /// <param name="e">The key data.</param>
    private void OnLibraryTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (LibraryTree.SelectedItem is VmItemViewModel && e.OriginalSource is IInputElement source && TryRunVmKey(e.Key, source))
        {
            e.Handled = true;
            return;
        }

        if (LibraryTree.SelectedItem is not FolderNodeViewModel folder || _viewModel.Library.For(folder) is not { } library)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.F2:
                library.RenameFolder(folder);
                e.Handled = true;
                break;
            case Key.Delete:
                library.DeleteFolder(folder);
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Fills the "Move to Folder" submenu when it opens: the host of the virtual machine (top level), then each of its folders with an indent.
    /// The folder of the virtual machine has a check mark.
    /// </summary>
    /// <param name="sender">The "Move to Folder" menu item.</param>
    /// <param name="e">The event data.</param>
    private void OnMoveToFolderSubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu || e.OriginalSource != menu || TargetVm(sender) is not { } vm
            || _viewModel.Library.For(vm) is not { } library)
        {
            return;
        }

        string? current = library.Library.GetFolderId(vm.Id);
        menu.Items.Clear();
        foreach ((string? folderId, string name, int depth) in library.GetFolderChoices())
        {
            var item = new MenuItem
            {
                Header = name,
                Padding = new Thickness(depth * 14, 0, 0, 0),
                IsChecked = folderId == current,
            };
            item.Click += (_, _) => library.MoveVm(vm, folderId);
            menu.Items.Add(item);
        }
    }

    /// <summary>
    /// Gives the virtual machine for a menu item, a link or a command source: its data item, or else the virtual machine
    /// of the open tab, or else the selected virtual machine. A command of the virtual machine context menu starts at the
    /// library or list item that was clicked (see <see cref="OnVmContextMenuOpened"/>), so its data item is that virtual machine.
    /// </summary>
    /// <param name="source">The menu item, the link or the source element of a command. Can be null.</param>
    /// <returns>The virtual machine, or null when there is none.</returns>
    private VmItemViewModel? TargetVm(object? source)
    {
        return (source as FrameworkElement)?.DataContext as VmItemViewModel ?? _viewModel.ResolveTarget(null);
    }

    /// <summary>
    /// Gives the folder node or the host node that holds a virtual machine.
    /// </summary>
    /// <param name="vm">The virtual machine. Null gives null.</param>
    /// <returns>The container node, or null.</returns>
    private ContainerNodeViewModel? ContainerOf(VmItemViewModel? vm)
    {
        if (vm is null || _viewModel.Library.For(vm) is not { } library)
        {
            return null;
        }

        string? folderId = library.Library.GetFolderId(vm.Id);
        return FindNode(library.HostNode, n => n is ContainerNodeViewModel c && c.FolderId == folderId) as ContainerNodeViewModel;
    }

    /// <summary>
    /// Finds a node in the tree, depth first.
    /// </summary>
    /// <param name="root">The node to start from.</param>
    /// <param name="match">The condition.</param>
    /// <returns>The first node that agrees with the condition, or null.</returns>
    private static LibraryNodeViewModel? FindNode(LibraryNodeViewModel root, Func<LibraryNodeViewModel, bool> match)
    {
        if (match(root))
        {
            return root;
        }

        foreach (LibraryNodeViewModel child in root.Children.OfType<LibraryNodeViewModel>())
        {
            if (FindNode(child, match) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Selects a node in the library tree and shows it. The parents of the node must be expanded.
    /// </summary>
    /// <param name="node">The node.</param>
    private void SelectInTree(LibraryNodeViewModel node)
    {
        LibraryTree.UpdateLayout();
        if (FindContainer(LibraryTree, node) is { } item)
        {
            item.IsSelected = true;
            item.BringIntoView();
        }
    }

    /// <summary>
    /// Finds the tree item of a data item, depth first through the generated tree items.
    /// </summary>
    /// <param name="parent">The tree or a tree item.</param>
    /// <param name="data">The data item.</param>
    /// <returns>The tree item, or null when it is not generated.</returns>
    private static TreeViewItem? FindContainer(ItemsControl parent, object data)
    {
        if (parent.ItemContainerGenerator.ContainerFromItem(data) is TreeViewItem direct)
        {
            return direct;
        }

        foreach (object child in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem item && FindContainer(item, data) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Keeps the item under the mouse when the left button goes down, as a possible drag start.
    /// </summary>
    /// <param name="sender">The library tree or the Home list.</param>
    /// <param name="e">The mouse data.</param>
    private void OnDragSourceMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        object? data = (e.OriginalSource as FrameworkElement)?.DataContext;
        _dragItem = data is VmItemViewModel or FolderNodeViewModel ? data : null;
    }

    /// <summary>
    /// Starts a drag when the mouse moves far enough with the left button down.
    /// A virtual machine or a folder can be dragged.
    /// </summary>
    /// <param name="sender">The library tree or the Home list.</param>
    /// <param name="e">The mouse data.</param>
    private void OnDragSourceMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragItem is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Vector moved = e.GetPosition(null) - _dragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        object item = _dragItem;
        _dragItem = null;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DragFormat, item), DragDropEffects.Move);
        ClearDropTarget();
    }

    /// <summary>
    /// Shows if the node under the mouse accepts the dragged item, and marks the node.
    /// </summary>
    /// <param name="sender">The library tree.</param>
    /// <param name="e">The drag data.</param>
    private void OnLibraryDragOver(object sender, DragEventArgs e)
    {
        TreeViewItem? target = DropTargetAt(e, out _);
        e.Effects = target is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;

        if (target != _dropTarget)
        {
            ClearDropTarget();
            if (target is not null)
            {
                _dropTarget = target;
                target.SetResourceReference(BackgroundProperty, DropHighlightKey);
            }
        }
    }

    /// <summary>
    /// Removes the drop mark when the drag leaves the tree.
    /// </summary>
    /// <param name="sender">The library tree.</param>
    /// <param name="e">Not used.</param>
    private void OnLibraryDragLeave(object sender, DragEventArgs e) => ClearDropTarget();

    /// <summary>
    /// Does the operation of the node under the mouse for the dropped item: move to a folder, add a tag,
    /// or open the Migrate dialog for a virtual machine that is dropped on a different host.
    /// </summary>
    /// <param name="sender">The library tree.</param>
    /// <param name="e">The drag data.</param>
    private void OnLibraryDrop(object sender, DragEventArgs e)
    {
        if (DropTargetAt(e, out object? item) is { DataContext: LibraryNodeViewModel node } && item is not null)
        {
            if (IsMigrationDrop(node, item))
            {
                // A virtual machine that is dropped on a different host moves to that host.
                ClearDropTarget();
                e.Handled = true;
                ShowMigrateDialog((VmItemViewModel)item, ((HostNodeViewModel)node).Host);
                return;
            }

            node.Drop(item);
        }

        ClearDropTarget();
        e.Handled = true;
    }

    /// <summary>
    /// Finds the node under the mouse that accepts the dragged item. When the mouse is on a virtual machine,
    /// the target is the node that holds it.
    /// </summary>
    /// <param name="e">The drag data.</param>
    /// <param name="item">The dragged item, or null when the data is not a library item.</param>
    /// <returns>The tree item of the target node, or null when no node accepts the item.</returns>
    private TreeViewItem? DropTargetAt(DragEventArgs e, out object? item)
    {
        item = e.Data.GetDataPresent(DragFormat) ? e.Data.GetData(DragFormat) : null;
        if (item is null)
        {
            return null;
        }

        for (DependencyObject? d = e.OriginalSource as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is TreeViewItem { DataContext: LibraryNodeViewModel node } treeItem)
            {
                return node.CanDrop(item) || IsMigrationDrop(node, item) ? treeItem : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Removes the mark from the last drop target.
    /// </summary>
    private void ClearDropTarget()
    {
        _dropTarget?.ClearValue(BackgroundProperty);
        _dropTarget = null;
    }
}
