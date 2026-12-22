using System.Windows;
using HyperVmware.Services;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The "Migrate" dialog. It moves a virtual machine to a different host, to a different folder, or both,
/// as the Migrate wizard of vSphere (vMotion and Storage vMotion).
/// </summary>
public partial class MigrateDialog : TransferDialogWindow
{
    private readonly MigrateDialogViewModel _viewModel;
    private readonly Func<string, HostConnection?>? _findHost;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the migration.</param>
    /// <param name="findHost">Gives the connection of a host by its display name, for the Browse button. Null for only this computer.</param>
    public MigrateDialog(MigrateDialogViewModel viewModel, Func<string, HostConnection?>? findHost = null)
    {
        _findHost = findHost;
        InitializeComponent();
        _viewModel = viewModel;
        Attach(viewModel);
        Loaded += async (_, _) => await viewModel.RefreshLiveMigrationAsync();
    }

    /// <summary>
    /// Lets the user select the destination folder. The dialog shows the files of the host that gets the folder.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        this.ForHost(_viewModel.FolderHost is { } host ? _findHost?.Invoke(host) : null);
        if (BrowseFolder("Select the destination folder", _viewModel.DestinationFolder) is { } folder)
        {
            _viewModel.DestinationFolder = folder;
        }
    }
}
