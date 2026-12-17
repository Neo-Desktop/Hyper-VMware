using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Clone Virtual Machine Wizard". It is similar to VM > Manage > Clone in VMware Workstation.
/// </summary>
public partial class CloneWizard : TransferDialogWindow
{
    private readonly CloneWizardViewModel _viewModel;

    /// <summary>
    /// Makes the wizard. The snapshot list loads when the window opens.
    /// </summary>
    /// <param name="viewModel">The view model of the clone.</param>
    public CloneWizard(CloneWizardViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
        Loaded += async (_, _) => await _viewModel.LoadSnapshotsAsync();
    }

    /// <summary>
    /// Lets the user select the parent folder of the clone. The clone folder is the selected folder and the clone name.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        string parent = System.IO.Path.GetDirectoryName(_viewModel.Location) ?? string.Empty;
        if (BrowseFolder("Select the folder for the clone", parent) is { } folder)
        {
            _viewModel.Location = System.IO.Path.Combine(folder, _viewModel.Name.Trim());
        }
    }
}
