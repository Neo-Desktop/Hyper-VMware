using System.Windows;
using System.Windows.Controls;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Settings;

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
        if (sender is not Button { Tag: TextBox box, DataContext: IMediaFilePage page } button)
        {
            return;
        }

        var request = new HostFileRequest(page.BrowsesForNewFile ? HostFileMode.SaveFile : HostFileMode.OpenFile, "Browse for a File")
        {
            Filter = page.BrowseFilter,
            InitialPath = box.Text,
            DefaultExtension = page.DefaultExtension,
        };
        if (HostFilePicker.Pick(Window.GetWindow(button), request) is { } path)
        {
            box.Text = path;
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

        var request = new HostFileRequest(HostFileMode.Folder, "Browse for a Folder") { InitialPath = box.Text };
        if (HostFilePicker.Pick(Window.GetWindow(button), request) is { } folder)
        {
            box.Text = folder;
        }
    }
}
