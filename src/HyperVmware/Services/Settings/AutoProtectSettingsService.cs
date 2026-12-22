using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Adds the AutoProtect settings to a settings service. The host does not keep AutoProtect settings, so this
/// decorator reads them from and writes them to an <see cref="IAutoProtectStore"/> on this computer, and gives
/// all the other settings to the host service without a change.
/// </summary>
public sealed class AutoProtectSettingsService : IVmSettingsService
{
    private readonly IVmSettingsService _inner;
    private readonly IAutoProtectStore _store;
    private readonly string _host;

    /// <summary>
    /// Makes the decorator.
    /// </summary>
    /// <param name="inner">The settings service of the host.</param>
    /// <param name="store">The AutoProtect settings store.</param>
    /// <param name="host">The host name, as <see cref="IHyperVService.HostDisplayName"/> gives it.</param>
    public AutoProtectSettingsService(IVmSettingsService inner, IAutoProtectStore store, string host)
    {
        _inner = inner;
        _store = store;
        _host = host;
    }

    /// <inheritdoc />
    public async Task<VmHardwareSettings> GetSettingsAsync(string vmId, CancellationToken cancellationToken = default)
    {
        VmHardwareSettings settings = await _inner.GetSettingsAsync(vmId, cancellationToken);
        return settings with { AutoProtect = _store.Load(_host, settings.VmId) };
    }

    /// <inheritdoc />
    /// <remarks>A checkpoint does not keep AutoProtect settings.</remarks>
    public Task<VmHardwareSettings> GetSnapshotSettingsAsync(string vmId, VmSnapshotInfo snapshot, CancellationToken cancellationToken = default) =>
        _inner.GetSnapshotSettingsAsync(vmId, snapshot, cancellationToken);

    /// <inheritdoc />
    /// <remarks>The host changes come first. When they fail, the AutoProtect settings do not change.</remarks>
    public async Task ApplyAsync(VmHardwareSettings original, VmHardwareSettings edited, CancellationToken cancellationToken = default)
    {
        await _inner.ApplyAsync(original, edited, cancellationToken);
        if (original.AutoProtect != edited.AutoProtect && !_store.Save(_host, edited.VmId, edited.AutoProtect))
        {
            throw new HyperVServiceException("Cannot save the AutoProtect settings on this computer.");
        }
    }
}
