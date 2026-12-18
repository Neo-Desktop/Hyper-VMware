using HyperVmware.Preferences;
using HyperVmware.Services.Updates;

namespace HyperVmware.ViewModels.Preferences;

/// <summary>
/// Keeps the preferences of the running application. It saves each change and tells the windows about it.
/// It also runs the automatic update check.
/// </summary>
/// <remarks>
/// The application makes one controller at startup (<see cref="App.Preferences"/>). Without a store (demo mode and the
/// screenshot tool) the preferences stay in memory, and without an update service the update check is not available.
/// </remarks>
public sealed class PreferencesController
{
    private readonly PreferencesStore? _store;

    /// <summary>
    /// Makes the controller.
    /// </summary>
    /// <param name="store">The file store, or null to keep the preferences in memory.</param>
    /// <param name="updates">The update service, or null when update checks are not available.</param>
    /// <param name="launcher">Opens web addresses and folders.</param>
    public PreferencesController(PreferencesStore? store, UpdateService? updates, IUrlLauncher launcher)
    {
        _store = store;
        Updates = updates;
        Launcher = launcher;
        Current = store?.Load() ?? new AppPreferences();
    }

    /// <summary>Occurs after <see cref="Current"/> changes.</summary>
    public event EventHandler? Changed;

    /// <summary>The current preferences.</summary>
    public AppPreferences Current { get; private set; }

    /// <summary>The update service, or null when update checks are not available.</summary>
    public UpdateService? Updates { get; }

    /// <summary>Opens web addresses and folders.</summary>
    public IUrlLauncher Launcher { get; }

    /// <summary>The path of the preferences file, or null when the preferences stay in memory.</summary>
    public string? FilePath => _store?.FilePath;

    /// <summary>The update channel to use now.</summary>
    public UpdateChannel Channel => Current.EffectiveChannel(Updates?.Current.IsNightly ?? false);

    /// <summary>True when the application writes unexpected errors to the error log now.</summary>
    public bool WritesErrorLog => Current.EffectiveWriteErrorLog(Services.ErrorLog.IsDebugBuild);

    /// <summary>
    /// Replaces the preferences, saves them and raises <see cref="Changed"/>. Equal preferences change nothing.
    /// </summary>
    /// <param name="preferences">The new preferences.</param>
    /// <returns>False when the file could not be written. The new preferences apply until the application closes.</returns>
    public bool Update(AppPreferences preferences)
    {
        AppPreferences clean = preferences.Normalize();
        if (clean == Current)
        {
            return true;
        }

        Current = clean;
        bool saved = _store?.Save(clean) ?? true;
        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    /// <summary>
    /// Keeps the time of an update check.
    /// </summary>
    /// <param name="result">The result of the check.</param>
    public void RecordCheck(UpdateCheckResult result) => Update(Current with { LastUpdateCheck = result.CheckedAt });

    /// <summary>
    /// Tells the automatic update check to skip a version.
    /// </summary>
    /// <param name="versionText">The version, as <see cref="UpdateOffer.VersionText"/> gives it.</param>
    public void SkipVersion(string versionText) => Update(Current with { SkippedVersion = versionText });

    /// <summary>
    /// Runs the automatic update check when it is on and due. The check runs at most one time each day.
    /// </summary>
    /// <param name="now">The time now.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The offer to show, or null when there is no check, no newer build, an error or a skipped version.</returns>
    public async Task<UpdateOffer?> RunAutomaticCheckAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (Updates is null || !Current.CheckForUpdates || !UpdatePlanner.IsCheckDue(Current.LastUpdateCheck, now))
        {
            return null;
        }

        UpdateCheckResult result = await Updates.CheckAsync(Channel, cancellationToken);
        if (result.Error is not null)
        {
            // Try again at the next start, not after one day.
            return null;
        }

        RecordCheck(result);
        return result.Offer is { } offer && !string.Equals(offer.VersionText, Current.SkippedVersion, StringComparison.OrdinalIgnoreCase)
            ? offer
            : null;
    }
}
