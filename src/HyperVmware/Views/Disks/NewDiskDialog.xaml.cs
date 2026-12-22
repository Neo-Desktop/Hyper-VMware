using System.Windows;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;

namespace HyperVmware.Views.Disks;

/// <summary>
/// The "New Virtual Disk" dialog. It closes when the disk is made.
/// </summary>
public partial class NewDiskDialog : TransferDialogWindow
{
    private readonly NewDiskViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public NewDiskDialog(NewDiskViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);

        // The view model is busy until the event handlers end, and OnClosing does not close a busy dialog.
        viewModel.Completed += (_, _) => Dispatcher.BeginInvoke(Close);
    }

    /// <summary>
    /// Lets the user select the folder and the name of the new file.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowsePathClick(object sender, RoutedEventArgs e)
    {
        var request = new HostFileRequest(HostFileMode.SaveFile, "New Virtual Disk")
        {
            Filter = "VHDX files (*.vhdx)|*.vhdx|VHD files (*.vhd)|*.vhd",
            DefaultExtension = ".vhdx",
            OverwritePrompt = false,
        };
        _viewModel.Path = HostFilePicker.Pick(this, request) ?? _viewModel.Path;
    }

    /// <summary>
    /// Lets the user select the parent disk.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseParentClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFile("Select the Parent Disk", SettingsRules.VirtualDiskRules.BrowseFilter) is { } path)
        {
            _viewModel.ParentPath = path;
        }
    }
}
