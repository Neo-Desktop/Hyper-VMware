namespace HyperVmware.Cli.Guest;

/// <summary>
/// Reads data about a running guest from the host. It does not sign in to the guest.
/// </summary>
public interface IGuestInfoService
{
    /// <summary>
    /// Reads the IP addresses that the guest reports.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The address texts of all adapters. Empty when the guest does not report them.</returns>
    /// <exception cref="Services.HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<string>> GetAddressesAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the current display size of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The width and the height in pixels, or null when the host does not give them.</returns>
    /// <exception cref="Services.HyperVServiceException">The read failed.</exception>
    Task<(int Width, int Height)?> GetDisplaySizeAsync(string vmId, CancellationToken cancellationToken = default);
}
