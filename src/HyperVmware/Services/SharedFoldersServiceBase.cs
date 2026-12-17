using System.IO;
using HyperVmware.Sharing;
using HyperVmware.Sharing.Protocol;

namespace HyperVmware.Services;

/// <summary>
/// The shared part of the shared folders services: the settings store, the validation, the decision
/// to change the host objects, and the grant for the guest. Subclasses make the host objects.
/// </summary>
public abstract class SharedFoldersServiceBase : ISharedFoldersService
{
    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="store">The settings store of the host.</param>
    protected SharedFoldersServiceBase(SharingSettingsStore store)
    {
        Store = store;
    }

    /// <summary>The settings store of the host.</summary>
    public SharingSettingsStore Store { get; }

    /// <inheritdoc />
    public virtual string? UnsupportedReason => null;

    /// <summary>The computer name of the host. The guest signs in as HostComputerName\account.</summary>
    protected abstract string HostComputerName { get; }

    /// <inheritdoc />
    public VmSharingSettings GetSettings(Guid vmId) => Store.Get(vmId);

    /// <inheritdoc />
    public async Task ApplyAsync(Guid vmId, VmSharingSettings settings, CancellationToken cancellationToken = default)
    {
        if (UnsupportedReason is { } reason && settings.ActiveFolders.Any())
        {
            throw new HyperVServiceException(reason);
        }

        IReadOnlyList<string> problems = SharingRules.Validate(settings.Folders);
        if (problems.Count > 0)
        {
            throw new HyperVServiceException(string.Join(Environment.NewLine, problems));
        }

        var active = settings.ActiveFolders.ToList();
        if (!IsProvisioned(vmId, active))
        {
            await ProvisionAsync(vmId, active, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            Store.Set(vmId, settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HyperVServiceException($"Cannot save the sharing settings to {Store.FilePath}: {ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public ShareGrant GetShareGrant(Guid vmId)
    {
        var active = Store.Get(vmId).ActiveFolders.ToList();
        if (active.Count == 0 || !IsProvisioned(vmId, active) || GetPassword(vmId) is not { } password)
        {
            return ShareGrant.None;
        }

        var shares = active
            .Select(f => new GrantedShare(f.Name, ShareNaming.ShareName(vmId, f.Name), f.ReadOnly))
            .ToList();
        return new ShareGrant(HostComputerName, ShareNaming.AccountName(vmId), password, GetHostAddresses(), shares);
    }

    /// <summary>
    /// Gives true when the host objects match a list of active folders.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="active">The active folders.</param>
    /// <returns>True when nothing must change on the host.</returns>
    protected abstract bool IsProvisioned(Guid vmId, IReadOnlyList<SharedFolder> active);

    /// <summary>
    /// Makes the host objects match a list of active folders: the account, the SMB shares and the folder permissions.
    /// An empty list removes all objects of the virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="active">The active folders.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host objects are correct.</returns>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    protected abstract Task ProvisionAsync(Guid vmId, IReadOnlyList<SharedFolder> active, CancellationToken cancellationToken);

    /// <summary>
    /// Gives the password of the account of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The password, or null when the virtual machine has no account.</returns>
    protected abstract string? GetPassword(Guid vmId);

    /// <summary>
    /// Gives the addresses that a guest can use to reach the host, best first.
    /// </summary>
    /// <returns>The addresses.</returns>
    protected abstract IReadOnlyList<string> GetHostAddresses();
}
