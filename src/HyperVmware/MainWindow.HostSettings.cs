using System.Windows;
using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.HostSettings;
using HyperVmware.Views;
using HyperVmware.Views.Settings;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="MainWindow"/> that opens the Hyper-V Settings dialog of a host: from the Edit menu, from the
/// context menu of a host node, and from the Migrate dialog when live migration is off.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Opens the Hyper-V Settings dialog for the host of a host node, or for the current host.
    /// </summary>
    /// <param name="sender">The menu item.</param>
    /// <param name="e">Not used.</param>
    private void OnHostSettingsClick(object sender, RoutedEventArgs e)
    {
        HostViewModel? host = HostOf(sender) ?? _viewModel.CurrentHost;
        if (host is not { IsConnected: true })
        {
            MessageBox.Show(this, "Connect to the host first.", "Hyper-V Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ShowHostSettings(host.Connection, HostSettingsPageKind.VirtualHardDisks, turnOnLiveMigration: false);
    }

    /// <summary>
    /// Opens the Hyper-V Settings dialog of a host and waits until it closes.
    /// </summary>
    /// <param name="connection">The host.</param>
    /// <param name="startPage">The page to show first.</param>
    /// <param name="turnOnLiveMigration">True to show live migration on, so that the user only clicks OK.</param>
    /// <returns>The settings that the host has after the dialog closes, or null when they did not load.</returns>
    private HostHyperVSettings? ShowHostSettings(HostConnection connection, HostSettingsPageKind startPage, bool turnOnLiveMigration)
    {
        var viewModel = new HostSettingsDialogViewModel(
            App.CreateHostSettingsService(connection), startPage, turnOnLiveMigration);

        // The Migrate dialog can be open. The new dialog must show above it, so its owner is the active window.
        Window owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? this;
        new HostSettingsDialog(viewModel) { Owner = owner }.ForHost(connection).ShowDialog();
        return viewModel.Current;
    }

    /// <summary>
    /// Reads the live migration setting of the connected hosts for the Migrate dialog, and opens Hyper-V Settings to turn it on.
    /// </summary>
    private sealed class LiveMigrationSetup : ILiveMigrationSetup
    {
        private readonly MainWindow _window;

        /// <summary>
        /// Makes the setup for the hosts of the main window.
        /// </summary>
        /// <param name="window">The main window. Its view model has the connected hosts.</param>
        public LiveMigrationSetup(MainWindow window)
        {
            _window = window;
        }

        /// <inheritdoc />
        public async Task<bool> IsEnabledAsync(string host, CancellationToken cancellationToken = default)
        {
            HostConnection connection = Find(host);
            HostHyperVSettings settings = await App.CreateHostSettingsService(connection).GetAsync(cancellationToken);
            return settings.LiveMigration.Enabled;
        }

        /// <inheritdoc />
        public Task<bool> TurnOnAsync(string host)
        {
            HostHyperVSettings? settings = _window.ShowHostSettings(Find(host), HostSettingsPageKind.LiveMigrations, turnOnLiveMigration: true);
            return Task.FromResult(settings?.LiveMigration.Enabled == true);
        }

        /// <summary>
        /// Finds the connection of a connected host by its display name.
        /// </summary>
        /// <param name="host">The display name.</param>
        /// <returns>The connection.</returns>
        /// <exception cref="HyperVServiceException">The host is not connected.</exception>
        private HostConnection Find(string host) =>
            _window._viewModel.Hosts.FirstOrDefault(h => h.IsConnected && h.Connection.DisplayName.Equals(host, StringComparison.OrdinalIgnoreCase))?.Connection
            ?? throw new HyperVServiceException($"The host {host} is not connected.");
    }
}
