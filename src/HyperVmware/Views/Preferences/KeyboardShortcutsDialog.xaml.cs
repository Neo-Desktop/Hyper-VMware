using System.Windows;
using HyperVmware.Preferences;

namespace HyperVmware.Views.Preferences;

/// <summary>
/// The list of the keyboard shortcuts. The list comes from <see cref="Hotkeys.Shortcuts"/>, the same list as on the Hotkeys page.
/// </summary>
public partial class KeyboardShortcutsDialog : Window
{
    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="modifiers">The hotkey combination from the preferences.</param>
    public KeyboardShortcutsDialog(HotkeyModifiers modifiers)
    {
        InitializeComponent();
        ShortcutList.ItemsSource = Hotkeys.Shortcuts(modifiers);
    }

    /// <summary>
    /// Closes the dialog.
    /// </summary>
    /// <param name="sender">The Close button.</param>
    /// <param name="e">Not used.</param>
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
