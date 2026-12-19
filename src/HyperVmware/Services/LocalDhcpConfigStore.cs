using System.IO;
using System.Text.Json;
using HyperVmware.Networking.Dhcp;
using HyperVmware.Usb;

namespace HyperVmware.Services;

/// <summary>
/// Keeps the DHCP configuration of this computer in %ProgramData%\Hyper-VMware\DHCP, and installs, starts and stops
/// the Windows service "HyperVmwareDhcp". The service program is HyperVmware.DhcpService.exe, next to HyperVmware.exe.
/// </summary>
/// <remarks>
/// The service needs administrator rights to install. The application starts as administrator by default.
/// The method also adds a Windows Firewall rule that lets DHCP requests (UDP port 67) reach the service.
/// </remarks>
public sealed class LocalDhcpConfigStore : IDhcpConfigStore
{
    /// <summary>The file name of the service program.</summary>
    public const string ServiceProgram = "HyperVmware.DhcpService.exe";

    /// <summary>The name of the Windows Firewall rule.</summary>
    public const string FirewallRuleName = "Hyper-VMware DHCP Service (UDP 67)";

    /// <summary>The sc.exe exit code when the service does not exist.</summary>
    private const int ServiceDoesNotExist = 1060;

    /// <summary>The sc.exe exit code when the service runs already.</summary>
    private const int ServiceAlreadyRunning = 1056;

    /// <summary>The sc.exe exit code when the service is not running.</summary>
    private const int ServiceNotActive = 1062;

    private readonly string _folder;
    private readonly string _programPath;
    private readonly IProcessRunner _runner;

    /// <summary>
    /// Makes the store for this computer.
    /// </summary>
    /// <param name="runner">Runs sc.exe and netsh.exe. Null for the real programs.</param>
    /// <param name="folder">The configuration folder. Null for the default folder.</param>
    /// <param name="programPath">The path of the service program. Null for the program next to the application.</param>
    public LocalDhcpConfigStore(IProcessRunner? runner = null, string? folder = null, string? programPath = null)
    {
        _runner = runner ?? new ProcessRunner();
        _folder = folder ?? DhcpServiceConfig.DefaultFolder();
        _programPath = programPath ?? Path.Combine(AppContext.BaseDirectory, ServiceProgram);
    }

    /// <inheritdoc />
    public string? UnavailableReason => File.Exists(_programPath)
        ? null
        : $"The DHCP service program {ServiceProgram} is not in the application folder. Install the full release package.";

    /// <inheritdoc />
    public Task<DhcpServiceConfig> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            string path = Path.Combine(_folder, DhcpServiceConfig.ConfigFileName);
            try
            {
                return File.Exists(path) ? DhcpServiceConfig.FromJson(File.ReadAllText(path)) : new DhcpServiceConfig();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                throw new HyperVServiceException($"Cannot read the DHCP configuration {path}: {ex.Message}", ex);
            }
        }, cancellationToken);

    /// <inheritdoc />
    public async Task WriteAsync(DhcpServiceConfig config, CancellationToken cancellationToken = default)
    {
        string path = Path.Combine(_folder, DhcpServiceConfig.ConfigFileName);
        try
        {
            await Task.Run(() => AtomicFile.WriteAllText(path, config.ToJson()), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HyperVServiceException($"Cannot write the DHCP configuration {path}: {ex.Message}", ex);
        }

        try
        {
            if (config.Scopes.Count > 0)
            {
                await EnsureRunningAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await StopAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (UsbPassthroughException ex)
        {
            // The process runner of the USB library gives this type when a program cannot start.
            throw new HyperVServiceException($"Cannot control the DHCP service: {ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DhcpLease>> ReadLeasesAsync(string switchId, CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<DhcpLease>>(() =>
        {
            string path = Path.Combine(_folder, DhcpServiceConfig.LeasesFileName);
            try
            {
                DhcpLeaseFile file = File.Exists(path) ? DhcpLeaseFile.FromJson(File.ReadAllText(path)) : new DhcpLeaseFile();
                return file.Scopes.TryGetValue(switchId, out IReadOnlyList<DhcpLease>? leases) ? leases : Array.Empty<DhcpLease>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // The service writes the file at the same time. Show no leases; the next read works.
                return Array.Empty<DhcpLease>();
            }
        }, cancellationToken);

    /// <summary>
    /// Installs the service when it is not there, points it to the current program, adds the firewall rule and starts it.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the service runs.</returns>
    private async Task EnsureRunningAsync(CancellationToken cancellationToken)
    {
        if (UnavailableReason is { } reason)
        {
            throw new HyperVServiceException(reason);
        }

        string binPath = $"\"{_programPath}\"";
        ProcessResult query = await Sc(cancellationToken, "query", DhcpServiceConfig.ServiceName).ConfigureAwait(false);
        if (query.ExitCode == ServiceDoesNotExist)
        {
            await Require(Sc(cancellationToken, "create", DhcpServiceConfig.ServiceName, "binPath=", binPath, "start=", "auto",
                "DisplayName=", DhcpServiceConfig.ServiceDisplayName), "install the DHCP service").ConfigureAwait(false);
            await Sc(cancellationToken, "description", DhcpServiceConfig.ServiceName,
                "Gives IP addresses to the virtual machines on the NAT and host-only networks of Hyper-VMware.").ConfigureAwait(false);
            await Sc(cancellationToken, "failure", DhcpServiceConfig.ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/30000//").ConfigureAwait(false);
        }
        else
        {
            // The application can move after an update. Point the service to the current program.
            await Require(Sc(cancellationToken, "config", DhcpServiceConfig.ServiceName, "binPath=", binPath, "start=", "auto"),
                "change the DHCP service").ConfigureAwait(false);
        }

        await AddFirewallRuleAsync(cancellationToken).ConfigureAwait(false);

        ProcessResult start = await Sc(cancellationToken, "start", DhcpServiceConfig.ServiceName).ConfigureAwait(false);
        if (!start.Succeeded && start.ExitCode != ServiceAlreadyRunning)
        {
            throw new HyperVServiceException($"Cannot start the DHCP service (code {start.ExitCode}): {start.Message}");
        }
    }

    /// <summary>
    /// Stops the service when it runs. The service stays installed.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the stop request is sent.</returns>
    private async Task StopAsync(CancellationToken cancellationToken)
    {
        ProcessResult stop = await Sc(cancellationToken, "stop", DhcpServiceConfig.ServiceName).ConfigureAwait(false);
        if (!stop.Succeeded && stop.ExitCode is not (ServiceDoesNotExist or ServiceNotActive))
        {
            throw new HyperVServiceException($"Cannot stop the DHCP service (code {stop.ExitCode}): {stop.Message}");
        }
    }

    /// <summary>
    /// Adds the inbound firewall rule for the service program, when it is not there.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the rule exists.</returns>
    private async Task AddFirewallRuleAsync(CancellationToken cancellationToken)
    {
        ProcessResult show = await _runner.RunAsync("netsh.exe", ["advfirewall", "firewall", "show", "rule", $"name={FirewallRuleName}"],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (show.Succeeded)
        {
            await _runner.RunAsync("netsh.exe", ["advfirewall", "firewall", "delete", "rule", $"name={FirewallRuleName}"],
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        await Require(_runner.RunAsync("netsh.exe",
            ["advfirewall", "firewall", "add", "rule", $"name={FirewallRuleName}", "dir=in", "action=allow", "protocol=UDP",
             "localport=67", $"program={_programPath}", "profile=any"],
            cancellationToken: cancellationToken), "add the firewall rule of the DHCP service").ConfigureAwait(false);
    }

    /// <summary>
    /// Runs sc.exe.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    private Task<ProcessResult> Sc(CancellationToken cancellationToken, params string[] arguments) =>
        _runner.RunAsync("sc.exe", arguments, cancellationToken: cancellationToken);

    /// <summary>
    /// Waits for a program and stops the operation when it failed.
    /// </summary>
    /// <param name="run">The running program.</param>
    /// <param name="what">What the program does, for the error text.</param>
    /// <returns>The result.</returns>
    private static async Task<ProcessResult> Require(Task<ProcessResult> run, string what)
    {
        ProcessResult result = await run.ConfigureAwait(false);
        return result.Succeeded
            ? result
            : throw new HyperVServiceException($"Cannot {what} (code {result.ExitCode}): {result.Message}");
    }
}
