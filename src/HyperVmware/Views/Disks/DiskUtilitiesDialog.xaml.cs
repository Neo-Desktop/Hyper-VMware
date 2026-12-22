using System.ComponentModel;
using System.Windows;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Disks;

namespace HyperVmware.Views.Disks;

/// <summary>
/// The "Virtual Disk Utilities" dialog. It shows the virtual hard disks of one virtual machine and the disks that the user opens,
/// and does the disk operations of <see cref="DiskUtilitiesViewModel"/>.
/// </summary>
public partial class DiskUtilitiesDialog : Window
{
    private readonly DiskUtilitiesViewModel _viewModel;

    /// <summary>
    /// Makes the dialog. The disks load when the dialog opens.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public DiskUtilitiesDialog(DiskUtilitiesViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    /// <summary>
    /// Lets the user select a disk file, and opens it.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private async void OnBrowseOpenClick(object sender, RoutedEventArgs e)
    {
        if (BrowseDisk("Open Virtual Disk") is { } path)
        {
            await _viewModel.OpenAsync(path);
        }
    }

    /// <summary>
    /// Lets the user select the parent disk.
    /// </summary>
    /// <param name="sender">The Browse button.</param>
    /// <param name="e">Not used.</param>
    private void OnBrowseParentClick(object sender, RoutedEventArgs e)
    {
        if (BrowseDisk("Select the Parent Disk") is { } path)
        {
            _viewModel.NewParentPath = path;
        }
    }

    /// <summary>
    /// Opens the New Virtual Disk dialog, and shows the new disk in the list.
    /// </summary>
    /// <param name="sender">The New Disk button.</param>
    /// <param name="e">Not used.</param>
    private async void OnNewDiskClick(object sender, RoutedEventArgs e)
    {
        NewDiskViewModel newDisk = _viewModel.NewDisk();
        var dialog = new NewDiskDialog(newDisk) { Owner = this };
        HostFilePicker.SetRemoteFiles(dialog, HostFilePicker.GetRemoteFiles(this));
        dialog.ShowDialog();
        if (newDisk.Created is { } created)
        {
            await _viewModel.OpenAsync(created.Path);
        }
    }

    /// <summary>
    /// Shows the open file dialog for a virtual disk.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <returns>The file, or null when the user cancels.</returns>
    private string? BrowseDisk(string title) =>
        HostFilePicker.Pick(this, new HostFileRequest(HostFileMode.OpenFile, title) { Filter = SettingsRules.VirtualDiskRules.BrowseFilter });

    /// <summary>
    /// Keeps the dialog open while an operation runs, and asks the operation to stop.
    /// The user can close the dialog when the operation has stopped.
    /// </summary>
    /// <param name="e">The close data.</param>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            e.Cancel = true;
            _viewModel.StopCommand.Execute(null);
        }

        base.OnClosing(e);
    }
}
