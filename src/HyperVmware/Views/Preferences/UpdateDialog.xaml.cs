using System.Windows;
using HyperVmware.ViewModels.Preferences;

namespace HyperVmware.Views.Preferences;

/// <summary>
/// The "Software Updates" dialog. It shows an <see cref="UpdateCheckViewModel"/>.
/// The dialog closes after the user skips the offered version.
/// </summary>
public partial class UpdateDialog : Window
{
    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The update check.</param>
    public UpdateDialog(UpdateCheckViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.Skipped += (_, _) => Close();
    }

    /// <summary>
    /// Closes the dialog.
    /// </summary>
    /// <param name="sender">The Close button.</param>
    /// <param name="e">Not used.</param>
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
