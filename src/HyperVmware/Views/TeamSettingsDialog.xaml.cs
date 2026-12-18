using System.Windows;
using HyperVmware.ViewModels.Library;

namespace HyperVmware.Views;

/// <summary>
/// The Team Settings dialog of a library folder: makes the folder a team, and sets the start order and the start delay.
/// </summary>
public partial class TeamSettingsDialog : Window
{
    private readonly TeamSettingsViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the team settings.</param>
    public TeamSettingsDialog(TeamSettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// Closes the dialog with the OK result when the values are correct.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Problem is null)
        {
            DialogResult = true;
        }
    }
}
