using System.Net;
using System.Security.Principal;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Usb;

/// <summary>
/// The USB passthrough services of the application. <see cref="App"/> makes one instance at startup.
/// </summary>
/// <param name="Controller">Connects and disconnects devices.</param>
/// <param name="GuestAddresses">Reads guest IP addresses.</param>
/// <param name="ReadHostAddresses">Reads the IP addresses of this computer.</param>
public sealed record UsbContext(
    UsbPassthroughController Controller,
    IGuestAddressSource GuestAddresses,
    Func<IReadOnlyList<HostInterfaceAddress>> ReadHostAddresses)
{
    /// <summary>
    /// Makes the services for real use: usbipd-win on this computer and PowerShell Direct for Windows guests.
    /// </summary>
    /// <returns>The services.</returns>
    public static UsbContext CreateDefault()
    {
        var runner = new ProcessRunner();
        var host = new UsbipdHostService(runner, IsElevated());
        var controller = new UsbPassthroughController(host, new PowerShellDirectAttacher(runner));
        return new UsbContext(controller, new WmiGuestAddressSource(), HostAddressSelector.ReadLocalAddresses);
    }

    /// <summary>
    /// Makes the services for demo mode: sample devices and a simulated attach.
    /// </summary>
    /// <returns>The services.</returns>
    public static UsbContext CreateDemo()
    {
        var host = new DemoUsbHostService();
        var controller = new UsbPassthroughController(host, new DemoGuestAttacher(host));
        HostInterfaceAddress[] addresses =
        [
            new(IPAddress.Parse("192.168.1.20"), 24, "Ethernet"),
            new(IPAddress.Parse("172.20.48.1"), 20, "vEthernet (Default Switch)"),
        ];
        return new UsbContext(controller, new DemoGuestAddressSource(), () => addresses);
    }

    /// <summary>
    /// Gives true when the application runs as administrator.
    /// </summary>
    /// <returns>True for an elevated process.</returns>
    private static bool IsElevated()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
