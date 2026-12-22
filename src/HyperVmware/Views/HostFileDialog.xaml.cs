using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HyperVmware.Services.HostFiles;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The file dialog for a remote host. The folders and the checks are in <see cref="HostFileDialogViewModel"/>.
/// </summary>
public partial class HostFileDialog : Window
{
    private readonly HostFileDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the dialog.</param>
    public HostFileDialog(HostFileDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.LoadAsync();
    }

    /// <summary>
    /// Closes the dialog when the selected path is correct.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private async void OnOkClick(object sender, RoutedEventArgs e) => await AcceptAsync();

    /// <summary>
    /// Opens the folder, or selects the file, that the user double-clicks.
    /// </summary>
    /// <param name="sender">The list.</param>
    /// <param name="e">The mouse data. A double-click on a column header does nothing.</param>
    private async void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement((ListView)sender, (DependencyObject)e.OriginalSource) is not ListViewItem { Content: HostFileItem item })
        {
            return;
        }

        if (item.IsFolder)
        {
            await _viewModel.OpenFolderAsync(item.Path);
        }
        else
        {
            await AcceptAsync();
        }
    }

    /// <summary>
    /// Shows the typed folder when the user pushes Enter in the address box. Without this, Enter pushes the OK button.
    /// </summary>
    /// <param name="sender">The address box.</param>
    /// <param name="e">The key.</param>
    private void OnFolderKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _viewModel.GoCommand.Execute(null);
        }
    }

    /// <summary>
    /// Checks the selected path and closes the dialog when it is correct.
    /// </summary>
    /// <returns>A task that completes when the check is done.</returns>
    private async Task AcceptAsync()
    {
        // The user can close the dialog while the host does the check.
        if (await _viewModel.AcceptAsync() && IsVisible)
        {
            DialogResult = true;
        }
    }
}
