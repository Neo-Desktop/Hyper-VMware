namespace HyperVmware.Services;

/// <summary>
/// Puts the Hyper-VMware Guest Additions CD into the DVD drive of a virtual machine.
/// </summary>
public interface IGuestAdditionsService
{
    /// <summary>
    /// Reads the path of the ISO image in the DVD drive of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The host path of the image, or null when the virtual machine has no disc in a DVD drive.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<string?> GetInsertedMediaAsync(string vmId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the Guest Additions image, copies it to the host when necessary and puts it into the DVD drive.
    /// When the virtual machine has no DVD drive, the method adds one.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The host path of the image and if a DVD drive was added.</returns>
    /// <exception cref="HyperVServiceException">The operation failed. The message tells the cause.</exception>
    Task<GuestAdditionsResult> InsertAsync(string vmId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The result of <see cref="IGuestAdditionsService.InsertAsync"/>.
/// </summary>
/// <param name="HostIsoPath">The path of the Guest Additions image on the Hyper-V host.</param>
/// <param name="DriveAdded">True when the service added a DVD drive to the virtual machine.</param>
public sealed record GuestAdditionsResult(string HostIsoPath, bool DriveAdded);
