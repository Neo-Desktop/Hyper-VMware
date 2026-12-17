using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Import Virtual Machine" dialog. It has the same import types as Hyper-V Manager:
/// copy, restore and register in place.
/// </summary>
public partial class ImportDialog : TransferDialogWindow
{
    private readonly ImportDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the import.</param>
    public ImportDialog(ImportDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
    }

    /// <summary>
    /// Lets the user select an export folder as the import source.
    /// </summary>
    /// <param name="sender">The Folder button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseFolderClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFolder("Select the export folder", _viewModel.SourcePath) is { } folder)
        {
            _viewModel.SourcePath = folder;
        }
    }

    /// <summary>
    /// Lets the user select a configuration file as the import source.
    /// </summary>
    /// <param name="sender">The File button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseFileClick(object sender, RoutedEventArgs e)
    {
        if (BrowseConfigurationFile("Select the virtual machine configuration file") is { } file)
        {
            _viewModel.SourcePath = file;
        }
    }

    /// <summary>
    /// Lets the user select the destination folder for a copy.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseDestinationClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFolder("Select the destination folder", _viewModel.DestinationFolder) is { } folder)
        {
            _viewModel.DestinationFolder = folder;
        }
    }
}
