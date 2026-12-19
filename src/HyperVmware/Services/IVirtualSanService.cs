using HyperVmware.Networking.FibreChannel;

namespace HyperVmware.Services;

/// <summary>
/// Reads and changes the virtual SANs of a host and the world wide names that the host gives to virtual Fibre Channel adapters.
/// The Virtual SAN Manager uses this service.
/// </summary>
public interface IVirtualSanService
{
    /// <summary>The display name of the host that the service changes.</summary>
    string HostDisplayName { get; }

    /// <summary>
    /// Connects to the host. Call this before the other methods.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The connection failed.</exception>
    Task ConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the Fibre Channel ports of the host bus adapters (HBA) of the host.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The ports, sorted by name. Empty when the host has no Fibre Channel adapter.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<HostFcPort>> GetPortsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the virtual SANs.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The SANs, sorted by name.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<VirtualSan>> GetSansAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the virtual SANs of the host equal to a list: removes, makes and changes SANs as necessary.
    /// </summary>
    /// <param name="edited">The SANs after the edit.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The list is not correct, or an operation failed.</exception>
    Task ApplySansAsync(IReadOnlyList<VirtualSan> edited, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the WWNN and the WWPN range that the host gives to new virtual Fibre Channel adapters.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The range.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<FcAddressRange> GetAddressRangeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the WWNN and the WWPN range. Adapters that have addresses keep them.
    /// </summary>
    /// <param name="range">The new range.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The range is not correct, or the operation failed.</exception>
    Task SetAddressRangeAsync(FcAddressRange range, CancellationToken cancellationToken = default);
}

/// <summary>
/// The shared part of the virtual SAN services. It checks the input and finds the changes, then calls the host-specific operations.
/// The WMI service and the demo service implement only the host operations.
/// </summary>
public abstract class VirtualSanServiceBase : IVirtualSanService
{
    /// <inheritdoc />
    public abstract string HostDisplayName { get; }

    /// <inheritdoc />
    public abstract Task ConnectAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<HostFcPort>> GetPortsAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<VirtualSan>> GetSansAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<FcAddressRange> GetAddressRangeAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public async Task ApplySansAsync(IReadOnlyList<VirtualSan> edited, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<HostFcPort> ports = await GetPortsAsync(cancellationToken).ConfigureAwait(false);
        var trimmed = edited.Select(s => s with { Name = s.Name.Trim() }).ToList();
        IReadOnlyList<string> errors = VirtualSanValidator.Validate(trimmed, ports);
        if (errors.Count > 0)
        {
            throw new HyperVServiceException(string.Join(Environment.NewLine, errors));
        }

        IReadOnlyList<VirtualSan> original = await GetSansAsync(cancellationToken).ConfigureAwait(false);
        VirtualSanChanges changes = VirtualSanChanges.Compare(original, trimmed);

        // Removals go first, so that a port that moves to a different SAN is free when the next step needs it.
        foreach (VirtualSan san in changes.Removed)
        {
            await RemoveCoreAsync(san, cancellationToken).ConfigureAwait(false);
        }

        foreach (VirtualSan san in changes.Changed)
        {
            await ModifyCoreAsync(san, cancellationToken).ConfigureAwait(false);
        }

        foreach (VirtualSan san in changes.Added)
        {
            await CreateCoreAsync(san, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task SetAddressRangeAsync(FcAddressRange range, CancellationToken cancellationToken = default)
    {
        FcAddressRange normal = range.Normalized();
        IReadOnlyList<string> errors = normal.Validate();
        return errors.Count > 0
            ? Task.FromException(new HyperVServiceException(string.Join(Environment.NewLine, errors)))
            : SetAddressRangeCoreAsync(normal, cancellationToken);
    }

    /// <summary>
    /// Makes a virtual SAN on the host. The SAN is already checked.
    /// </summary>
    /// <param name="san">The SAN.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the SAN exists.</returns>
    protected abstract Task CreateCoreAsync(VirtualSan san, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the ports and the notes of a virtual SAN on the host. The SAN is already checked.
    /// </summary>
    /// <param name="san">The SAN with the new values.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the SAN is changed.</returns>
    protected abstract Task ModifyCoreAsync(VirtualSan san, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a virtual SAN from the host.
    /// </summary>
    /// <param name="san">The SAN.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the SAN is removed.</returns>
    protected abstract Task RemoveCoreAsync(VirtualSan san, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the address range on the host. The range is already checked and normalized.
    /// </summary>
    /// <param name="range">The range.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the range is written.</returns>
    protected abstract Task SetAddressRangeCoreAsync(FcAddressRange range, CancellationToken cancellationToken);
}
