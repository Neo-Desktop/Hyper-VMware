using System.Windows;
using System.Windows.Controls;
using HyperVmware.Networking.Dhcp;
using HyperVmware.Services;
using HyperVmware.ViewModels.Network;

namespace HyperVmware.Views;

/// <summary>
/// The DHCP Settings dialog. It uses <see cref="DhcpSettingsViewModel"/> for its data. The switch gets the settings
/// from <see cref="Result"/> when the dialog closes with OK.
/// </summary>
public partial class DhcpSettingsDialog : Window
{
    private readonly DhcpSettingsViewModel _viewModel;

    /// <summary>
    /// Makes the dialog and starts to read the leases.
    /// </summary>
    /// <param name="viewModel">The view model.</param>
    /// <param name="service">The network service, for the leases.</param>
    /// <param name="switchId">The switch identifier. Empty for a new switch.</param>
    public DhcpSettingsDialog(DhcpSettingsViewModel viewModel, INetworkService service, string switchId)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) =>
        {
            try
            {
                await viewModel.LoadLeasesAsync(service, switchId);
            }
            catch (HyperVServiceException)
            {
                // The lease list is for information only. Leave it empty.
            }
        };
    }

    /// <summary>The settings, after the dialog closes with OK.</summary>
    public DhcpScopeSettings? Result { get; private set; }

    /// <summary>
    /// Checks the settings and closes the dialog when they are correct.
    /// </summary>
    /// <param name="sender">The OK button.</param>
    /// <param name="e">Not used.</param>
    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        CommitEdits();
        if (_viewModel.TryBuild(out DhcpScopeSettings? settings))
        {
            Result = settings;
            DialogResult = true;
        }
    }

    /// <summary>
    /// Sets all fields to the defaults.
    /// </summary>
    /// <param name="sender">The Defaults button.</param>
    /// <param name="e">Not used.</param>
    private void OnDefaultsClick(object sender, RoutedEventArgs e) => _viewModel.ResetToDefaults();

    /// <summary>
    /// Adds a reservation row and starts to edit it.
    /// </summary>
    /// <param name="sender">The Add button.</param>
    /// <param name="e">Not used.</param>
    private void OnAddReservationClick(object sender, RoutedEventArgs e) =>
        AddRow(ReservationsGrid, _viewModel.Reservations, new DhcpReservationRowViewModel());

    /// <summary>
    /// Removes the selected reservation row.
    /// </summary>
    /// <param name="sender">The Remove button.</param>
    /// <param name="e">Not used.</param>
    private void OnRemoveReservationClick(object sender, RoutedEventArgs e) =>
        RemoveRow(ReservationsGrid, _viewModel.Reservations);

    /// <summary>
    /// Adds an option row and starts to edit it.
    /// </summary>
    /// <param name="sender">The Add button.</param>
    /// <param name="e">Not used.</param>
    private void OnAddOptionClick(object sender, RoutedEventArgs e) =>
        AddRow(OptionsGrid, _viewModel.Options, new DhcpOptionRowViewModel());

    /// <summary>
    /// Removes the selected option row.
    /// </summary>
    /// <param name="sender">The Remove button.</param>
    /// <param name="e">Not used.</param>
    private void OnRemoveOptionClick(object sender, RoutedEventArgs e) =>
        RemoveRow(OptionsGrid, _viewModel.Options);

    /// <summary>
    /// Adds a row to a table, selects it and gives the focus to the table.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="grid">The table.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="row">The new row.</param>
    private static void AddRow<T>(DataGrid grid, ICollection<T> rows, T row)
    {
        rows.Add(row);
        grid.SelectedItem = row;
        grid.ScrollIntoView(row);
        grid.Focus();
    }

    /// <summary>
    /// Removes the selected row of a table.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="grid">The table.</param>
    /// <param name="rows">The rows.</param>
    private static void RemoveRow<T>(DataGrid grid, ICollection<T> rows)
    {
        if (grid.SelectedItem is T row)
        {
            rows.Remove(row);
        }
    }

    /// <summary>
    /// Ends the cell and row edits of the tables, so that the view model has the last values.
    /// </summary>
    private void CommitEdits()
    {
        foreach (DataGrid grid in new[] { ReservationsGrid, OptionsGrid })
        {
            grid.CommitEdit(DataGridEditingUnit.Cell, true);
            grid.CommitEdit(DataGridEditingUnit.Row, true);
        }
    }
}
