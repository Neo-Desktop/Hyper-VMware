using System.Windows;
using System.Windows.Controls;
using HyperVmware.ViewModels.HostSettings;

namespace HyperVmware.Views.Settings;

/// <summary>
/// The "Hyper-V Settings" dialog of one host. It reads the settings when it opens.
/// OK applies the changes and closes the dialog. Apply applies the changes and keeps the dialog open.
/// </summary>
public partial class HostSettingsDialog : Window
{
    private readonly HostSettingsDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the dialog.</param>
    public HostSettingsDialog(HostSettingsDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        // The list shows settings, not devices.
        if (SettingsList.View is GridView columns)
        {
            columns.Columns[0].Header = "Setting";
        }

        Loaded += async (_, _) => await viewModel.LoadAsync();
    }

    /// <summary>
    /// Applies the changes. The dialog closes when all the changes are applied.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private async void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (await _viewModel.ApplyAsync())
        {
            DialogResult = true;
        }
    }

    /// <summary>
    /// Applies the changes. The dialog stays open.
    /// </summary>
    /// <param name="sender">The Apply button.</param>
    /// <param name="e">Not used.</param>
    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.ApplyAsync();
    }
}
