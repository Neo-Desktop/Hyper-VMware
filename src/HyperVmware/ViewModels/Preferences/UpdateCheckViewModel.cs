using System.Globalization;
using HyperVmware.Preferences;
using HyperVmware.Services.Updates;

namespace HyperVmware.ViewModels.Preferences;

/// <summary>
/// The update check for the "Software Updates" dialog and the Updates page of the preferences.
/// It runs a check, shows the result and opens the download.
/// </summary>
public sealed class UpdateCheckViewModel : ObservableObject
{
    private readonly PreferencesController _preferences;
    private readonly Func<UpdateChannel>? _channel;
    private bool _isChecking;
    private UpdateCheckResult? _result;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="preferences">The preferences, with the update service.</param>
    /// <param name="channel">
    /// Gives the channel to check. Null uses the saved channel. The preferences dialog gives the channel that the user
    /// selected, before the user clicks OK.
    /// </param>
    /// <param name="offer">An offer from the automatic check to show at once, or null.</param>
    public UpdateCheckViewModel(PreferencesController preferences, Func<UpdateChannel>? channel = null, UpdateOffer? offer = null)
    {
        _preferences = preferences;
        _channel = channel;
        if (offer is not null)
        {
            _result = new UpdateCheckResult(preferences.Current.LastUpdateCheck ?? DateTimeOffset.UtcNow, offer, null);
        }

        CheckCommand = new RelayCommand(async _ => await CheckAsync(), _ => CanCheck);
        DownloadCommand = new RelayCommand(_ => Open(Offer?.DownloadUrl), _ => Offer is not null);
        ReleaseNotesCommand = new RelayCommand(_ => Open(Offer?.Release.HtmlUrl ?? ProjectLinks.Releases));
        SkipCommand = new RelayCommand(_ => Skip(), _ => Offer is not null);
    }

    /// <summary>Occurs after the user skips the offered version.</summary>
    public event EventHandler? Skipped;

    /// <summary>The running version, for example "0.1.0-nightly.20261217".</summary>
    public string CurrentVersionText => _preferences.Updates?.Current.ToString() ?? "unknown";

    /// <summary>True when the update check can run. It is false in demo mode and while a check runs.</summary>
    public bool CanCheck => _preferences.Updates is not null && !IsChecking;

    /// <summary>True while a check runs.</summary>
    public bool IsChecking
    {
        get => _isChecking;
        private set
        {
            if (SetProperty(ref _isChecking, value))
            {
                OnPropertyChanged(nameof(CanCheck));
                OnPropertyChanged(nameof(StatusText));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>The newer build, or null.</summary>
    public UpdateOffer? Offer => _result?.Offer;

    /// <summary>True when there is a newer build.</summary>
    public bool HasOffer => Offer is not null;

    /// <summary>The text of the result, or of the running check.</summary>
    public string StatusText => IsChecking
        ? "Looking for a newer version..."
        : _result?.Summary ?? (_preferences.Updates is null ? "Update checks are not available in demo mode." : "Click \"Check Now\" to look for a newer version.");

    /// <summary>The title and the version of the offered build, or an empty string.</summary>
    public string OfferTitle => Offer switch
    {
        null => string.Empty,
        { } offer when offer.Release.Name.Contains(offer.VersionText, StringComparison.OrdinalIgnoreCase) => offer.Release.Name,
        { } offer => $"{offer.Release.Name} ({offer.VersionText})",
    };

    /// <summary>The time of the last check in local time, or "Never".</summary>
    public string LastCheckText => _preferences.Current.LastUpdateCheck is { } at
        ? at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
        : "Never";

    /// <summary>Runs a check.</summary>
    public RelayCommand CheckCommand { get; }

    /// <summary>Opens the zip file of the offered build in the web browser.</summary>
    public RelayCommand DownloadCommand { get; }

    /// <summary>Opens the release page of the offered build, or the Releases page.</summary>
    public RelayCommand ReleaseNotesCommand { get; }

    /// <summary>Tells the automatic check to skip the offered version.</summary>
    public RelayCommand SkipCommand { get; }

    /// <summary>
    /// Runs a check and keeps its time in the preferences.
    /// </summary>
    /// <returns>A task that completes after the check.</returns>
    public async Task CheckAsync()
    {
        if (!CanCheck)
        {
            return;
        }

        IsChecking = true;
        try
        {
            UpdateCheckResult result = await _preferences.Updates!.CheckAsync(_channel?.Invoke() ?? _preferences.Channel);
            if (result.Error is null)
            {
                _preferences.RecordCheck(result);
            }

            _result = result;
        }
        finally
        {
            IsChecking = false;
            OnPropertyChanged(nameof(Offer));
            OnPropertyChanged(nameof(HasOffer));
            OnPropertyChanged(nameof(OfferTitle));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(LastCheckText));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Keeps the offered version as the skipped version and raises <see cref="Skipped"/>.
    /// </summary>
    private void Skip()
    {
        if (Offer is { } offer)
        {
            _preferences.SkipVersion(offer.VersionText);
            Skipped?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Opens a web address when it is not null.
    /// </summary>
    /// <param name="url">The address.</param>
    private void Open(string? url)
    {
        if (url is not null)
        {
            _preferences.Launcher.Open(url);
        }
    }
}
