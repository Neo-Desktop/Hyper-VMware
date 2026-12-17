using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Services;

/// <summary>
/// Keeps the sharing settings of the virtual machines and makes the host objects for the shared folders.
/// </summary>
public interface ISharedFoldersService
{
    /// <summary>The reason why the host cannot share folders, or null when it can.</summary>
    string? UnsupportedReason { get; }

    /// <summary>
    /// Gets the sharing settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings.</returns>
    VmSharingSettings GetSettings(Guid vmId);

    /// <summary>
    /// Saves the sharing settings of a virtual machine. When the active folders change, the service
    /// changes the host objects first. If that fails, the old settings stay.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="settings">The new settings.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    /// <exception cref="HyperVServiceException">The settings are not valid, or the host objects cannot be made.</exception>
    Task ApplyAsync(Guid vmId, VmSharingSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives the folders and the credentials that a guest agent uses to mount the shared folders.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The grant, or <see cref="ShareGrant.None"/> when the virtual machine has no active shared folders.</returns>
    ShareGrant GetShareGrant(Guid vmId);
}
