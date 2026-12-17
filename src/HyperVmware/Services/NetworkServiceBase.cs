using HyperVmware.Networking;

namespace HyperVmware.Services;

/// <summary>
/// The shared part of the network services. It does the checks that apply to all hosts and then
/// calls the host-specific operation. Subclasses give the read operations and the core write operations.
/// </summary>
public abstract class NetworkServiceBase : INetworkService
{
    /// <inheritdoc />
    public abstract string HostDisplayName { get; }

    /// <inheritdoc />
    public abstract Task ConnectAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<VirtualSwitch>> GetSwitchesAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<PhysicalAdapter>> GetPhysicalAdaptersAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public Task CreateSwitchAsync(VirtualSwitch definition, CancellationToken cancellationToken = default)
    {
        if (!definition.IsNew)
        {
            throw new HyperVServiceException($"Switch \"{definition.Name}\" exists already.");
        }

        ThrowIfInvalid(definition);
        return CreateCoreAsync(definition, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateSwitchAsync(VirtualSwitch original, VirtualSwitch updated, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(original.Id, updated.Id, StringComparison.OrdinalIgnoreCase))
        {
            throw new HyperVServiceException("The original and the updated switch must have the same identifier.");
        }

        SwitchChanges changes = SwitchDiff.Compare(original, updated);
        if (changes == SwitchChanges.None)
        {
            return Task.CompletedTask;
        }

        ThrowIfReadOnly(original);
        if (changes.HasFlag(SwitchChanges.CreationOnly))
        {
            throw new HyperVServiceException(
                $"Switch \"{original.Name}\": SR-IOV and the bandwidth mode can be set only when you make the switch.");
        }

        ThrowIfInvalid(updated);
        return UpdateCoreAsync(original, updated, changes, cancellationToken);
    }

    /// <inheritdoc />
    public Task RemoveSwitchAsync(VirtualSwitch existing, CancellationToken cancellationToken = default)
    {
        ThrowIfReadOnly(existing);
        return RemoveCoreAsync(existing, cancellationToken);
    }

    /// <summary>
    /// Makes a switch on the host. The definition is correct when this method is called.
    /// </summary>
    /// <param name="definition">The switch to make.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the switch exists.</returns>
    protected abstract Task CreateCoreAsync(VirtualSwitch definition, CancellationToken cancellationToken);

    /// <summary>
    /// Changes a switch on the host. The updated configuration is correct and has one or more changes.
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
