using System.Globalization;
using System.Net;

namespace HyperVmware.Usb;

/// <summary>
/// The sharing state of a USB device on the computer that runs the USB/IP server.
/// </summary>
public enum UsbDeviceState
{
    /// <summary>The device is connected to the host and is not shared. Only the host can use it.</summary>
    NotShared,

    /// <summary>The device is shared (bound). A USB/IP client can attach it. Until then, the host uses it.</summary>
    Shared,

    /// <summary>A USB/IP client uses the device. The host cannot use it.</summary>
    Attached,

    /// <summary>The device is shared, but it is not plugged in now.</summary>
    Disconnected,
}

/// <summary>
/// A USB vendor and product identifier pair.
/// </summary>
/// <param name="VendorId">The USB vendor ID (VID).</param>
/// <param name="ProductId">The USB product ID (PID).</param>
public readonly record struct UsbHardwareId(ushort VendorId, ushort ProductId)
{
    /// <summary>
    /// Reads the VID and PID from a Windows device instance ID, for example <c>USB\VID_046D&amp;PID_C52B\5&amp;1A2B</c>.
    /// </summary>
    /// <param name="instanceId">The device instance ID.</param>
    /// <param name="id">The result. The default value when the method gives false.</param>
    /// <returns>True when the instance ID has a VID and a PID.</returns>
    public static bool TryParse(ReadOnlySpan<char> instanceId, out UsbHardwareId id)
    {
        id = default;
        int v = instanceId.IndexOf("VID_".AsSpan(), StringComparison.OrdinalIgnoreCase);
        int p = instanceId.IndexOf("PID_".AsSpan(), StringComparison.OrdinalIgnoreCase);
        if (v < 0 || p < 0 || v + 8 > instanceId.Length || p + 8 > instanceId.Length)
        {
            return false;
        }

        if (!ushort.TryParse(instanceId.Slice(v + 4, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort vid)
            || !ushort.TryParse(instanceId.Slice(p + 4, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort pid))
        {
            return false;
        }

        id = new UsbHardwareId(vid, pid);
        return true;
    }

    /// <summary>
    /// Gives the identifier in the usual "vvvv:pppp" form, with lowercase hexadecimal digits.
    /// </summary>
    /// <returns>The text, for example "046d:c52b".</returns>
    public override string ToString() => $"{VendorId:x4}:{ProductId:x4}";
}

/// <summary>
/// One USB device that the USB/IP server knows: a device that is plugged in, or a shared device that is not plugged in.
/// </summary>
/// <param name="BusId">The bus ID, for example "1-4". Null when the device is not plugged in.</param>
/// <param name="Description">The device description, for example "USB Input Device".</param>
/// <param name="InstanceId">The Windows device instance ID.</param>
/// <param name="IsShared">True when the device is shared (bound) for USB/IP.</param>
/// <param name="IsForced">True when the share replaces the host driver at once ("force" bind).</param>
/// <param name="ClientAddress">The address of the USB/IP client that uses the device. Null when no client uses it.</param>
public sealed record UsbDevice(
    string? BusId,
    string Description,
    string InstanceId,
    bool IsShared,
    bool IsForced,
    IPAddress? ClientAddress)
{
    /// <summary>The vendor and product IDs. Null when the instance ID does not have them.</summary>
    public UsbHardwareId? HardwareId => UsbHardwareId.TryParse(InstanceId, out UsbHardwareId id) ? id : null;

    /// <summary>The sharing state, from the other properties.</summary>
    public UsbDeviceState State => BusId is null
        ? UsbDeviceState.Disconnected
        : ClientAddress is not null
            ? UsbDeviceState.Attached
            : IsShared ? UsbDeviceState.Shared : UsbDeviceState.NotShared;

    /// <summary>
    /// Gives true when a client with one of the given addresses uses the device.
    /// </summary>
    /// <param name="addresses">The addresses of one virtual machine.</param>
    /// <returns>True when <see cref="ClientAddress"/> is in <paramref name="addresses"/>.</returns>
    public bool IsAttachedTo(IEnumerable<IPAddress> addresses)
    {
        if (ClientAddress is null)
        {
            return false;
        }

        IPAddress client = Normalize(ClientAddress);
        foreach (IPAddress address in addresses)
        {
            if (Normalize(address).Equals(client))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Changes an IPv4-mapped IPv6 address (::ffff:a.b.c.d) to the IPv4 address, so that two forms compare equal.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The IPv4 address for a mapped address, otherwise the same address.</returns>
    internal static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
