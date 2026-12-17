using System.Net;
using HyperVmware.Usb;

namespace HyperVmware.ViewModels.Usb;

/// <summary>
/// One row of the USB device list.
/// </summary>
public sealed class UsbDeviceItemViewModel : ObservableObject
{
    private UsbDevice _device;
    private bool _isThisVm;

    /// <summary>
    /// Makes a row.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="guestAddresses">The addresses of the virtual machine of the window.</param>
    public UsbDeviceItemViewModel(UsbDevice device, IReadOnlyCollection<IPAddress> guestAddresses)
    {
        _device = device;
        _isThisVm = device.IsAttachedTo(guestAddresses);
    }

    /// <summary>The device.</summary>
    public UsbDevice Device => _device;

    /// <summary>The key of the row: the instance ID. It does not change when the bus ID changes.</summary>
    public string Key => KeyOf(_device);

    /// <summary>
    /// Gives the row key of a device: the instance ID, else the bus ID, else the description.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(UsbDevice device) =>
        device.InstanceId.Length > 0 ? device.InstanceId : device.BusId ?? device.Description;

    /// <summary>The bus ID, or a dash when the device is not plugged in.</summary>
    public string BusIdText => _device.BusId ?? "-";

    /// <summary>The device description.</summary>
    public string Description => _device.Description;

    /// <summary>The VID:PID text, or a dash.</summary>
    public string HardwareIdText => _device.HardwareId?.ToString() ?? "-";

    /// <summary>True when this virtual machine uses the device.</summary>
    public bool IsThisVm => _isThisVm;

    /// <summary>The Segoe icon glyph: a check mark for this virtual machine, a link for a shared device, else a USB plug.</summary>
    public string Glyph => _isThisVm ? "\uE73E" : _device.State switch
    {
        UsbDeviceState.Attached => "\uE7BA",
        UsbDeviceState.Shared => "\uE71B",
        _ => "\uE88E",
    };

    /// <summary>The state text, as in the "Removable Devices" menu of VMware Workstation.</summary>
    public string StateText => _isThisVm
        ? "Connected to this virtual machine"
        : _device.State switch
        {
            UsbDeviceState.Attached => $"In use by {_device.ClientAddress}",
            UsbDeviceState.Shared => _device.IsForced ? "Shared (forced), used by the host" : "Shared, used by the host",
            UsbDeviceState.Disconnected => "Shared, not plugged in",
            _ => "Used by the host",
        };

    /// <summary>True when the device can connect to this virtual machine: it is plugged in and no client uses it.</summary>
    public bool CanConnect => _device.BusId is not null && _device.ClientAddress is null;

    /// <summary>True when a client uses the device.</summary>
    public bool CanDisconnect => _device.BusId is not null && _device.ClientAddress is not null;

    /// <summary>True when the device is shared and plugged in.</summary>
    public bool CanUnshare => _device.BusId is not null && _device.IsShared;

    /// <summary>
    /// Puts new data in the row and sends change events when the data changed.
    /// </summary>
    /// <param name="device">The new device data.</param>
    /// <param name="guestAddresses">The addresses of the virtual machine of the window.</param>
    public void Update(UsbDevice device, IReadOnlyCollection<IPAddress> guestAddresses)
    {
        bool isThisVm = device.IsAttachedTo(guestAddresses);
        if (device == _device && isThisVm == _isThisVm)
        {
            return;
        }

        _device = device;
        _isThisVm = isThisVm;

        // An empty name tells WPF that all properties changed.
        OnPropertyChanged(string.Empty);
    }
}
