using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Migrate" dialog. It moves a virtual machine to a different host, to a different folder, or both,
/// as the Migrate wizard of vSphere (vMotion and Storage vMotion).
/// </summary>
public partial class MigrateDialog : TransferDialogWindow
{
    private readonly MigrateDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the migration.</param>
    public MigrateDialog(MigrateDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
        Loaded += async (_, _) => await viewModel.RefreshLiveMigrationAsync();
    }

    /// <summary>
    /// Lets the user select the destination folder. The view model enables Browse only when the folder is on this computer.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        if (BrowseFolder("Select the destination folder", _viewModel.DestinationFolder) is { } folder)
        {
            _viewModel.DestinationFolder = folder;
        }
    }
}
