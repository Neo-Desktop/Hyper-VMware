using System.ComponentModel;
using System.Windows;
using HyperVmware.ViewModels.Replication;

namespace HyperVmware.Views.Replication;

/// <summary>
/// The Replica Server Settings dialog of a host: enable the host as a Hyper-V Replica server and select the primary servers.
/// </summary>
public partial class ReplicaServerSettingsDialog : Window
{
    private readonly ReplicaServerSettingsViewModel _viewModel;

    /// <summary>
    /// Makes the dialog. The settings load when the dialog opens.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public ReplicaServerSettingsDialog(ReplicaServerSettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    /// <summary>
    /// Keeps the dialog open while an operation runs, and asks the operation to stop.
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
