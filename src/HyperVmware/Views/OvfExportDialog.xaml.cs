using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Export to OVF" dialog. It is similar to File > Export to OVF in VMware Workstation.
/// </summary>
public partial class OvfExportDialog : TransferDialogWindow
{
    private readonly OvfExportDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog. It reads the virtual machine when it opens.
    /// </summary>
    /// <param name="viewModel">The view model of the export.</param>
    public OvfExportDialog(OvfExportDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
        Loaded += async (_, _) => await viewModel.ReadAsync();
    }

    /// <summary>
    /// Lets the user select the package file.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        if (BrowseSaveFile("Export to OVF", "OVF package in one file (*.ova)|*.ova|OVF descriptor and disk files (*.ovf)|*.ovf", _viewModel.TargetPath) is { } file)
        {
            _viewModel.TargetPath = file;
        }
    }
}
