using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Export Virtual Machine" dialog. It is similar to "Export" in VMware Workstation.
/// </summary>
public partial class ExportDialog : TransferDialogWindow
{
    private readonly ExportDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the export.</param>
    public ExportDialog(ExportDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
    }

    /// <summary>
    /// Lets the user select the export folder.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFolder("Select the export folder", _viewModel.DestinationFolder) is { } folder)
        {
            _viewModel.DestinationFolder = folder;
        }
    }
}
