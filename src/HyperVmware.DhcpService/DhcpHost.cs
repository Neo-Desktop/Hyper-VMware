using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using HyperVmware.Networking;
using HyperVmware.Networking.Dhcp;

namespace HyperVmware.DhcpService;

/// <summary>
/// Runs the DHCP service: it reads the configuration, starts one listener for each network, reads the
/// configuration again when the file changes, and saves the leases.
/// </summary>
/// <remarks>
/// When the configuration changes, a network whose configuration did not change keeps its listener and its leases.
/// A changed network gets a new listener; it keeps the leases that still fit its range.
/// </remarks>
internal sealed class DhcpHost : IAsyncDisposable
{
    /// <summary>How often the service saves changed leases and reads the host DNS servers again.</summary>
    public static readonly TimeSpan MaintenanceInterval = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan ReloadDelay = TimeSpan.FromMilliseconds(500);

    private readonly string _folder;
    private readonly DhcpHostOptions _options;
    private readonly ServiceLog _log;
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    private readonly Dictionary<string, ScopeListener> _listeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();
    private FileSystemWatcher? _watcher;
    private Task? _maintenance;
    private IReadOnlyList<uint> _hostDns = Array.Empty<uint>();

    /// <summary>
    /// Makes the host. Call <see cref="StartAsync"/> to start it.
    /// </summary>
    /// <param name="folder">The folder of the configuration, the leases and the log.</param>
    /// <param name="options">The ports and the broadcast address.</param>
    /// <param name="log">The log.</param>
    public DhcpHost(string folder, DhcpHostOptions options, ServiceLog log)
    {
        _folder = folder;
        _options = options;
        _log = log;
    }

    /// <summary>The listeners, keyed by switch identifier. The tests read it.</summary>
    internal IReadOnlyDictionary<string, ScopeListener> Listeners => _listeners;

    /// <summary>
    /// Reads the configuration, starts the listeners and starts to watch the configuration file.
    /// </summary>
    /// <returns>A task that completes when the listeners started.</returns>
    public async Task StartAsync()
    {
        Directory.CreateDirectory(_folder);
        _hostDns = ReadHostDnsServers();
        await ReloadAsync().ConfigureAwait(false);

        _watcher = new FileSystemWatcher(_folder, DhcpServiceConfig.ConfigFileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        _watcher.Changed += OnConfigFileEvent;
        _watcher.Created += OnConfigFileEvent;
        _watcher.Renamed += OnConfigFileEvent;
        _watcher.EnableRaisingEvents = true;

        _maintenance = Task.Run(() => MaintainAsync(_stop.Token));
    }

    /// <summary>
    /// Reads the configuration file and changes the listeners to match it. A file that is not correct is logged
    /// and the listeners do not change.
    /// </summary>
    /// <returns>A task that completes when the listeners match the file.</returns>
    public async Task ReloadAsync()
    {
        await _reloadGate.WaitAsync().ConfigureAwait(false);
        try
        {
            DhcpServiceConfig? config = ReadConfig();
            if (config is null)
            {
                return;
            }

            DhcpLeaseFile saved = ReadLeases();
            var wanted = new Dictionary<string, DhcpScopeConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (DhcpScopeConfig scope in config.Scopes)
            {
                IReadOnlyList<string> errors = DhcpScopeValidator.Validate($"Switch \"{scope.SwitchName}\"", scope.Server, scope.Settings);
                if (errors.Count > 0)
                {
                    _log.Write($"The DHCP settings are not used: {string.Join(" ", errors)}");
                    continue;
                }

                wanted[scope.SwitchId] = scope;
            }

            foreach (string id in _listeners.Keys.ToList())
            {
                if (!wanted.TryGetValue(id, out DhcpScopeConfig? scope) || !SameScope(scope, _listeners[id].Config))
                {
                    ScopeListener old = _listeners[id];
                    saved.Scopes[id] = old.Server.Leases();
                    await old.DisposeAsync().ConfigureAwait(false);
                    _listeners.Remove(id);
                    _log.Write($"Stopped DHCP on \"{old.Config.SwitchName}\".");
                }
            }

            foreach ((string id, DhcpScopeConfig scope) in wanted)
            {
                if (_listeners.ContainsKey(id))
                {
                    continue;
                }

                var server = new DhcpScopeServer(scope.Server, scope.Settings, _hostDns);
                if (saved.Scopes.TryGetValue(id, out IReadOnlyList<DhcpLease>? leases))
                {
                    server.Restore(leases);
                }

                var listener = new ScopeListener(scope, server, _options, _log);
                _listeners[id] = listener;
                listener.Start();
            }

            SaveLeases();
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    /// <summary>
    /// Stops the listeners and saves the leases.
    /// </summary>
    /// <returns>A task that completes when all listeners stopped.</returns>
    public async ValueTask DisposeAsync()
    {
        _watcher?.Dispose();
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_maintenance is not null)
        {
            try
            {
                await _maintenance.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The normal end of the loop.
            }
        }

        await _reloadGate.WaitAsync().ConfigureAwait(false);
        try
        {
            SaveLeases();
            foreach (ScopeListener listener in _listeners.Values)
            {
                await listener.DisposeAsync().ConfigureAwait(false);
            }

            _listeners.Clear();
        }
        finally
        {
            _reloadGate.Release();
        }

        _stop.Dispose();
    }

    /// <summary>
    /// Reads the IPv4 DNS servers of the host adapters that are up and have a default gateway.
    /// The virtual adapters of the networks have no gateway, so their addresses are not included.
    /// </summary>
    /// <returns>The DNS servers, without duplicates.</returns>
    internal static IReadOnlyList<uint> ReadHostDnsServers()
    {
        var result = new List<uint>();
        try
        {
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                IPInterfaceProperties properties = adapter.GetIPProperties();
                if (!properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any)))
                {
                    continue;
                }

                foreach (System.Net.IPAddress dns in properties.DnsAddresses)
                {
                    if (dns.AddressFamily == AddressFamily.InterNetwork
                        && Ipv4Subnet.TryParseAddress(dns.ToString(), out uint value)
                        && !result.Contains(value))
                    {
                        result.Add(value);
                    }
                }
            }
        }
        catch (NetworkInformationException)
        {
            // Keep the list empty. The next maintenance run tries again.
        }

        return result;
    }

    /// <summary>
    /// Gives true when two configurations of a network are the same, so that the listener can stay.
    /// </summary>
    /// <param name="a">The first configuration.</param>
    /// <param name="b">The second configuration.</param>
    /// <returns>True when the address and the settings are the same.</returns>
    private static bool SameScope(DhcpScopeConfig a, DhcpScopeConfig b) =>
        a.Server == b.Server && Equals(a.Settings, b.Settings);

    /// <summary>
    /// Reads the configuration file.
    /// </summary>
    /// <returns>The configuration, an empty configuration when there is no file, or null when the file is not correct.</returns>
    private DhcpServiceConfig? ReadConfig()
    {
        string path = Path.Combine(_folder, DhcpServiceConfig.ConfigFileName);
        try
        {
            return File.Exists(path) ? DhcpServiceConfig.FromJson(File.ReadAllText(path)) : new DhcpServiceConfig();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _log.Write($"Cannot read {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Reads the saved leases.
    /// </summary>
    /// <returns>The leases, or an empty file when there are none or the file is not correct.</returns>
    private DhcpLeaseFile ReadLeases()
    {
        string path = Path.Combine(_folder, DhcpServiceConfig.LeasesFileName);
        try
        {
            return File.Exists(path) ? DhcpLeaseFile.FromJson(File.ReadAllText(path)) : new DhcpLeaseFile();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _log.Write($"Cannot read {path}: {ex.Message}");
            return new DhcpLeaseFile();
        }
    }

    /// <summary>
    /// Saves the leases of all listeners. The method writes a temporary file and then replaces the old file.
    /// </summary>
    private void SaveLeases()
    {
        var file = new DhcpLeaseFile();
        foreach ((string id, ScopeListener listener) in _listeners)
        {
            file.Scopes[id] = listener.Server.Leases();
        }

        string path = Path.Combine(_folder, DhcpServiceConfig.LeasesFileName);
        try
        {
            File.WriteAllText(path + ".tmp", file.ToJson());
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Write($"Cannot save the leases: {ex.Message}");
        }
    }

    /// <summary>
    /// Saves the leases when they changed and reads the host DNS servers again, at each <see cref="MaintenanceInterval"/>.
    /// </summary>
    /// <param name="token">Stops the loop.</param>
    /// <returns>A task that completes when the token stops.</returns>
    private async Task MaintainAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(MaintenanceInterval);
        while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
        {
            await _reloadGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                IReadOnlyList<uint> dns = ReadHostDnsServers();
                bool dnsChanged = !dns.SequenceEqual(_hostDns);
                _hostDns = dns;

                bool changed = false;
                foreach (ScopeListener listener in _listeners.Values)
                {
                    changed |= listener.Server.TakeChanged();
                    if (dnsChanged)
                    {
                        listener.Server.UpdateHostDnsServers(dns);
                    }
                }

                if (changed)
                {
                    SaveLeases();
                }
            }
            finally
            {
                _reloadGate.Release();
            }
        }
    }

    /// <summary>
    /// Reads the configuration again after the file changed. The editor writes a temporary file and renames it,
    /// which gives more than one event, so the method waits a short time first.
    /// </summary>
    /// <param name="sender">The watcher.</param>
    /// <param name="e">Not used.</param>
    private async void OnConfigFileEvent(object sender, FileSystemEventArgs e)
    {
        try
        {
            await Task.Delay(ReloadDelay, _stop.Token).ConfigureAwait(false);
            await ReloadAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The service stops.
        }
        catch (ObjectDisposedException)
        {
            // The service stopped.
        }
    }
}
