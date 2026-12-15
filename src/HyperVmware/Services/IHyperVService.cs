using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Reads virtual machine data from a hypervisor host.
/// </summary>
public interface IHyperVService
{
    /// <summary>The display name of the host that the service reads.</summary>
    string HostDisplayName { get; }

    /// <summary>
    /// Connects to the host. Call this before <see cref="GetVirtualMachinesAsync"/>.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="HyperVServiceException">The connection failed.</exception>
    Task ConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads all the virtual machines on the host.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The virtual machines, sorted by name.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<IReadOnlyList<VirtualMachine>> GetVirtualMachinesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// An error that a <see cref="IHyperVService"/> gives when it cannot do an operation.
/// </summary>
public sealed class HyperVServiceException : Exception
{
    /// <summary>
    /// Makes a new exception with a message and an optional cause.
    /// </summary>
    /// <param name="message">The text that tells the user what failed.</param>
    /// <param name="inner">The exception that caused this error, if known.</param>
    public HyperVServiceException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
