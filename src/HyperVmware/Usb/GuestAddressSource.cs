using System.Management;
using System.Net;
using HyperVmware.Services;

namespace HyperVmware.Usb;

/// <summary>
/// Reads the IP addresses of a guest. The USB window uses them to select the host address and to find the devices
/// that this virtual machine uses.
/// </summary>
public interface IGuestAddressSource
{
    /// <summary>
    /// Reads the IP addresses of a virtual machine.
    /// </summary>
    /// <param name="connection">The Hyper-V host connection.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The addresses. Empty when the guest does not report them.</returns>
    Task<IReadOnlyList<IPAddress>> GetAddressesAsync(HostConnection connection, string vmId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads guest addresses from Hyper-V with WMI: <c>Msvm_GuestNetworkAdapterConfiguration</c>.
/// </summary>
/// <remarks>
/// Hyper-V fills this class from the data exchange (KVP) integration service of the guest. When the guest does not
/// run the integration services, the list is empty. The <c>InstanceID</c> has the form
/// <c>Microsoft:GuestNetwork\&lt;VM GUID&gt;\&lt;adapter GUID&gt;</c>.
/// </remarks>
public sealed class WmiGuestAddressSource : IGuestAddressSource
{
    private const string NamespacePath = @"root\virtualization\v2";

    /// <inheritdoc />
    public Task<IReadOnlyList<IPAddress>> GetAddressesAsync(HostConnection connection, string vmId, CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<IPAddress>>(() =>
        {
            var options = new ConnectionOptions
            {
                Impersonation = ImpersonationLevel.Impersonate,
                Authentication = AuthenticationLevel.PacketPrivacy,
            };

            // WMI does not accept credentials for a local connection.
            if (!connection.IsLocal && !string.IsNullOrEmpty(connection.UserName))
            {
                options.Username = connection.UserName;
                options.Password = connection.Password;
            }

            string server = connection.IsLocal ? "." : connection.Host;
            var scope = new ManagementScope($@"\\{server}\{NamespacePath}", options);
            string prefix = $@"Microsoft:GuestNetwork\{vmId}\";
            var result = new List<IPAddress>();

            try
            {
                scope.Connect();
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceID, IPAddresses FROM Msvm_GuestNetworkAdapterConfiguration"));
                using ManagementObjectCollection items = searcher.Get();
                foreach (ManagementBaseObject item in items)
                {
                    using (item)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (item["InstanceID"] is not string id || !id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                            || item["IPAddresses"] is not string[] addresses)
                        {
                            continue;
                        }

                        foreach (string text in addresses)
                        {
                            if (IPAddress.TryParse(text, out IPAddress? address))
                            {
                                result.Add(address);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                // The addresses only improve the defaults. Without them, the user selects the host address.
                return Array.Empty<IPAddress>();
            }

            return result;
        }, cancellationToken);
    }
}

/// <summary>
/// Gives the same address for each guest. Demo mode uses it.
/// </summary>
public sealed class DemoGuestAddressSource : IGuestAddressSource
{
    /// <inheritdoc />
    public Task<IReadOnlyList<IPAddress>> GetAddressesAsync(HostConnection connection, string vmId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<IPAddress>>([DemoUsbHostService.DemoGuestAddress]);
}
