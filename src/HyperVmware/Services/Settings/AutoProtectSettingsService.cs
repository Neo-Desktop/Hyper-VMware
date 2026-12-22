using HyperVmware.Models.Settings;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Adds the AutoProtect settings to a settings service. See <see cref="LocalSettingsServiceBase{T}"/>.
/// </summary>
public sealed class AutoProtectSettingsService : LocalSettingsServiceBase<AutoProtectSettings>
{
    /// <summary>
    /// Makes the decorator.
    /// </summary>
    /// <param name="inner">The settings service of the host.</param>
    /// <param name="store">The AutoProtect settings store.</param>
    /// <param name="host">The host name.</param>
    public AutoProtectSettingsService(IVmSettingsService inner, IAutoProtectStore store, string host)
        : base(inner, store, host)
    {
    }

    /// <inheritdoc />
    protected override string SettingsName => "AutoProtect";

    /// <inheritdoc />
    protected override AutoProtectSettings Get(VmHardwareSettings settings) => settings.AutoProtect;

    /// <inheritdoc />
    protected override VmHardwareSettings With(VmHardwareSettings settings, AutoProtectSettings value) => settings with { AutoProtect = value };
}
