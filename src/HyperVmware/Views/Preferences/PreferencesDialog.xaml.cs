using System.IO;
using System.Windows;
using HyperVmware.ViewModels.Preferences;
using Microsoft.Win32;

namespace HyperVmware.Views.Preferences;

/// <summary>
/// The Edit > Preferences dialog. It shows a <see cref="PreferencesViewModel"/> and keeps the changes when the user clicks OK.
/// </summary>
public partial class PreferencesDialog : Window
{
    private readonly PreferencesViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The dialog data.</param>
    public PreferencesDialog(PreferencesViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// Keeps the changes and closes the dialog. When the file cannot be written, the method tells the user;
    /// the changes apply until the application closes.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.Apply())
        {
            MessageBox.Show(
                this,
                "The preferences apply now, but they could not be saved. They are lost when Hyper-VMware closes.",
                "Preferences",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        DialogResult = true;
    }

    /// <summary>
    /// Shows a folder dialog to select the default location for virtual machines.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Select the Default Location for Virtual Machines" };
        if (Directory.Exists(_viewModel.DefaultVmFolder))
        {
            dialog.InitialDirectory = _viewModel.DefaultVmFolder;
        }

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.DefaultVmFolder = dialog.FolderName;
        }
    }
}
