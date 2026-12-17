using System.Windows;
using HyperVmware.ViewModels;

namespace HyperVmware.Views;

/// <summary>
/// The shared folders and drag and drop settings of a virtual machine.
/// </summary>
public partial class SharedFoldersDialog : Window
{
    private readonly SharedFoldersDialogViewModel _model;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="model">The dialog view model.</param>
    public SharedFoldersDialog(SharedFoldersDialogViewModel model)
    {
        InitializeComponent();
        _model = model;
        DataContext = model;
    }

    /// <summary>
    /// Closes the dialog with OK when the settings are correct. Otherwise, the errors show in the dialog.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        // A name that the user is still typing must go into the view model first.
        FoldersGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, exitEditingMode: true);
        if (_model.Validate())
        {
            DialogResult = true;
        }
    }
}
