using System.Net;

namespace HyperVmware.Usb;

/// <summary>
/// A USB host service with sample devices in memory. Demo mode uses it, so that the USB window works without usbipd-win.
/// </summary>
public sealed class DemoUsbHostService : UsbHostServiceBase
{
    private readonly object _lock = new();
    private readonly List<UsbDevice> _devices =
    [
        new("1-2", "USB Input Device", @"USB\VID_046D&PID_C52B\5&2D3A1F0&0&2", false, false, null),
        new("1-5", "Integrated Webcam", @"USB\VID_0BDA&PID_5689\200901010001", false, false, null),
        new("2-1", "SanDisk Ultra USB 3.0", @"USB\VID_0781&PID_5591\4C530001230517109284", true, false, null),
        new("2-3", "YubiKey OTP+FIDO+CCID", @"USB\VID_1050&PID_0407\6&1B4F5E2&0&3", true, false, IPAddress.Parse("172.20.48.12")),
        new(null, "Arduino Uno (COM5)", @"USB\VID_2341&PID_0043\85736323838351F0B0B1", true, false, null),
    ];

    /// <summary>
    /// The address that the demo uses as the client address of an attach. The demo virtual machines use it.
    /// </summary>
    public static IPAddress DemoGuestAddress { get; } = IPAddress.Parse("172.20.48.10");

    /// <inheritdoc />
    public override Task<UsbHostStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new UsbHostStatus(true, "5.3.0 (demo)", null));

    /// <summary>
    /// Marks a shared device as attached by a client, as the guest does in a real attach.
    /// </summary>
    /// <param name="busId">The bus ID.</param>
    /// <param name="client">The client address.</param>
    public void SimulateAttach(string busId, IPAddress client) =>
        Change(busId, d => d.IsShared ? d with { ClientAddress = client } : throw new UsbPassthroughException($"The device {busId} is not shared."));

    /// <inheritdoc />
    protected override Task<IReadOnlyList<UsbDevice>> ReadDevicesAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<UsbDevice>>(_devices.ToArray());
        }
    }

    /// <inheritdoc />
    protected override Task ShareCoreAsync(string busId, bool force, CancellationToken cancellationToken)
    {
        Change(busId, d => d with { IsShared = true, IsForced = force });
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task UnshareCoreAsync(string busId, CancellationToken cancellationToken)
    {
        Change(busId, d => d with { IsShared = false, IsForced = false, ClientAddress = null });
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task DetachCoreAsync(string busId, CancellationToken cancellationToken)
    {
        Change(busId, d => d with { ClientAddress = null });
        return Task.CompletedTask;
    }

    /// <summary>
    /// Replaces one device in the list.
    /// </summary>
    /// <param name="busId">The bus ID of the device.</param>
    /// <param name="change">Makes the new device from the old device.</param>
    /// <exception cref="UsbPassthroughException">No device has the bus ID.</exception>
    private void Change(string busId, Func<UsbDevice, UsbDevice> change)
    {
        lock (_lock)
        {
            int index = _devices.FindIndex(d => d.BusId == busId);
            if (index < 0)
            {
                throw new UsbPassthroughException($"There is no USB device {busId}.");
            }

            _devices[index] = change(_devices[index]);
        }
    }
}
