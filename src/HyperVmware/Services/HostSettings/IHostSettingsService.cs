using HyperVmware.Models;

namespace HyperVmware.Services.HostSettings;

/// <summary>
/// Reads and changes the host settings of Hyper-V: the default folders, NUMA spanning, live migrations,
/// storage migrations and the enhanced session mode policy. The Hyper-V Settings dialog uses this service.
/// </summary>
public interface IHostSettingsService
{
    /// <summary>The display name of the host that the service changes.</summary>
    string HostDisplayName { get; }

    /// <summary>
    /// Reads the settings from the host.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<HostHyperVSettings> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the settings, then writes only the groups that changed.
    /// </summary>
    /// <param name="original">The settings that the host has now, as <see cref="GetAsync"/> gave them.</param>
    /// <param name="updated">The settings that the user wants.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The groups that changed. <see cref="HostSettingsChange.None"/> when the host already had the settings.</returns>
    /// <exception cref="HyperVServiceException">A setting is not correct, or the host did not accept a change.</exception>
    Task<HostSettingsChange> ApplyAsync(HostHyperVSettings original, HostHyperVSettings updated, CancellationToken cancellationToken = default);
}
