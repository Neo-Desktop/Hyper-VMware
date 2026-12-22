using HyperVmware.Conversion.Import;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Makes the settings service that agrees with a connected <see cref="IHyperVService"/>.
/// </summary>
public static class VmSettingsServiceFactory
{
    private static readonly Lazy<DemoVmSettingsService> Demo = new(() =>
    {
        var source = new DemoHyperVService();
        return new DemoVmSettingsService(source.GetVirtualMachinesAsync);
    });

    /// <summary>
    /// The store of the AutoProtect settings that each settings service uses.
    /// The application sets a memory store in demo mode. The default is the JSON files of the current user.
    /// </summary>
    public static IAutoProtectStore AutoProtectStore { get; set; } = new AutoProtectStore();

    /// <summary>
    /// The store of the "When powering off" setting that each settings service uses. The default is the JSON files of the current user.
    /// </summary>
    public static IVmStore<PowerOffSettings> PowerOffStore { get; set; } = new PowerOffStore();

    /// <summary>
    /// Makes a settings service for a host service. The demo service is shared, so that demo changes stay while the application runs.
    /// The service also reads and writes the settings that this computer keeps (see <see cref="LocalSettingsServiceBase{T}"/>).
    /// </summary>
    /// <param name="service">The connected host service.</param>
    /// <returns>The settings service, or null when the host service type has no settings support.</returns>
    public static IVmSettingsService? Create(IHyperVService? service)
    {
        IVmSettingsService? host = service switch
        {
            DemoHyperVService => Demo.Value,
            WmiHyperVService wmi when OperatingSystem.IsWindows() =>
                new WmiVmSettingsService(
                    () => wmi.Scope, wmi.HostDisplayName, wmi.Connection.IsLocal,
                    new HostFileMap(wmi.Connection.IsLocal ? null : wmi.Connection.Host.Trim())),
            _ => null,
        };

        return host is null
            ? null
            : new PowerOffSettingsService(
                new AutoProtectSettingsService(host, AutoProtectStore, service!.HostDisplayName), PowerOffStore, service.HostDisplayName);
    }
}
