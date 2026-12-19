using HyperVmware.Manage;

namespace HyperVmware.Services.Manage;

/// <summary>
/// Renames, deletes and upgrades virtual machines, as VM > Rename and VM > Manage > Delete from Disk in VMware Workstation
/// and Upgrade Configuration Version in Hyper-V Manager.
/// </summary>
public interface IVmManageService
{
    /// <summary>
    /// Gives a new name to a virtual machine. The files and the folders of the virtual machine do not move.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="newName">The new name. The spaces at the start and at the end are removed.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the new name.</returns>
    /// <exception cref="HyperVServiceException">The name is not correct, or the operation failed.</exception>
    Task RenameAsync(string vmId, string newName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a virtual machine from the host with its snapshots and saved state, then deletes its virtual hard disk files.
    /// A disk that another virtual machine uses (for example the parent disk of a linked clone) is kept.
    /// The virtual machine must be off or suspended.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation before the host removes the virtual machine.</param>
    /// <returns>The deleted, kept and failed disk files.</returns>
    /// <exception cref="HyperVServiceException">The virtual machine could not be removed.</exception>
    Task<VmDeleteResult> DeleteAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Upgrades the configuration version of a virtual machine to the newest version that the host supports.
    /// The virtual machine must be off or saved. After the upgrade, hosts with an older version of Hyper-V cannot run it.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The configuration version after the upgrade, for example "12.0".</returns>
    /// <exception cref="HyperVServiceException">The upgrade failed.</exception>
    Task<string> UpgradeConfigurationAsync(string vmId, CancellationToken cancellationToken = default);
}
