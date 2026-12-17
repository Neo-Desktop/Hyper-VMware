using System.Net;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Usb;

/// <summary>
/// The data for one "connect a USB device to a virtual machine" operation.
/// </summary>
/// <param name="VmId">The virtual machine GUID.</param>
/// <param name="BusId">The bus ID of the device on this computer.</param>
/// <param name="Server">The address of this computer, as the guest sees it.</param>
/// <param name="Os">The guest operating system family.</param>
/// <param name="HostIsLocal">True when the Hyper-V host is this computer.</param>
/// <param name="Force">True to replace the host driver at once.</param>
/// <param name="Credential">The guest account for an automatic attach, or null to give the command to the user.</param>
public sealed record UsbConnectRequest(
    string VmId,
    string BusId,
    IPAddress Server,
    GuestOs Os,
    bool HostIsLocal,
    bool Force,
    GuestCredential? Credential);

/// <summary>
/// The result of a connect operation.
/// </summary>
/// <param name="IsAttached">True when the guest attached the device. False when the user must run <see cref="GuestCommand"/> in the guest.</param>
/// <param name="GuestCommand">The attach command for the guest. The user can run it again after a guest restart.</param>
/// <param name="Message">A text for the user.</param>
public sealed record UsbConnectResult(bool IsAttached, string GuestCommand, string Message);

/// <summary>
/// Connects USB devices of this computer to virtual machines, as "Connect (Disconnect from Host)" in VMware Workstation.
/// </summary>
/// <remarks>
/// A connect has three steps:
/// <list type="number">
/// <item>Share the device with the USB/IP server, if it is not shared.</item>
/// <item>Run the attach command in the guest, when an attacher supports the guest and the user gave an account.
/// Otherwise, give the command to the user.</item>
/// <item>Read the device state until the server shows a client, or until the time limit.</item>
/// </list>
/// </remarks>
public sealed class UsbPassthroughController
{
    private readonly IUsbHostService _host;
    private readonly IGuestUsbAttacher? _attacher;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    /// <summary>
    /// Makes the controller.
    /// </summary>
    /// <param name="host">The USB/IP server of this computer.</param>
    /// <param name="attacher">Runs the attach command in guests. Null when no automatic attach is available.</param>
    /// <param name="delay">Waits between state reads. Null to use <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
    public UsbPassthroughController(IUsbHostService host, IGuestUsbAttacher? attacher, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _host = host;
        _attacher = attacher;
        _delay = delay ?? Task.Delay;
    }

    /// <summary>The time between two state reads after an attach.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The number of state reads after an attach before the controller stops.</summary>
    public int PollCount { get; init; } = 10;

    /// <summary>The USB/IP server of this computer.</summary>
    public IUsbHostService Host => _host;

    /// <summary>
    /// Gives the attacher that can work for a guest.
    /// </summary>
    /// <param name="os">The guest operating system family.</param>
    /// <param name="hostIsLocal">True when the Hyper-V host is this computer.</param>
    /// <returns>The attacher, or null when the user must type the command in the guest.</returns>
    public IGuestUsbAttacher? AttacherFor(GuestOs os, bool hostIsLocal) =>
        _attacher is not null && _attacher.Supports(os, hostIsLocal) ? _attacher : null;

    /// <summary>
    /// Connects a device to a virtual machine.
    /// </summary>
    /// <param name="request">The connect data.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result.</returns>
    /// <exception cref="UsbPassthroughException">A step failed. The device can stay shared.</exception>
    public async Task<UsbConnectResult> ConnectAsync(UsbConnectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        UsbBusId.Validate(request.BusId);
        UsbGuestClient client = UsbGuestClient.For(request.Os);
        string command = client.BuildAttachCommand(request.Server, request.BusId);

        UsbDevice device = await FindAsync(request.BusId, cancellationToken).ConfigureAwait(false);
        if (device.ClientAddress is not null)
        {
            throw new UsbPassthroughException(
                $"\"{device.Description}\" is in use by the client {device.ClientAddress}. Disconnect it first.");
        }

        if (!device.IsShared || (request.Force && !device.IsForced))
        {
            await _host.ShareAsync(request.BusId, request.Force, cancellationToken).ConfigureAwait(false);
        }

        IGuestUsbAttacher? attacher = AttacherFor(request.Os, request.HostIsLocal);
        if (attacher is null || (attacher.NeedsCredential && request.Credential is null))
        {
            return new UsbConnectResult(false, command,
                $"\"{device.Description}\" is shared. To use it in the guest, run this command in the guest: {command}");
        }

        var attach = new GuestAttachRequest(request.VmId, request.Server, request.BusId, request.Credential);
        await attacher.AttachAsync(attach, cancellationToken).ConfigureAwait(false);

        for (int i = 0; i < PollCount; i++)
        {
            UsbDevice now = await FindAsync(request.BusId, cancellationToken).ConfigureAwait(false);
            if (now.ClientAddress is not null)
            {
                return new UsbConnectResult(true, command, $"\"{device.Description}\" is connected to the virtual machine.");
            }

            await _delay(PollInterval, cancellationToken).ConfigureAwait(false);
        }

        return new UsbConnectResult(false, command,
            $"The guest ran the attach command, but the server shows no client yet. Make sure that the guest can reach {request.Server} on TCP port 3240.");
    }

    /// <summary>
    /// Disconnects a device from its client. The host gets the device again. The device stays shared.
    /// </summary>
    /// <param name="busId">The bus ID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes at the end of the operation.</returns>
    public Task DisconnectAsync(string busId, CancellationToken cancellationToken = default) => _host.DetachAsync(busId, cancellationToken);

    /// <summary>
    /// Reads one device.
    /// </summary>
    /// <param name="busId">The bus ID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The device.</returns>
    /// <exception cref="UsbPassthroughException">The device is not plugged in.</exception>
    private async Task<UsbDevice> FindAsync(string busId, CancellationToken cancellationToken)
    {
        IReadOnlyList<UsbDevice> devices = await _host.GetDevicesAsync(cancellationToken).ConfigureAwait(false);
        foreach (UsbDevice device in devices)
        {
            if (device.BusId == busId)
            {
                return device;
            }
        }

        throw new UsbPassthroughException($"There is no USB device {busId} on this computer. Plug it in, then try again.");
    }
}
