using HyperVmware.Models;
using HyperVmware.Models.Settings;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Reads and changes the hardware settings and the options of one virtual machine.
/// </summary>
public interface IVmSettingsService
{
    /// <summary>
    /// Reads all the settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VmHardwareSettings> GetSettingsAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads all the settings that a checkpoint keeps. The settings are read-only: <see cref="ApplyAsync"/> does not change a checkpoint.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshot">The checkpoint. Its <see cref="VmSnapshotInfo.Id"/> is the InstanceID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings, with <see cref="VmHardwareSettings.SnapshotName"/>.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<VmHardwareSettings> GetSnapshotSettingsAsync(string vmId, VmSnapshotInfo snapshot, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the changes between two copies of the settings to the host.
    /// The service does the steps in a fixed order. When a step fails, the service stops.
    /// The steps before the failed step stay applied.
    /// </summary>
    /// <param name="original">The settings that <see cref="GetSettingsAsync"/> gave.</param>
    /// <param name="edited">The settings that the user edited.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when all the changes are applied.</returns>
    /// <exception cref="HyperVServiceException">A change failed.</exception>
    Task ApplyAsync(VmHardwareSettings original, VmHardwareSettings edited, CancellationToken cancellationToken = default);
}
