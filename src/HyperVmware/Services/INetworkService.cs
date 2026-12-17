using HyperVmware.Networking;

namespace HyperVmware.Services;

/// <summary>
/// Reads and changes the virtual switches of a Hyper-V host. The network editor uses this service.
/// </summary>
public interface INetworkService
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
    /// Reads all the virtual switches, with their host adapter, NAT and port forwarding settings.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The switches, sorted by name.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<VirtualSwitch>> GetSwitchesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the physical network adapters that an external switch can use.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The adapters, sorted by name.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<PhysicalAdapter>> GetPhysicalAdaptersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a new switch.
    /// </summary>
    /// <param name="definition">The switch to make. Its <see cref="VirtualSwitch.Id"/> must be empty.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task CreateSwitchAsync(VirtualSwitch definition, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an existing switch. The service does only the operations for the parts that changed.
    /// </summary>
    /// <param name="original">The switch as the host has it now.</param>
    /// <param name="updated">The switch as the user wants it. It has the same <see cref="VirtualSwitch.Id"/>.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task UpdateSwitchAsync(VirtualSwitch original, VirtualSwitch updated, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a switch, and its NAT object when it has one.
    /// </summary>
    /// <param name="existing">The switch to remove.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The operation failed.</exception>
    Task RemoveSwitchAsync(VirtualSwitch existing, CancellationToken cancellationToken = default);
}
