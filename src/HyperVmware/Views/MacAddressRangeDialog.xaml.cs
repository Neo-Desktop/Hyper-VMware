using System.Windows;
using HyperVmware.ViewModels.Network;

namespace HyperVmware.Views;

/// <summary>
/// The MAC Address Range dialog. It uses <see cref="MacAddressRangeViewModel"/> for its data.
/// </summary>
public partial class MacAddressRangeDialog : Window
{
    private readonly MacAddressRangeViewModel _viewModel;

    /// <summary>
    /// Makes the dialog and starts to read the range.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    public MacAddressRangeDialog(MacAddressRangeViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.LoadAsync();
    }

    /// <summary>
    /// Writes the range and closes the dialog when the host accepts it.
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
}
