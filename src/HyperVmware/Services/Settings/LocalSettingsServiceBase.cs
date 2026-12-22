using HyperVmware.Models;
using HyperVmware.Models.Settings;

namespace HyperVmware.Services.Settings;

/// <summary>
/// The base class of the decorators that add a group of settings to a settings service. The host does not keep these settings,
/// so the decorator reads them from and writes them to a store on this computer. All the other settings go to the inner service without a change.
/// </summary>
/// <typeparam name="T">The type of the added settings.</typeparam>
public abstract class LocalSettingsServiceBase<T> : IVmSettingsService
    where T : class, new()
{
    private readonly IVmSettingsService _inner;
    private readonly IVmStore<T> _store;
    private readonly string _host;

    /// <summary>
    /// Makes the decorator.
    /// </summary>
    /// <param name="inner">The settings service of the host, or a different decorator.</param>
    /// <param name="store">The store of the added settings.</param>
    /// <param name="host">The host name, as <see cref="IHyperVService.HostDisplayName"/> gives it.</param>
    protected LocalSettingsServiceBase(IVmSettingsService inner, IVmStore<T> store, string host)
    {
        _inner = inner;
        _store = store;
        _host = host;
    }

    /// <summary>The name of the added settings for the error message, for example "AutoProtect".</summary>
    protected abstract string SettingsName { get; }

    /// <inheritdoc />
    public async Task<VmHardwareSettings> GetSettingsAsync(string vmId, CancellationToken cancellationToken = default)
    {
        VmHardwareSettings settings = await _inner.GetSettingsAsync(vmId, cancellationToken);
        return With(settings, _store.Load(_host, settings.VmId));
    }

    /// <inheritdoc />
    /// <remarks>A checkpoint does not keep the added settings, so the result has their default values.</remarks>
    public Task<VmHardwareSettings> GetSnapshotSettingsAsync(string vmId, VmSnapshotInfo snapshot, CancellationToken cancellationToken = default) =>
        _inner.GetSnapshotSettingsAsync(vmId, snapshot, cancellationToken);

    /// <inheritdoc />
    /// <remarks>The host changes come first. When they fail, the added settings do not change.</remarks>
    public async Task ApplyAsync(VmHardwareSettings original, VmHardwareSettings edited, CancellationToken cancellationToken = default)
    {
        await _inner.ApplyAsync(original, edited, cancellationToken);
        T value = Get(edited);
        if (!Equals(Get(original), value) && !_store.Save(_host, edited.VmId, value))
        {
            throw new HyperVServiceException($"Cannot save the {SettingsName} settings on this computer.");
        }
    }

    /// <summary>
    /// Gets the added settings.
    /// </summary>
    /// <param name="settings">All the settings.</param>
    /// <returns>The added settings.</returns>
    protected abstract T Get(VmHardwareSettings settings);

    /// <summary>
    /// Puts the added settings into the settings of the virtual machine.
    /// </summary>
    /// <param name="settings">The settings from the inner service.</param>
    /// <param name="value">The added settings.</param>
    /// <returns>The settings with the added settings.</returns>
    protected abstract VmHardwareSettings With(VmHardwareSettings settings, T value);
}
