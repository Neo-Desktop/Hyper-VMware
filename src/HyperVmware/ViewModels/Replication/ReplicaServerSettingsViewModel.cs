using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using HyperVmware.Models.Replication;
using HyperVmware.Services.Replication;
using HyperVmware.ViewModels.Settings;

namespace HyperVmware.ViewModels.Replication;

/// <summary>
/// One primary server in the list of the Replica Server Settings dialog.
/// </summary>
public sealed class AuthorizationEntryViewModel : ObservableObject
{
    private string _primaryServer;
    private string _storageLocation;
    private string _trustGroup;

    /// <summary>
    /// Makes the row.
    /// </summary>
    /// <param name="entry">The values.</param>
    public AuthorizationEntryViewModel(ReplicaAuthorizationEntry entry)
    {
        _primaryServer = entry.PrimaryServer;
        _storageLocation = entry.StorageLocation;
        _trustGroup = entry.TrustGroup;
    }

    /// <summary>The primary server name, a name with wildcards such as "*.contoso.com".</summary>
    public string PrimaryServer
    {
        get => _primaryServer;
        set => SetProperty(ref _primaryServer, value ?? string.Empty);
    }

    /// <summary>The folder on this host for the replica files.</summary>
    public string StorageLocation
    {
        get => _storageLocation;
        set => SetProperty(ref _storageLocation, value ?? string.Empty);
    }

    /// <summary>The trust group. Can be empty.</summary>
    public string TrustGroup
    {
        get => _trustGroup;
        set => SetProperty(ref _trustGroup, value ?? string.Empty);
    }

    /// <summary>The values of the row.</summary>
    public ReplicaAuthorizationEntry Entry => new(PrimaryServer, StorageLocation, TrustGroup);
}

/// <summary>
/// The view model of the Replica Server Settings dialog of a host (Edit > Replica Server Settings), as the Replication
/// Configuration page of the Hyper-V Settings of Hyper-V Manager: enable the host as a Replica server, select the
/// authentication types and the ports, and select the primary servers that can send replication to the host.
/// </summary>
public sealed class ReplicaServerSettingsViewModel : HostOperationsViewModelBase
{
    private readonly IReplicationService _service;
    private ReplicaServerSettings? _loaded;
    private bool _enabled;
    private bool _allowKerberos = true;
    private int _kerberosPort = ReplicationRules.KerberosPort;
    private bool _allowCertificate;
    private int _certificatePort = ReplicationRules.CertificatePort;
    private string _thumbprint = string.Empty;
    private bool _allowAnyServer = true;
    private string _defaultStorage = @"C:\Hyper-V\Replica";
    private string _defaultTrustGroup = string.Empty;
    private AuthorizationEntryViewModel? _selectedEntry;

    /// <summary>
    /// Makes the view model.
    /// </summary>
    /// <param name="service">The replication service of the host.</param>
    /// <param name="hostName">The host name, for the title.</param>
    public ReplicaServerSettingsViewModel(IReplicationService service, string hostName)
    {
        _service = service;
        HostName = hostName;
        Entries.CollectionChanged += OnEntriesChanged;
        SaveCommand = Command(async _ => await SaveAsync(), _ => SaveProblem is null);
        AddEntryCommand = Command(_ => AddEntry(), _ => !IsBusy);
        RemoveEntryCommand = Command(_ => RemoveEntry(), _ => !IsBusy && SelectedEntry is not null);
        RefreshCommand = Command(async _ => await LoadAsync(), _ => !IsBusy);
    }

    /// <summary>The dialog title.</summary>
    public string Title => $"Replica Server Settings - {HostName}";

    /// <summary>The host name.</summary>
    public string HostName { get; }

    /// <summary>Saves the settings on the host.</summary>
    public DelegateCommand SaveCommand { get; }

    /// <summary>Adds a primary server to the list.</summary>
    public DelegateCommand AddEntryCommand { get; }

    /// <summary>Removes the selected primary server from the list.</summary>
    public DelegateCommand RemoveEntryCommand { get; }

    /// <summary>Reads the settings again. The changes that were not saved are lost.</summary>
    public DelegateCommand RefreshCommand { get; }

    /// <summary>The primary servers that can send replication to this host, when <see cref="AllowAnyServer"/> is false.</summary>
    public ObservableCollection<AuthorizationEntryViewModel> Entries { get; } = new();

    /// <summary>True when the host can get replication.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Set(ref _enabled, value);
    }

    /// <summary>True to permit Kerberos authentication over HTTP.</summary>
    public bool AllowKerberos
    {
        get => _allowKerberos;
        set => Set(ref _allowKerberos, value);
    }

    /// <summary>The HTTP port.</summary>
    public int KerberosPort
    {
        get => _kerberosPort;
        set => Set(ref _kerberosPort, value);
    }

    /// <summary>True to permit certificate authentication over HTTPS.</summary>
    public bool AllowCertificate
    {
        get => _allowCertificate;
        set => Set(ref _allowCertificate, value);
    }

    /// <summary>The HTTPS port.</summary>
    public int CertificatePort
    {
        get => _certificatePort;
        set => Set(ref _certificatePort, value);
    }

    /// <summary>The thumbprint of the server certificate.</summary>
    public string CertificateThumbprint
    {
        get => _thumbprint;
        set => Set(ref _thumbprint, value ?? string.Empty);
    }

    /// <summary>True to permit replication from all authenticated servers into <see cref="DefaultStorage"/>.</summary>
    public bool AllowAnyServer
    {
        get => _allowAnyServer;
        set
        {
            if (Set(ref _allowAnyServer, value))
            {
                OnPropertyChanged(nameof(AllowListedServers));
            }
        }
    }

    /// <summary>True to permit replication only from the servers in <see cref="Entries"/>. The opposite of <see cref="AllowAnyServer"/>.</summary>
    public bool AllowListedServers
    {
        get => !_allowAnyServer;
        set => AllowAnyServer = !value;
    }

    /// <summary>The folder for the replica files when all authenticated servers can send replication.</summary>
    public string DefaultStorage
    {
        get => _defaultStorage;
        set => Set(ref _defaultStorage, value ?? string.Empty);
    }

    /// <summary>The trust group when all authenticated servers can send replication. Can be empty.</summary>
    public string DefaultTrustGroup
    {
        get => _defaultTrustGroup;
        set => Set(ref _defaultTrustGroup, value ?? string.Empty);
    }

    /// <summary>The selected primary server.</summary>
    public AuthorizationEntryViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set => Set(ref _selectedEntry, value);
    }

    /// <summary>The settings of the dialog fields.</summary>
    public ReplicaServerSettings Settings => new()
    {
        Enabled = Enabled,
        AllowKerberos = AllowKerberos,
        KerberosPort = KerberosPort,
        AllowCertificate = AllowCertificate,
        CertificatePort = CertificatePort,
        CertificateThumbprint = AllowCertificate ? CertificateThumbprint : string.Empty,
        Authorization = AllowAnyServer
            ? new[] { new ReplicaAuthorizationEntry(ReplicationRules.AnyServer, DefaultStorage, DefaultTrustGroup) }
            : Entries.Select(e => e.Entry).ToList(),
    };

    /// <summary>True when the fields are different from the settings on the host.</summary>
    public bool IsDirty => _loaded is not null && !Settings.Equals(_loaded);

    /// <summary>Why Save is not possible now. Null when it is possible.</summary>
    public string? SaveProblem =>
        IsBusy ? "An operation runs."
        : _loaded is null ? "The settings are not available."
        : !IsDirty ? "No changes."
        : ReplicationRules.ServerProblem(Settings);

    /// <summary>
    /// The firewall note. Windows blocks the Replica ports until the firewall rules of Hyper-V Replica are on.
    /// </summary>
    public string FirewallNote =>
        $"Turn on the firewall rule \"Hyper-V Replica HTTP Listener (TCP-In)\" or \"Hyper-V Replica HTTPS Listener (TCP-In)\" on {HostName}, "
        + "so that the primary servers can connect.";

    /// <summary>
    /// Reads the settings of the host and puts them in the fields.
    /// </summary>
    /// <returns>A task that completes when the settings are read.</returns>
    public Task LoadAsync() => RunAsync("Reading the Replica server settings", async (_, token) =>
    {
        ReplicaServerSettings settings = await _service.GetServerSettingsAsync(token);
        Show(settings);
        return string.Empty;
    });

    /// <summary>
    /// Saves the settings on the host.
    /// </summary>
    /// <returns>A task that completes when the settings are saved.</returns>
    public Task SaveAsync()
    {
        if (SaveProblem is { } problem)
        {
            ErrorText = problem;
            return Task.CompletedTask;
        }

        ReplicaServerSettings settings = Settings;
        return RunAsync("Saving the Replica server settings", async (_, token) =>
        {
            await _service.SetServerSettingsAsync(settings, token);
            Show(await _service.GetServerSettingsAsync(token));
            return settings.Enabled
                ? $"{HostName} is a Replica server. {FirewallNote}"
                : $"{HostName} does not accept replication.";
        });
    }

    /// <inheritdoc />
    protected override void OnChanged()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(SaveProblem));
    }

    /// <summary>
    /// Puts settings in the fields. An entry "*" goes to the "any server" fields; the other entries go to the list.
    /// </summary>
    /// <param name="settings">The settings.</param>
    private void Show(ReplicaServerSettings settings)
    {
        _loaded = null;
        Enabled = settings.Enabled;
        AllowKerberos = settings.AllowKerberos;
        KerberosPort = settings.KerberosPort;
        AllowCertificate = settings.AllowCertificate;
        CertificatePort = settings.CertificatePort;
        CertificateThumbprint = settings.CertificateThumbprint;

        ReplicaAuthorizationEntry? any = settings.Authorization.FirstOrDefault(e => e.IsAnyServer);
        AllowAnyServer = any is not null || settings.Authorization.Count == 0;
        if (any is not null)
        {
            DefaultStorage = any.StorageLocation;
            DefaultTrustGroup = any.TrustGroup;
        }

        Entries.Clear();
        foreach (ReplicaAuthorizationEntry entry in settings.Authorization.Where(e => !e.IsAnyServer))
        {
            Entries.Add(new AuthorizationEntryViewModel(entry));
        }

        // Compare with the values of the fields, so that a list with "*" and other entries is "dirty" only after a change.
        _loaded = Settings;
        Changed();
    }

    /// <summary>
    /// Adds a new row to the list of primary servers and selects it.
    /// </summary>
    private void AddEntry()
    {
        var entry = new AuthorizationEntryViewModel(new ReplicaAuthorizationEntry(string.Empty, DefaultStorage));
        Entries.Add(entry);
        AllowListedServers = true;
        SelectedEntry = entry;
    }

    /// <summary>
    /// Removes the selected row from the list of primary servers.
    /// </summary>
    private void RemoveEntry()
    {
        if (SelectedEntry is { } entry)
        {
            Entries.Remove(entry);
            SelectedEntry = Entries.FirstOrDefault();
        }
    }

    /// <summary>
    /// Watches the rows of the list, so that a change in a row updates the checks.
    /// </summary>
    /// <param name="sender">The list.</param>
    /// <param name="e">The change.</param>
    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (AuthorizationEntryViewModel item in e.NewItems?.OfType<AuthorizationEntryViewModel>() ?? Enumerable.Empty<AuthorizationEntryViewModel>())
        {
            item.PropertyChanged += OnEntryChanged;
        }

        foreach (AuthorizationEntryViewModel item in e.OldItems?.OfType<AuthorizationEntryViewModel>() ?? Enumerable.Empty<AuthorizationEntryViewModel>())
        {
            item.PropertyChanged -= OnEntryChanged;
        }

        Changed();
    }

    /// <summary>
    /// Updates the checks when a row changes.
    /// </summary>
    /// <param name="sender">The row.</param>
    /// <param name="e">The change.</param>
    private void OnEntryChanged(object? sender, PropertyChangedEventArgs e) => Changed();

    /// <summary>
    /// Sets a field and updates the checks.
    /// </summary>
    /// <typeparam name="T">The field type.</typeparam>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="propertyName">The property name. The compiler supplies it.</param>
    /// <returns>True when the value changed.</returns>
    private bool Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(ref field, value, propertyName))
        {
            return false;
        }

        Changed();
        return true;
    }
}
