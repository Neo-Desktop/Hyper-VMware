using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Cli.Guest;
using HyperVmware.Services;
using HyperVmware.Usb;

namespace HyperVmware.Cli.Wmi;

/// <summary>
/// Reads guest data through WMI: the addresses from Msvm_GuestNetworkAdapterConfiguration (which the data exchange
/// integration service of the guest fills), and the display size from Msvm_VideoHead.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiGuestInfoService : IGuestInfoService
{
    private readonly WmiVmContext _context;

    /// <summary>
    /// Makes the service for one host. The service connects at the first read.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiGuestInfoService(HostConnection connection)
    {
        _context = new WmiVmContext(connection);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetAddressesAsync(string vmId, CancellationToken cancellationToken = default) =>
        Task.Run(
            () => _context.Run(
                "Read the guest IP address",
                () => WmiGuestAddressSource.ReadAddressTexts(_context.Scope, vmId, cancellationToken)),
            cancellationToken);

    /// <inheritdoc />
    public Task<(int Width, int Height)?> GetDisplaySizeAsync(string vmId, CancellationToken cancellationToken = default) =>
        Task.Run(
            () => _context.Run<(int Width, int Height)?>(
                "Read the display size",
                () =>
                {
                    using ManagementObject? video = _context.GetBySystemName("Msvm_VideoHead", ServiceGuard.RequireGuid(vmId, "virtual machine"));
                    int width = (int)WmiHost.ToUInt64(video?["CurrentHorizontalResolution"]);
                    int height = (int)WmiHost.ToUInt64(video?["CurrentVerticalResolution"]);
                    return width > 0 && height > 0 ? (width, height) : null;
                }),
            cancellationToken);
}
