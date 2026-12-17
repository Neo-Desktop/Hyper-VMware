using System.Net.Sockets;
using HyperVmware.Services;

namespace HyperVmware.Vnc;

/// <summary>
/// Runs the VNC servers of the virtual machines on the connected host. It starts the servers that are on in
/// the saved settings, and starts, changes or stops a server when the user applies new settings.
/// The servers run only while Hyper-VMware runs.
/// </summary>
public sealed class VncManager : IDisposable
{
    private readonly IHyperVService _service;
    private readonly IVmInputService _input;
    private readonly VncSettingsStore _store;
    private readonly string _host;
    private readonly Dictionary<string, VncServer> _servers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _errors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes the manager for one host connection.
    /// </summary>
    /// <param name="service">The connected hypervisor service.</param>
    /// <param name="input">The input service for the same host.</param>
    /// <param name="store">The settings store.</param>
    /// <param name="host">The host name, as the settings key.</param>
    public VncManager(IHyperVService service, IVmInputService input, VncSettingsStore store, string host)
    {
        _service = service;
        _input = input;
        _store = store;
        _host = host;
    }

    /// <summary>Occurs when a server starts or stops, or a client connects or disconnects. It can occur on any thread.</summary>
    public event EventHandler? StatusChanged;

    /// <summary>
    /// Starts the servers that are on in the saved settings.
    /// </summary>
    /// <param name="names">The display name of each virtual machine, by GUID.</param>
    public void StartSaved(IReadOnlyDictionary<string, string> names)
    {
        foreach (string vmId in _store.EnabledOn(_host))
        {
            if (names.TryGetValue(vmId, out string? name))
            {
                StartServer(vmId, name, _store.Get(_host, vmId));
            }
        }
    }

    /// <summary>
    /// Gives the saved settings of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings.</returns>
    public VncSettings GetSettings(string vmId) => _store.Get(_host, vmId);

    /// <summary>
    /// Gives the first port from 5900 that no other virtual machine of this host uses.
    /// </summary>
    /// <param name="vmId">The virtual machine that asks.</param>
    /// <returns>The port.</returns>
    public int SuggestPort(string vmId)
    {
        var used = _servers.Where(p => !p.Key.Equals(vmId, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Value.Settings.Port).ToHashSet();
        int port = VncSettings.DefaultPort;
        while (used.Contains(port))
        {
            port++;
        }

        return port;
    }

    /// <summary>
    /// Saves new settings and starts, restarts or stops the server to match them.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="name">The virtual machine display name.</param>
    /// <param name="settings">The new settings.</param>
    /// <returns>Null when the server is in the requested state, or an error text.</returns>
    public string? Apply(string vmId, string name, VncSettings settings)
    {
        _store.Set(_host, vmId, settings);
        StopServer(vmId);
        if (settings.Enabled)
        {
            StartServer(vmId, name, settings);
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
        return _errors.GetValueOrDefault(vmId);
    }

    /// <summary>
    /// Gives a status text for a virtual machine, for example "Listening on port 5900. 1 client connected."
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The status text.</returns>
    public string StatusText(string vmId)
    {
        if (_errors.TryGetValue(vmId, out string? error))
        {
            return error;
        }

        if (!_servers.TryGetValue(vmId, out VncServer? server))
        {
            return "VNC is off.";
        }

        int clients = server.ClientCount;
        string where = server.Settings.LocalOnly ? "this computer only" : "all network interfaces";
        string who = clients == 1 ? "1 client connected" : $"{clients} clients connected";
        return $"Listening on port {server.Settings.Port} ({where}). {who}.";
    }

    /// <summary>
    /// Stops all servers.
    /// </summary>
    public void Dispose()
    {
        foreach (string vmId in _servers.Keys.ToList())
        {
            StopServer(vmId);
        }
    }

    /// <summary>
    /// Starts one server. A start error (for example, the port is in use) is kept for <see cref="StatusText"/>.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="name">The display name.</param>
    /// <param name="settings">The settings.</param>
    private void StartServer(string vmId, string name, VncSettings settings)
    {
        _errors.Remove(vmId);
        var server = new VncServer(_service, _input, vmId, name, settings);
        try
        {
            server.Start();
        }
        catch (SocketException ex)
        {
            server.Dispose();
            _errors[vmId] = $"Cannot listen on port {settings.Port}: {ex.Message}";
            return;
        }

        server.ClientsChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
        _servers[vmId] = server;
    }

    /// <summary>
    /// Stops one server, if it runs.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    private void StopServer(string vmId)
    {
        _errors.Remove(vmId);
        if (_servers.Remove(vmId, out VncServer? server))
        {
            server.Dispose();
        }
    }
}
