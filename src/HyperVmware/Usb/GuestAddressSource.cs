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
    /// <inheritdoc />
    public Task<IReadOnlyList<IPAddress>> GetAddressesAsync(HostConnection connection, string vmId, CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<IPAddress>>(() =>
        {
            try
            {
                ManagementScope scope = WmiHost.Connect(connection, connection.Host);
                var result = new List<IPAddress>();
                foreach (string text in ReadAddressTexts(scope, vmId, cancellationToken))
                {
                    if (IPAddress.TryParse(text, out IPAddress? address))
                    {
                        result.Add(address);
                    }
                }

                return result;
            }
            catch (Exception ex) when (ex is HyperVServiceException or ManagementException or UnauthorizedAccessException
                or System.Runtime.InteropServices.COMException)
            {
                // The addresses only improve the defaults. Without them, the user selects the host address.
                return Array.Empty<IPAddress>();
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Reads the IP addresses of a virtual machine as the guest reports them, without a check.
    /// The USB window and the performance service use this method.
    /// </summary>
    /// <param name="scope">The connected virtualization scope.</param>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The address texts of all adapters. Empty when the guest does not report them.</returns>
    public static IReadOnlyList<string> ReadAddressTexts(ManagementScope scope, string vmId, CancellationToken cancellationToken = default)
    {
        string prefix = $@"Microsoft:GuestNetwork\{vmId}\";
        var result = new List<string>();
        using ManagementObjectCollection items = WmiHost.Query(scope, "SELECT InstanceID, IPAddresses FROM Msvm_GuestNetworkAdapterConfiguration");
        foreach (ManagementBaseObject item in items)
        {
            using (item)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item["InstanceID"] is string id && id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && item["IPAddresses"] is string[] addresses)
                {
                    result.AddRange(addresses);
                }
            }
        }

        return result;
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
