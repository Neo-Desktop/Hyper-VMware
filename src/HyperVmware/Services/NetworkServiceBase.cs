using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.Services;

/// <summary>
/// The shared part of the network services. It does the checks that apply to all hosts and then
/// calls the host-specific operation. Subclasses give the read operations and the core write operations.
/// </summary>
/// <remarks>
/// The DHCP settings are not part of Hyper-V. The base class keeps them in the <see cref="IDhcpConfigStore"/> of the
/// host: it adds them to the switches that it reads, and writes them after a switch operation. Thus the WMI service
/// and the demo service share all the DHCP code.
/// </remarks>
public abstract class NetworkServiceBase : INetworkService
{
    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="dhcpStore">The DHCP configuration of the host, or null when the host cannot run the DHCP service.</param>
    /// <param name="dhcpUnavailableReason">The reason to show when <paramref name="dhcpStore"/> is null.</param>
    protected NetworkServiceBase(IDhcpConfigStore? dhcpStore, string? dhcpUnavailableReason = null)
    {
        DhcpStore = dhcpStore;
        DhcpUnavailableReason = dhcpStore?.UnavailableReason
            ?? (dhcpStore is null ? dhcpUnavailableReason ?? "The DHCP service is not available for this host." : null);
    }

    /// <inheritdoc />
    public abstract string HostDisplayName { get; }

    /// <summary>The DHCP configuration of the host, or null.</summary>
    protected IDhcpConfigStore? DhcpStore { get; }

    /// <summary>Null when the DHCP service can run; otherwise the reason.</summary>
    protected string? DhcpUnavailableReason { get; }

    /// <inheritdoc />
    public abstract Task ConnectAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public async Task<IReadOnlyList<VirtualSwitch>> GetSwitchesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<VirtualSwitch> switches = await ReadSwitchesCoreAsync(cancellationToken).ConfigureAwait(false);
        if (DhcpStore is null || DhcpUnavailableReason is not null)
        {
            return switches;
        }

        DhcpServiceConfig config = await DhcpStore.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (config.Scopes.Count == 0)
        {
            return switches;
        }

        var result = new List<VirtualSwitch>(switches.Count);
        foreach (VirtualSwitch item in switches)
        {
            DhcpScopeConfig? scope = config.Scopes.FirstOrDefault(s => string.Equals(s.SwitchId, item.Id, StringComparison.OrdinalIgnoreCase));
            result.Add(scope is null || !item.SupportsDhcp ? item : item with { Dhcp = scope.Settings });
        }

        return result;
    }

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<PhysicalAdapter>> GetPhysicalAdaptersAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<NetworkCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<MacAddressRange> GetMacAddressRangeAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public Task SetMacAddressRangeAsync(MacAddressRange range, CancellationToken cancellationToken = default)
    {
        MacAddressRange normal = MacAddressRange.FromText(range.Minimum, range.Maximum);
        IReadOnlyList<string> errors = normal.Validate();
        if (errors.Count > 0)
        {
            throw new HyperVServiceException(string.Join(Environment.NewLine, errors));
        }

        return SetMacAddressRangeCoreAsync(normal, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DhcpLease>> GetDhcpLeasesAsync(string switchId, CancellationToken cancellationToken = default) =>
        DhcpStore is null || DhcpUnavailableReason is not null
            ? Task.FromResult<IReadOnlyList<DhcpLease>>(Array.Empty<DhcpLease>())
            : DhcpStore.ReadLeasesAsync(switchId, cancellationToken);

    /// <inheritdoc />
    public async Task CreateSwitchAsync(VirtualSwitch definition, CancellationToken cancellationToken = default)
    {
        if (!definition.IsNew)
        {
            throw new HyperVServiceException($"Switch \"{definition.Name}\" exists already.");
        }

        ThrowIfInvalid(definition);
        string id = await CreateCoreAsync(definition, cancellationToken).ConfigureAwait(false);
        if (definition.Dhcp is not null)
        {
            await WriteDhcpAsync(id, definition, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task UpdateSwitchAsync(VirtualSwitch original, VirtualSwitch updated, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(original.Id, updated.Id, StringComparison.OrdinalIgnoreCase))
        {
            throw new HyperVServiceException("The original and the updated switch must have the same identifier.");
        }

        SwitchChanges changes = SwitchDiff.Compare(original, updated);
        if (changes == SwitchChanges.None)
        {
            return;
        }

        ThrowIfReadOnly(original);
        if (changes.HasFlag(SwitchChanges.CreationOnly))
        {
            throw new HyperVServiceException(
                $"Switch \"{original.Name}\": SR-IOV, the bandwidth mode and Switch Embedded Teaming can be set only when you make the switch.");
        }

        ThrowIfInvalid(updated);
        SwitchChanges hostChanges = changes & ~SwitchChanges.Dhcp;
        if (hostChanges != SwitchChanges.None)
        {
            await UpdateCoreAsync(original, updated, hostChanges, cancellationToken).ConfigureAwait(false);
        }

        if (changes.HasFlag(SwitchChanges.Dhcp))
        {
            await WriteDhcpAsync(updated.Id, updated, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task RemoveSwitchAsync(VirtualSwitch existing, CancellationToken cancellationToken = default)
    {
        ThrowIfReadOnly(existing);
        await RemoveCoreAsync(existing, cancellationToken).ConfigureAwait(false);
        if (existing.Dhcp is not null)
        {
            await WriteDhcpAsync(existing.Id, null, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads the switches from the host, without the DHCP settings.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The switches, sorted by name.</returns>
    protected abstract Task<IReadOnlyList<VirtualSwitch>> ReadSwitchesCoreAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Makes a switch on the host. The definition is correct when this method is called.
    /// </summary>
    /// <param name="definition">The switch to make.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The identifier of the new switch.</returns>
    protected abstract Task<string> CreateCoreAsync(VirtualSwitch definition, CancellationToken cancellationToken);

    /// <summary>
    /// Changes a switch on the host. The updated configuration is correct and has one or more changes.
    /// The DHCP settings are not part of <paramref name="changes"/>: the base class writes them.
    /// </summary>
    /// <param name="original">The switch as the host has it now.</param>
    /// <param name="updated">The switch as the user wants it.</param>
    /// <param name="changes">The parts that changed.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the changes are done.</returns>
    protected abstract Task UpdateCoreAsync(
        VirtualSwitch original, VirtualSwitch updated, SwitchChanges changes, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a switch from the host. The switch is not the Default Switch.
    /// </summary>
    /// <param name="existing">The switch to remove.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the switch is gone.</returns>
    protected abstract Task RemoveCoreAsync(VirtualSwitch existing, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the MAC address range to the host. The range is correct when this method is called.
    /// </summary>
    /// <param name="range">The range, with normalized addresses.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the range.</returns>
    protected abstract Task SetMacAddressRangeCoreAsync(MacAddressRange range, CancellationToken cancellationToken);

    /// <summary>
    /// Sets or removes the DHCP configuration of one switch.
    /// </summary>
    /// <param name="switchId">The switch identifier.</param>
    /// <param name="definition">The switch with its DHCP settings, or null to remove the DHCP configuration.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the DHCP service uses the configuration.</returns>
    private async Task WriteDhcpAsync(string switchId, VirtualSwitch? definition, CancellationToken cancellationToken)
    {
        bool wanted = definition is { Dhcp: not null, Subnet: not null, SupportsDhcp: true };
        if (DhcpStore is null || DhcpUnavailableReason is not null)
        {
            if (wanted)
            {
                throw new HyperVServiceException(DhcpUnavailableReason ?? "The DHCP service is not available for this host.");
            }

            return;
        }

        DhcpServiceConfig config = await DhcpStore.ReadAsync(cancellationToken).ConfigureAwait(false);
        DhcpScopeConfig? scope = wanted
            ? new DhcpScopeConfig(switchId, definition!.Name, definition.Subnet!.Value, definition.Dhcp!)
            : null;
        await DhcpStore.WriteAsync(config.WithScope(switchId, scope), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Stops an operation on the Windows Default Switch. Windows manages that switch.
    /// </summary>
    /// <param name="target">The switch.</param>
    /// <exception cref="HyperVServiceException">The switch is the Default Switch.</exception>
    private static void ThrowIfReadOnly(VirtualSwitch target)
    {
        if (target.IsDefaultSwitch)
        {
            throw new HyperVServiceException("Windows manages the Default Switch. You cannot change or remove it.");
        }
    }

    /// <summary>
    /// Stops an operation when the switch configuration has problems.
    /// Conflicts with other switches are not checked here. The editor checks them.
    /// </summary>
    /// <param name="definition">The switch.</param>
    /// <exception cref="HyperVServiceException">The configuration has one or more problems.</exception>
    private static void ThrowIfInvalid(VirtualSwitch definition)
    {
        IReadOnlyList<string> errors = SwitchValidator.Validate(definition, Array.Empty<VirtualSwitch>());
        if (errors.Count > 0)
        {
            throw new HyperVServiceException(string.Join(Environment.NewLine, errors));
        }
    }
}
