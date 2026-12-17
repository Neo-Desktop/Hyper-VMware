using System.Windows;
using System.Windows.Controls;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;

namespace HyperVmware.Views;

/// <summary>
/// Selects the tree item style for each item of the library tree: one style for the nodes
/// (host, folders, tags) and one style for the virtual machines.
/// </summary>
/// <remarks>
/// The node style binds the expanded state, which the virtual machine items do not have.
/// Two styles prevent binding errors for the virtual machine items.
/// </remarks>
public sealed class LibraryItemStyleSelector : StyleSelector
{
    /// <summary>The style for <see cref="LibraryNodeViewModel"/> items.</summary>
    public Style? NodeStyle { get; set; }

    /// <summary>The style for <see cref="VmItemViewModel"/> items.</summary>
    public Style? VmStyle { get; set; }

    /// <summary>
    /// Selects the style for an item.
    /// </summary>
    /// <param name="item">The data item.</param>
    /// <param name="container">The tree item.</param>
    /// <returns>The style, or null for the default style.</returns>
    public override Style? SelectStyle(object item, DependencyObject container) => item switch
    {
        LibraryNodeViewModel => NodeStyle,
        VmItemViewModel => VmStyle,
        _ => base.SelectStyle(item, container),
    };
}
