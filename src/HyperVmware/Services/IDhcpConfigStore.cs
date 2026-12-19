using HyperVmware.Networking.Dhcp;

namespace HyperVmware.Services;

/// <summary>
/// Reads and writes the configuration of the built-in DHCP service of a host, and reads its leases.
/// </summary>
public interface IDhcpConfigStore
{
    /// <summary>Null when the store can be used; otherwise the reason why the DHCP service cannot run, as text for the user.</summary>
    string? UnavailableReason { get; }

    /// <summary>
    /// Reads the configuration.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The configuration. An empty configuration when there is none.</returns>
    /// <exception cref="HyperVServiceException">The read failed.</exception>
    Task<DhcpServiceConfig> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the configuration. The store starts the DHCP service when the configuration has a network,
    /// and stops it when it has none.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the service uses the configuration.</returns>
    /// <exception cref="HyperVServiceException">The write or the service start failed.</exception>
    Task WriteAsync(DhcpServiceConfig config, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the leases that the DHCP service gave on a network.
    /// </summary>
    /// <param name="switchId">The switch identifier.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The leases. An empty list when there are none.</returns>
    Task<IReadOnlyList<DhcpLease>> ReadLeasesAsync(string switchId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Keeps the DHCP configuration in memory. The demo service uses it. The data is static, so that it stays while
/// the application runs.
/// </summary>
public sealed class MemoryDhcpConfigStore : IDhcpConfigStore
{
    private static readonly object Gate = new();
    private static DhcpServiceConfig s_config = new();
    private static bool s_seeded;

    /// <summary>
    /// Sets the start configuration one time, while the application runs. Later calls do nothing, so that the
    /// edits of the user stay.
    /// </summary>
    /// <param name="config">The start configuration.</param>
    public static void SeedOnce(DhcpServiceConfig config)
    {
        lock (Gate)
        {
            if (!s_seeded)
            {
                s_config = config;
                s_seeded = true;
            }
        }
    }

    /// <inheritdoc />
    public string? UnavailableReason => null;

    /// <inheritdoc />
    public Task<DhcpServiceConfig> ReadAsync(CancellationToken cancellationToken = default)
    {
        lock (Gate)
        {
            return Task.FromResult(s_config);
        }
    }

    /// <inheritdoc />
    public Task WriteAsync(DhcpServiceConfig config, CancellationToken cancellationToken = default)
    {
        lock (Gate)
        {
            s_config = config;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DhcpLease>> ReadLeasesAsync(string switchId, CancellationToken cancellationToken = default)
    {
        DhcpScopeConfig? scope;
        lock (Gate)
        {
            scope = s_config.Scopes.FirstOrDefault(s => string.Equals(s.SwitchId, switchId, StringComparison.OrdinalIgnoreCase));
        }

        if (scope is null)
        {
            return Task.FromResult<IReadOnlyList<DhcpLease>>(Array.Empty<DhcpLease>());
        }

        // Two sample leases at the start of the range, so that the dialog shows how leases look.
        DateTime expires = DateTime.UtcNow.AddMinutes(20);
        IReadOnlyList<DhcpLease> leases =
        [
            new DhcpLease(0x00155D01A0B1, scope.Settings.RangeStart, expires, DhcpLeaseState.Bound),
            new DhcpLease(0x00155D01A0B2, scope.Settings.RangeStart + 1, expires.AddMinutes(5), DhcpLeaseState.Bound),
        ];
        return Task.FromResult(leases);
    }
}
