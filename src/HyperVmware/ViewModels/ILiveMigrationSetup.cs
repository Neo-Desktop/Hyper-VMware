namespace HyperVmware.ViewModels;

/// <summary>
/// Reads the live migration setting of a connected host, and lets the user turn it on. The Migrate dialog uses it.
/// The main window gives the implementation, because turning live migration on opens the Hyper-V Settings dialog.
/// </summary>
public interface ILiveMigrationSetup
{
    /// <summary>
    /// Reads if a host sends and receives live migrations.
    /// </summary>
    /// <param name="host">The display name of a connected host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>True when live migration is on.</returns>
    /// <exception cref="Services.HyperVServiceException">The setting cannot be read.</exception>
    Task<bool> IsEnabledAsync(string host, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the Hyper-V Settings dialog of a host on the Live Migrations page, with live migration turned on.
    /// The host changes only when the user clicks OK or Apply.
    /// </summary>
    /// <param name="host">The display name of a connected host.</param>
    /// <returns>True when the host has live migration on after the dialog closes.</returns>
    Task<bool> TurnOnAsync(string host);
}
