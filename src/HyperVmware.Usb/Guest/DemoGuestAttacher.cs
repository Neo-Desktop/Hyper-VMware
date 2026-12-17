namespace HyperVmware.Usb.Guest;

/// <summary>
/// Attaches devices in demo mode. It marks the device as attached to <see cref="DemoUsbHostService.DemoGuestAddress"/>.
/// </summary>
/// <param name="host">The demo host service.</param>
public sealed class DemoGuestAttacher(DemoUsbHostService host) : IGuestUsbAttacher
{
    /// <inheritdoc />
    public string Name => "Demo";

    /// <inheritdoc />
    public bool NeedsCredential => false;

    /// <inheritdoc />
    public bool Supports(GuestOs os, bool hostIsLocal) => true;

    /// <inheritdoc />
    public Task AttachAsync(GuestAttachRequest request, CancellationToken cancellationToken = default)
    {
        host.SimulateAttach(request.BusId, DemoUsbHostService.DemoGuestAddress);
        return Task.CompletedTask;
    }
}
