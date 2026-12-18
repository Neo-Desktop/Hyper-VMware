using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Console Session Settings" dialog: basic or enhanced session, the resolution and the local resources.
/// </summary>
public partial class ConsoleSessionSettingsDialog : Window
{
    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The settings to show and change.</param>
    public ConsoleSessionSettingsDialog(ConsoleSessionSettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    /// <summary>
    /// Closes the dialog with the result true.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
