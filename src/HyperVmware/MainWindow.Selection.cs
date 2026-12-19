using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HyperVmware.ViewModels;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that gives the multiple selection of virtual machines, as in VMware Workstation:
/// Ctrl+click and Shift+click in the Home list and in the library tree. The two views show the same selection
/// (<see cref="MainViewModel.Selection"/>), and the power and snapshot commands act on all selected virtual machines.
/// </summary>
public partial class MainWindow
{
    /// <summary>The virtual machine list of the Home tab while it shows. The tab control makes a new list each time the Home tab opens.</summary>
    private ListView? _vmList;

    /// <summary>True while the window changes the selected rows of the Home list, so that the list does not change the selection again.</summary>
    private bool _syncingVmList;

    /// <summary>
    /// Starts the selection link between the view model and the Home list. Call this from the constructor.
    /// </summary>
    private void InitializeSelection()
    {
        _viewModel.Selection.Changed += (_, _) =>
        {
            PushSelectionToVmList();
            CommandManager.InvalidateRequerySuggested();
        };
    }

    /// <summary>
    /// Gives the virtual machines that a command acts on (see <see cref="MainViewModel.ResolveTargets"/>).
    /// A command of a context menu starts at the clicked row or tree item, so its data item is the clicked virtual machine.
    /// </summary>
    /// <param name="source">The menu item, the link or the source element of a command. Can be null.</param>
    /// <returns>The virtual machines. An empty list when there is none.</returns>
    private IReadOnlyList<VmItemViewModel> TargetVms(object? source) =>
        _viewModel.ResolveTargets((source as FrameworkElement)?.DataContext as VmItemViewModel);

    /// <summary>
    /// Keeps the Home list when it shows, and selects the rows of the current selection.
    /// </summary>
    /// <param name="sender">The virtual machine list.</param>
    /// <param name="e">Not used.</param>
    private void OnVmListLoaded(object sender, RoutedEventArgs e)
    {
        _vmList = sender as ListView;
        PushSelectionToVmList();
    }

    /// <summary>
    /// Forgets the Home list when the Home tab closes its content.
    /// </summary>
    /// <param name="sender">The virtual machine list.</param>
    /// <param name="e">Not used.</param>
    private void OnVmListUnloaded(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, _vmList))
        {
            _vmList = null;
        }
    }

    /// <summary>
    /// Copies the selected rows of the Home list to the selection, after a click, Ctrl+click, Shift+click or Ctrl+A.
    /// The list sends selection events while it loads, before it shows the selection. The method ignores them.
    /// </summary>
    /// <param name="sender">The virtual machine list.</param>
    /// <param name="e">Not used.</param>
    private void OnVmListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingVmList || sender is not ListView { IsLoaded: true } list)
        {
            return;
        }

        _viewModel.Selection.Replace(list.SelectedItems.OfType<VmItemViewModel>());
    }

    /// <summary>
    /// Selects the rows of the Home list that agree with the selection, for example after Ctrl+click in the library tree.
    /// The method does nothing when the list does not show or already has the same rows.
    /// </summary>
    private void PushSelectionToVmList()
    {
        if (_vmList is not { } list || _syncingVmList)
        {
            return;
        }

        IReadOnlyList<VmItemViewModel> wanted = _viewModel.Selection.Items;
        if (list.SelectedItems.Count == wanted.Count && list.SelectedItems.OfType<VmItemViewModel>().All(_viewModel.Selection.Contains))
        {
            return;
        }

        _syncingVmList = true;
        try
        {
            list.SelectedItems.Clear();
            foreach (VmItemViewModel vm in wanted)
            {
                list.SelectedItems.Add(vm);
            }
        }
        finally
        {
            _syncingVmList = false;
        }
    }

    /// <summary>
    /// Changes the selection when the user clicks a virtual machine in the library tree:
    /// Ctrl+click adds or removes it, Shift+click selects the range from the anchor, and a click selects it only.
    /// Ctrl+click and Shift+click do not open a tab. The method also keeps the drag start (see <see cref="OnDragSourceMouseDown"/>).
    /// </summary>
    /// <param name="sender">The library tree.</param>
    /// <param name="e">The mouse data.</param>
    private void OnLibraryTreeMouseDown(object sender, MouseButtonEventArgs e)
    {
        OnDragSourceMouseDown(sender, e);
        if (ItemAt<TreeViewItem>(e.OriginalSource) is not { DataContext: VmItemViewModel vm })
        {
            return;
        }

        ModifierKeys modifiers = Keyboard.Modifiers;
        if ((modifiers & ModifierKeys.Control) != 0)
        {
            _viewModel.Selection.Toggle(vm);
        }
        else if ((modifiers & ModifierKeys.Shift) != 0)
        {
            _viewModel.Selection.SelectRange(vm, VisibleTreeVms());
        }
        else
        {
            _viewModel.Selection.Select(vm);
            return;
        }

        // A modifier click changes only the selection: the tree item does not become the selected item, and no drag starts.
        // The item does not get the focus either, because a tree item that gets the focus becomes the selected item.
        _dragItem = null;
        e.Handled = true;
    }

    /// <summary>
    /// Gives the virtual machines that show in the library tree, from the top to the bottom.
    /// The virtual machines in a collapsed node do not show.
    /// </summary>
    /// <returns>The virtual machines. A virtual machine that shows in a folder and in a tag node is in the list two times.</returns>
    private List<VmItemViewModel> VisibleTreeVms()
    {
        var result = new List<VmItemViewModel>();
        CollectVisible(LibraryTree, result);
        return result;
    }

    /// <summary>
    /// Adds the virtual machines of an item and of its expanded children to a list, depth first.
    /// </summary>
    /// <param name="parent">The tree or an expanded tree item.</param>
    /// <param name="result">The list.</param>
    private static void CollectVisible(ItemsControl parent, List<VmItemViewModel> result)
    {
        foreach (object child in parent.Items)
        {
            if (child is VmItemViewModel vm)
            {
                result.Add(vm);
            }
            else if (parent.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem { IsExpanded: true } item)
            {
                CollectVisible(item, result);
            }
        }
    }

    /// <summary>
    /// Finds the element of a type that holds the source of an input event.
    /// </summary>
    /// <typeparam name="T">The element type, for example <see cref="TreeViewItem"/>.</typeparam>
    /// <param name="source">The source of the event.</param>
    /// <returns>The nearest element of the type, or null.</returns>
    private static T? ItemAt<T>(object? source)
        where T : DependencyObject
    {
        for (DependencyObject? d = source as DependencyObject; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is T found)
            {
                return found;
            }
        }

        return null;
    }
}
