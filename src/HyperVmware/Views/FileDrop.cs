using System.Windows;
using System.Windows.Input;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// An attached behavior that lets an element take files from File Explorer. On a drop, it runs a command
/// with a <see cref="FileDropRequest"/>. The target of the request is the data context of the element.
/// </summary>
/// <example><c>views:FileDrop.Command="{Binding Sharing.DropCommand}"</c></example>
public static class FileDrop
{
    /// <summary>The command to run on a drop.</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(FileDrop), new PropertyMetadata(null, OnCommandChanged));

    /// <summary>Gets the drop command of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The command, or null.</returns>
    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    /// <summary>Sets the drop command of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The command, or null to stop taking drops.</param>
    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    /// <summary>Adds or removes the drag event handlers when the command changes.</summary>
    /// <param name="d">The element.</param>
    /// <param name="e">The change.</param>
    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        element.DragOver -= OnDragOver;
        element.Drop -= OnDrop;
        element.AllowDrop = e.NewValue is not null;
        if (e.NewValue is not null)
        {
            element.DragOver += OnDragOver;
            element.Drop += OnDrop;
        }
    }

    /// <summary>Shows the copy cursor for files.</summary>
    /// <param name="sender">The element.</param>
    /// <param name="e">The drag data.</param>
    private static void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Runs the command with the dropped paths.</summary>
    /// <param name="sender">The element.</param>
    /// <param name="e">The drop data.</param>
    private static void OnDrop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement element || e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        var request = new FileDropRequest(element.DataContext, paths);
        ICommand? command = GetCommand(element);
        if (command?.CanExecute(request) == true)
        {
            command.Execute(request);
        }

        e.Handled = true;
    }
}
