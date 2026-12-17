namespace HyperVmware.Usb;

/// <summary>
/// The state of the USB/IP server on this computer.
/// </summary>
/// <param name="IsInstalled">True when the USB/IP server is installed.</param>
/// <param name="Version">The server version text, or null when it is not known.</param>
/// <param name="Message">A text for the user, for example the install instructions. Null when the server is ready.</param>
public sealed record UsbHostStatus(bool IsInstalled, string? Version, string? Message)
{
    /// <summary>True when the server is installed and no problem is known.</summary>
    public bool IsReady => IsInstalled && Message is null;
}

/// <summary>
/// Shares the USB devices of this computer with USB/IP clients, for example a virtual machine.
/// </summary>
/// <remarks>
/// USB/IP has a server and a client. The server is on the computer that has the USB device. The client is in the
/// virtual machine. The client starts each connection. Thus, this service only shares the device, and the guest
/// attaches it (see <see cref="Guest.UsbGuestClient"/>).
/// </remarks>
public interface IUsbHostService
{
    /// <summary>
    /// Finds the USB/IP server and reads its version.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The status.</returns>
    Task<UsbHostStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads all the USB devices that the server knows.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The devices, sorted by bus ID. Devices that are not plugged in come last.</returns>
    /// <exception cref="UsbPassthroughException">The server is not installed or the read failed.</exception>
    Task<IReadOnlyList<UsbDevice>> GetDevicesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Shares a device, so that a USB/IP client can attach it. This needs administrator permission.
    /// </summary>
    /// <param name="busId">The bus ID, for example "1-4".</param>
    /// <param name="force">True to replace the host driver at once. Use it for a device that the host does not release.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="UsbPassthroughException">The operation failed.</exception>
    Task ShareAsync(string busId, bool force, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops the share of a device. The host gets the device again. This needs administrator permission.
    /// </summary>
    /// <param name="busId">The bus ID, for example "1-4".</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="UsbPassthroughException">The operation failed.</exception>
    Task UnshareAsync(string busId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Disconnects the client that uses a device. The device stays shared, and the host gets it again.
    /// This needs administrator permission.
    /// </summary>
    /// <param name="busId">The bus ID, for example "1-4".</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <exception cref="UsbPassthroughException">The operation failed.</exception>
    Task DetachAsync(string busId, CancellationToken cancellationToken = default);
}
