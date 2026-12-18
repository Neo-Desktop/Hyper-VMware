using System.ComponentModel;
using System.Windows;
using HyperVmware.ViewModels.Disks;

namespace HyperVmware.Views.Disks;

/// <summary>
/// The "Virtual Disk Utilities" dialog. It shows the virtual hard disks of one virtual machine and maps,
/// compacts and converts them, as the disk utilities of VMware Workstation.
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
