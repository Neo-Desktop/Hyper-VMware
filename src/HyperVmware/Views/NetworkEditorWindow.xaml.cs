using System.ComponentModel;
using System.Windows;
using HyperVmware.ViewModels.Network;

namespace HyperVmware.Views;

/// <summary>
/// The Virtual Network Editor window. It uses <see cref="NetworkEditorViewModel"/> for its data.
/// </summary>
public partial class NetworkEditorWindow : Window
{
    private readonly NetworkEditorViewModel _viewModel;

    /// <summary>
    /// Makes the window and starts to read the switches.
    /// </summary>
    /// <param name="viewModel">The view model of the editor.</param>
    public NetworkEditorWindow(NetworkEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _viewModel.Confirm = question =>
            MessageBox.Show(this, question, "Virtual Network Editor", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.LoadAsync();
    }

    /// <summary>
    /// Asks the user before the window closes with changes that are not applied. The window does not close while a write is in progress.
    /// </summary>
    /// <param name="e">Set Cancel to keep the window open.</param>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_viewModel.IsBusy)
        {
            e.Cancel = true;
            return;
        }

        if (DialogResult != true && _viewModel.HasChanges)
        {
            MessageBoxResult answer = MessageBox.Show(
                this,
                "Discard the changes that are not applied?",
                "Virtual Network Editor",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            e.Cancel = answer != MessageBoxResult.Yes;
        }
    }

    /// <summary>
    /// Applies the changes. The window stays open.
    /// </summary>
    /// <param name="sender">The Apply button.</param>
    /// <param name="e">Not used.</param>
    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.ApplyAsync();
    }

    /// <summary>
    /// Applies the changes and closes the window when they are applied.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private async void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.HasChanges || await _viewModel.ApplyAsync())
        {
            DialogResult = true;
        }
    }

    /// <summary>
    /// Opens the NAT settings (port forwarding) of the selected switch.
    /// </summary>
    /// <param name="sender">The NAT Settings button.</param>
    /// <param name="e">Not used.</param>
    private void OnNatSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedSwitch is { } item)
        {
            new NatSettingsDialog(item) { Owner = this }.ShowDialog();
        }
    }
}
