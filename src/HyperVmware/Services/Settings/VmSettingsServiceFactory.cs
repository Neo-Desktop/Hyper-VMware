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
    /// Makes a settings service for a host service. The demo service is shared, so that demo changes stay while the application runs.
    /// </summary>
    /// <param name="service">The connected host service.</param>
    /// <returns>The settings service, or null when the host service type has no settings support.</returns>
    public static IVmSettingsService? Create(IHyperVService? service) => service switch
    {
        DemoHyperVService => Demo.Value,
        WmiHyperVService wmi when OperatingSystem.IsWindows() =>
            new WmiVmSettingsService(() => wmi.Scope, wmi.HostDisplayName, wmi.Connection.IsLocal),
        _ => null,
    };
}
