using System.Windows;
using System.Windows.Controls;
using HyperVmware.ViewModels.Settings;
using Microsoft.Win32;

namespace HyperVmware.Views.Settings;

/// <summary>
/// The code of the page templates: the "Browse..." buttons. Each button has the text box that gets the path in its Tag.
/// </summary>
public partial class SettingsPageTemplates : ResourceDictionary
{
    /// <summary>
    /// Makes the resource dictionary.
    /// </summary>
    public SettingsPageTemplates()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Shows a file dialog for the media of a drive page and puts the selected path into the text box.
    /// For a new virtual disk, the dialog is a "save" dialog, so that the user can type a new file name.
    /// </summary>
    /// <param name="sender">The "Browse..." button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseMediaClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TextBox box, DataContext: DrivePageViewModel page } button)
        {
            return;
        }

        FileDialog dialog = page is HardDiskPageViewModel { CreateNew: true }
            ? new SaveFileDialog { DefaultExt = ".vhdx", OverwritePrompt = true }
            : new OpenFileDialog { CheckFileExists = true };
        dialog.Filter = page.BrowseFilter;
        dialog.FileName = box.Text;

        if (dialog.ShowDialog(Window.GetWindow(button)) == true)
        {
            box.Text = dialog.FileName;
        }
    }

    /// <summary>
    /// Shows a folder dialog and puts the selected folder into the text box.
    /// </summary>
    /// <param name="sender">The "Browse..." button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseFolderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TextBox box } button)
        {
            return;
        }

        var dialog = new OpenFolderDialog { InitialDirectory = box.Text };
        if (dialog.ShowDialog(Window.GetWindow(button)) == true)
        {
            box.Text = dialog.FolderName;
        }
    }
}
