using HyperVmware.Services;
using HyperVmware.Services.HostSettings;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the host settings service.
/// </summary>
public partial class App
{
    /// <summary>
    /// Makes the host settings service for a host. With --demo on the command line, the service is
    /// <see cref="DemoHostSettingsService"/>, which keeps the changes in memory.
    /// </summary>
    /// <param name="host">The host to read and change.</param>
    /// <returns>The service.</returns>
    public static IHostSettingsService CreateHostSettingsService(HostConnection host) =>
        IsDemo ? new DemoHostSettingsService(host) : new WmiHostSettingsService(host);
}
