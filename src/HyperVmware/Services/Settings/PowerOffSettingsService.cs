using HyperVmware.Models.Settings;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Adds the "When powering off" setting to a settings service. See <see cref="LocalSettingsServiceBase{T}"/>.
/// </summary>
public sealed class PowerOffSettingsService : LocalSettingsServiceBase<PowerOffSettings>
{
    /// <summary>
    /// Makes the decorator.
    /// </summary>
    /// <param name="inner">The settings service of the host.</param>
    /// <param name="store">The store of the setting.</param>
    /// <param name="host">The host name.</param>
    public PowerOffSettingsService(IVmSettingsService inner, IVmStore<PowerOffSettings> store, string host)
        : base(inner, store, host)
    {
    }

    /// <inheritdoc />
    protected override string SettingsName => "power off";

    /// <inheritdoc />
    protected override PowerOffSettings Get(VmHardwareSettings settings) => settings.PowerOff;

    /// <inheritdoc />
    protected override VmHardwareSettings With(VmHardwareSettings settings, PowerOffSettings value) => settings with { PowerOff = value };
}
