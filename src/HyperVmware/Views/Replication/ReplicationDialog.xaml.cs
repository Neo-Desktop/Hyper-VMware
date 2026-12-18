using System.ComponentModel;
using System.Windows;
using HyperVmware.ViewModels.Replication;

namespace HyperVmware.Views.Replication;

/// <summary>
/// The Replication dialog of one virtual machine. It enables Hyper-V Replica, shows the replication status and does
/// the failover operations.
/// </summary>
public partial class ReplicationDialog : Window
{
    private readonly ReplicationViewModel _viewModel;

    /// <summary>
    /// Makes the dialog. The replication data loads when the dialog opens.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public ReplicationDialog(ReplicationViewModel viewModel)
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
