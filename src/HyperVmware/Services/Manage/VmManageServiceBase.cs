using HyperVmware.Manage;

namespace HyperVmware.Services.Manage;

/// <summary>
/// The base class of the rename, delete and upgrade services. It checks the arguments, gives the same error messages
/// for all hosts and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work.
/// </summary>
public abstract class VmManageServiceBase : IVmManageService
{
    /// <inheritdoc />
    public Task RenameAsync(string vmId, string newName, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        if (VmManageRules.ValidateName(newName, out string name) is { } error)
        {
            throw new HyperVServiceException(error);
        }

        return ServiceGuard.RunAsync(() => RenameCoreAsync(vm, name, cancellationToken), "rename the virtual machine");
    }

    /// <inheritdoc />
    public Task<VmDeleteResult> DeleteAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        return ServiceGuard.RunAsync(() => DeleteCoreAsync(vm, cancellationToken), "delete the virtual machine");
    }

    /// <inheritdoc />
    public Task<string> UpgradeConfigurationAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string vm = ServiceGuard.RequireGuid(vmId, "virtual machine");
        return ServiceGuard.RunAsync(() => UpgradeCoreAsync(vm, cancellationToken), "upgrade the configuration version");
    }

    /// <summary>Gives the new name to the virtual machine. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="name">The new name, checked and without spaces at the ends.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the new name.</returns>
    protected abstract Task RenameCoreAsync(string vmId, string name, CancellationToken cancellationToken);

    /// <summary>Removes the virtual machine and deletes its disks. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The deleted, kept and failed disk files.</returns>
    protected abstract Task<VmDeleteResult> DeleteCoreAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>Upgrades the configuration version of the virtual machine. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The configuration version after the upgrade.</returns>
    protected abstract Task<string> UpgradeCoreAsync(string vmId, CancellationToken cancellationToken);
}
