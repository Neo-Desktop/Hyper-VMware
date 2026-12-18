using HyperVmware.Models;
using HyperVmware.Services;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels;

/// <summary>
/// The live migration state of the hosts of a migration, for the Migrate dialog: which hosts have live migration off,
/// the text for the user, and the command that opens Hyper-V Settings to turn it on.
/// The class does not use WPF, so that the unit tests can run on each operating system.
/// </summary>
public sealed class LiveMigrationStatus : ObservableObject
{
    private readonly ILiveMigrationSetup _setup;
    private IReadOnlyList<string> _hosts = Array.Empty<string>();
    private IReadOnlyList<string> _offHosts = Array.Empty<string>();
    private int _version;
    private bool _isTurningOn;

    /// <summary>
    /// Makes the state.
    /// </summary>
    /// <param name="setup">Reads the setting of a host and opens Hyper-V Settings.</param>
    public LiveMigrationStatus(ILiveMigrationSetup setup)
    {
        _setup = setup;
        TurnOnCommand = new DelegateCommand(async _ => await TurnOnAsync(), _ => HasProblem && !_isTurningOn);
    }

    /// <summary>The hosts that have live migration off, in the order of the last check.</summary>
    public IReadOnlyList<string> OffHosts
    {
        get => _offHosts;
        private set
        {
            if (SetProperty(ref _offHosts, value))
            {
                OnPropertyChanged(nameof(Text));
                OnPropertyChanged(nameof(HasProblem));
                TurnOnCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The text for the user. An empty string when live migration is on for all the hosts.</summary>
    public string Text => HostSettingsRules.LiveMigrationOffText(_offHosts);

    /// <summary>True when at least one host has live migration off.</summary>
    public bool HasProblem => _offHosts.Count > 0;

    /// <summary>Opens Hyper-V Settings for each host that has live migration off.</summary>
    public DelegateCommand TurnOnCommand { get; }

    /// <summary>
    /// Reads the setting of each host. A host whose setting cannot be read is not in <see cref="OffHosts"/>,
    /// because the compatibility check of Hyper-V then gives the problem. When a newer call starts before
    /// this call completes, this call does not change the result.
    /// </summary>
    /// <param name="hosts">The display names of the hosts of the migration. Empty when the migration does not change the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the result is current.</returns>
    public async Task RefreshAsync(IReadOnlyList<string> hosts, CancellationToken cancellationToken = default)
    {
        int version = ++_version;
        _hosts = hosts.Where(h => !string.IsNullOrWhiteSpace(h)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var off = new List<string>();
        foreach (string host in _hosts)
        {
            try
            {
                if (!await _setup.IsEnabledAsync(host, cancellationToken))
                {
                    off.Add(host);
                }
            }
            catch (HyperVServiceException)
            {
                // Unknown. The compatibility check of Hyper-V tells the user.
            }
        }

        if (version == _version)
        {
            OffHosts = off;
        }
    }

    /// <summary>
    /// Opens Hyper-V Settings for each host that has live migration off, one after the other, then reads the settings again.
    /// </summary>
    /// <returns>True when all the hosts have live migration on after the dialogs close.</returns>
    public async Task<bool> TurnOnAsync()
    {
        if (_isTurningOn || !HasProblem)
        {
            return !HasProblem;
        }

        _isTurningOn = true;
        TurnOnCommand.RaiseCanExecuteChanged();
        try
        {
            foreach (string host in _offHosts.ToList())
            {
                if (!await _setup.TurnOnAsync(host))
                {
                    break;
                }
            }

            await RefreshAsync(_hosts);
            return !HasProblem;
        }
        finally
        {
            _isTurningOn = false;
            TurnOnCommand.RaiseCanExecuteChanged();
        }
    }
}
