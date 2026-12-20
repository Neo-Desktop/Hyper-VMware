using System.Windows.Controls;
using System.Windows.Input;

namespace HyperVmware;

/// <summary>
/// The mouse actions of the virtual machine tabs.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Closes a tab when the user releases the middle button on it. The Home tab does not close.
    /// </summary>
    /// <param name="sender">The tab.</param>
    /// <param name="e">The button data.</param>
    private void OnTabMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || sender is not TabItem { DataContext: { } tab })
        {
            return;
        }

        if (_viewModel.CloseTabCommand.CanExecute(tab))
        {
            _viewModel.CloseTabCommand.Execute(tab);
            e.Handled = true;
        }
    }
}
