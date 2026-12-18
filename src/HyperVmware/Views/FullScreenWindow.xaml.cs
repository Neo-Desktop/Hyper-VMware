using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using HyperVmware.Displays;
using HyperVmware.Preferences;

namespace HyperVmware.Views;

/// <summary>
/// A borderless full-screen window for a console view. The bar at the top becomes clear when the
/// pointer is on it. Push the full screen hotkey (Ctrl+Alt+Enter by default) or Esc to close the window.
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
        ExitButton.Content = $"Exit full screen ({Hotkeys.FullScreenText(App.Preferences.Current.HotkeyModifiers)})";
    }

    /// <summary>
    /// Shows the window over an area of the desktop that can include more than one monitor.
    /// WPF positions use device-independent units, and the monitors can have different scales. Thus the
    /// method sets the position in physical pixels with SetWindowPos.
    /// </summary>
    /// <param name="area">The area, in physical desktop pixels.</param>
    public void ShowOver(DisplayRect area)
    {
        WindowState = WindowState.Normal;
        SourceInitialized += (_, _) =>
        {
            nint handle = new WindowInteropHelper(this).Handle;
            const uint NoZOrder = 0x0004, NoActivate = 0x0010;
            SetWindowPos(handle, 0, area.X, area.Y, area.Width, area.Height, NoZOrder | NoActivate);
        };
        Show();
    }

    /// <summary>
    /// Closes the window when the user pushes Esc or the full screen hotkey (Ctrl+Alt+Enter by default).
    /// </summary>
    /// <param name="e">The key data.</param>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // HotkeyModifiers has the same values as ModifierKeys.
        bool hotkey = Hotkeys.Matches((HotkeyModifiers)Keyboard.Modifiers, App.Preferences.Current.HotkeyModifiers);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape || (hotkey && key == Key.Enter))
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
