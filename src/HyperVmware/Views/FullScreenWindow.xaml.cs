using System.Windows;
using System.Windows.Input;

namespace HyperVmware.Views;

/// <summary>
/// A borderless full-screen window for a console view. The bar at the top becomes clear when the
/// pointer is on it. Push Ctrl+Alt+Enter or Esc to close the window.
/// </summary>
public partial class FullScreenWindow : Window
{
    /// <summary>
    /// Makes the window.
    /// </summary>
    /// <param name="view">The element that shows the console.</param>
    /// <param name="title">The virtual machine name.</param>
    public FullScreenWindow(FrameworkElement view, string title)
    {
        InitializeComponent();
        Title = $"{title} - Hyper-VMware";
        TitleText.Text = title;
        Host.Content = view;
        Bar.MouseEnter += (_, _) => Bar.Opacity = 1;
        Bar.MouseLeave += (_, _) => Bar.Opacity = 0.15;
    }

    /// <summary>
    /// Closes the window when the user pushes Esc or Ctrl+Alt+Enter.
    /// </summary>
    /// <param name="e">The key data.</param>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool ctrlAlt = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape || (ctrlAlt && key == Key.Enter))
        {
            Close();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    /// <summary>
    /// Closes the window.
    /// </summary>
    /// <param name="sender">The exit button.</param>
    /// <param name="e">Not used.</param>
    private void OnExitClick(object sender, RoutedEventArgs e) => Close();
}
