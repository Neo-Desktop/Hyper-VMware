using System.Windows;
using System.Windows.Controls;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.Views.Settings;

/// <summary>
/// The "Virtual Machine Settings" dialog. It reads the settings when it opens.
/// OK applies the changes and closes the dialog. Apply applies the changes and keeps the dialog open.
/// </summary>
public partial class VmSettingsDialog : Window
{
    private readonly VmSettingsDialogViewModel _viewModel;

    /// <summary>
    /// Makes the dialog.
    /// </summary>
    /// <param name="viewModel">The view model of the dialog.</param>
    public VmSettingsDialog(VmSettingsDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        // The two lists use copies of the same columns. The Options list shows settings, not devices.
        if (OptionsList.View is GridView options)
        {
            options.Columns[0].Header = "Setting";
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

    /// <summary>
    /// Opens the menu of device types under the "Add..." button.
    /// </summary>
    /// <param name="sender">The "Add..." button.</param>
    /// <param name="e">Not used.</param>
    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        // A context menu is not in the visual tree, so it does not get the data context by itself.
        AddMenu.DataContext = _viewModel;
        AddMenu.PlacementTarget = AddButton;
        AddMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        AddMenu.IsOpen = true;
    }

    /// <summary>
    /// Shows the page of the item that the user selects in the Hardware list or the Options list.
    /// </summary>
    /// <param name="sender">The list.</param>
    /// <param name="e">Not used.</param>
    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource == sender && sender is ListView { SelectedItem: SettingsPageViewModel page } && _viewModel.Editor is { } editor)
        {
            editor.SelectedPage = page;
        }
    }

    /// <summary>
    /// Shows the selected page of the tab that the user selects. When the tab has no selection, the first item is selected.
    /// </summary>
    /// <param name="sender">The tab control.</param>
    /// <param name="e">The selection data. Events from child lists are ignored.</param>
    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != Tabs || _viewModel.Editor is not { } editor)
        {
            return;
        }

        ListView list = Tabs.SelectedIndex == 0 ? HardwareList : OptionsList;
        if (list.SelectedItem is SettingsPageViewModel page)
        {
            editor.SelectedPage = page;
        }
        else if (list.Items.Count > 0)
        {
            list.SelectedIndex = 0;
        }
    }
}
