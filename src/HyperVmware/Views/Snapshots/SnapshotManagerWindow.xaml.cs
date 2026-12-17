using System.Windows;
using HyperVmware.ViewModels.Snapshots;

namespace HyperVmware.Views.Snapshots;

/// <summary>
/// The VMware-style Snapshot Manager window: the checkpoint tree, the commands and the details of the selected checkpoint.
/// The window uses <see cref="SnapshotManagerViewModel"/> for its data and reads the tree when it opens.
/// </summary>
public partial class SnapshotManagerWindow : Window
{
    /// <summary>
    /// Makes the window.
    /// </summary>
    /// <param name="viewModel">The view model of the window.</param>
    public SnapshotManagerWindow(SnapshotManagerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (_, _) =>
        {
            await viewModel.LoadAsync();
            Tree.Focus();
        };
    }

    /// <summary>
    /// Closes the window.
    /// </summary>
    /// <param name="sender">The Close button.</param>
    /// <param name="e">Not used.</param>
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
