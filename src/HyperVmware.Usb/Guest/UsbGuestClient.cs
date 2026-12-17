using System.Net;
using System.Net.Sockets;

namespace HyperVmware.Usb.Guest;

/// <summary>
/// The operating system family of a guest. It selects the USB/IP client and its commands.
/// </summary>
public enum GuestOs
{
    /// <summary>Windows 10 version 1903 or later, with the usbip-win2 client.</summary>
    Windows,

    /// <summary>Linux, with the usbip tool of the kernel (package "usbip", "linux-tools" or "usbutils").</summary>
    Linux,
}

/// <summary>
/// The USB/IP client in a guest. Each subclass knows the commands of one client program.
/// </summary>
/// <remarks>
/// The base class checks the arguments. Subclasses only format the command text.
/// </remarks>
public abstract class UsbGuestClient
{
    /// <summary>The client for Windows guests: usbip-win2.</summary>
    public static UsbGuestClient Windows { get; } = new WindowsUsbGuestClient();

    /// <summary>The client for Linux guests: the usbip tool of the kernel.</summary>
    public static UsbGuestClient Linux { get; } = new LinuxUsbGuestClient();

    /// <summary>The operating system family.</summary>
    public abstract GuestOs Os { get; }

    /// <summary>The name of the client program, for the user.</summary>
    public abstract string ClientName { get; }

    /// <summary>A text that tells the user how to install the client in the guest.</summary>
    public abstract string InstallHint { get; }

    /// <summary>
    /// Gives the client for an operating system family.
    /// </summary>
    /// <param name="os">The operating system family.</param>
    /// <returns>The client.</returns>
    public static UsbGuestClient For(GuestOs os) => os switch
    {
        GuestOs.Windows => Windows,
        GuestOs.Linux => Linux,
        _ => throw new ArgumentOutOfRangeException(nameof(os)),
    };

    /// <summary>
    /// Makes the command that the user types in the guest to attach a shared device.
    /// </summary>
    /// <param name="server">The address of the USB/IP server (this computer), as the guest sees it.</param>
    /// <param name="busId">The bus ID of the device.</param>
    /// <returns>The command text.</returns>
    /// <exception cref="ArgumentException">The bus ID or the address is not valid.</exception>
    public string BuildAttachCommand(IPAddress server, string busId)
    {
        ArgumentNullException.ThrowIfNull(server);
        UsbBusId.Validate(busId);
        return FormatAttach(FormatAddress(server), busId);
    }

    /// <summary>
    /// Makes the command that the user types in the guest to list the devices that the server shares.
    /// </summary>
    /// <param name="server">The address of the USB/IP server.</param>
    /// <returns>The command text.</returns>
    public string BuildListCommand(IPAddress server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return FormatList(FormatAddress(server));
    }

    /// <summary>Formats the attach command. The arguments are valid.</summary>
    /// <param name="server">The server address text.</param>
    /// <param name="busId">The bus ID.</param>
    /// <returns>The command text.</returns>
    protected abstract string FormatAttach(string server, string busId);

    /// <summary>Formats the list command. The argument is valid.</summary>
    /// <param name="server">The server address text.</param>
    /// <returns>The command text.</returns>
    protected abstract string FormatList(string server);

    /// <summary>
    /// Gives the address text for a command line. The text of an IPAddress has only digits, letters, dots,
    /// colons and the zone separator, so it does not need quotes.
    /// </summary>
    /// <param name="server">The address.</param>
    /// <returns>The address text, without the IPv6 scope.</returns>
    private static string FormatAddress(IPAddress server)
    {
        if (server.AddressFamily == AddressFamily.InterNetworkV6 && server.ScopeId != 0)
        {
            server = new IPAddress(server.GetAddressBytes());
        }

        return server.ToString();
    }

    /// <summary>The usbip-win2 client for Windows guests (BSD-2-Clause license).</summary>
    private sealed class WindowsUsbGuestClient : UsbGuestClient
    {
        /// <inheritdoc />
        public override GuestOs Os => GuestOs.Windows;

        /// <inheritdoc />
        public override string ClientName => "usbip-win2";

        /// <inheritdoc />
        public override string InstallHint =>
            "Install usbip-win2 in the guest from https://github.com/vadimgrn/usbip-win2/releases, or run \"winget install --exact vadimgrn.usbip-win2\". Run the commands in an administrator command prompt.";

        /// <inheritdoc />
        protected override string FormatAttach(string server, string busId) => $"usbip.exe attach -r {server} -b {busId}";

        /// <inheritdoc />
        protected override string FormatList(string server) => $"usbip.exe list -r {server}";
    }

    /// <summary>The usbip tool of the Linux kernel for Linux guests.</summary>
    private sealed class LinuxUsbGuestClient : UsbGuestClient
    {
        /// <inheritdoc />
        public override GuestOs Os => GuestOs.Linux;

        /// <inheritdoc />
        public override string ClientName => "usbip (Linux kernel tools)";

        /// <inheritdoc />
        public override string InstallHint =>
            "Install the usbip tool in the guest, for example \"sudo apt install linux-tools-generic hwdata\" on Ubuntu or \"sudo dnf install usbip\" on Fedora.";

        /// <inheritdoc />
        protected override string FormatAttach(string server, string busId) =>
            $"sudo modprobe vhci-hcd && sudo usbip attach -r {server} -b {busId}";

        /// <inheritdoc />
        protected override string FormatList(string server) => $"usbip list -r {server}";
    }
}
