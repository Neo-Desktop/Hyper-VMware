using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Import VMware or OVF Virtual Machine" dialog. It reads a .vmx, .ovf, .ova or .vmdk file on the host,
/// shows the hardware, and imports the virtual machine with converted VHDX disks.
/// </summary>
public partial class ForeignImportDialog : TransferDialogWindow
{
    /// <summary>The file types of the Browse dialog.</summary>
    private const string SourceFilter =
        "VMware and OVF (*.vmx;*.ovf;*.ova;*.vmdk)|*.vmx;*.ovf;*.ova;*.vmdk|VMware virtual machine (*.vmx)|*.vmx|OVF package (*.ovf;*.ova)|*.ovf;*.ova|VMware disk (*.vmdk)|*.vmdk|All files (*.*)|*.*";

    private readonly ForeignImportDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the import.</param>
    public ForeignImportDialog(ForeignImportDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
    }

    /// <summary>
    /// Lets the user select the source file, then reads it.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private async void OnBrowseSourceClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFile("Select the VMware virtual machine, OVF package or VMware disk", SourceFilter) is { } file)
        {
            _viewModel.SourcePath = file;
            await _viewModel.ReadAsync();
        }
    }

    /// <summary>
    /// Lets the user select the parent folder of the new virtual machine.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseLocationClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFolder("Select the folder for the new virtual machine", _viewModel.Location) is { } folder)
        {
            _viewModel.Location = folder;
        }
    }
}
