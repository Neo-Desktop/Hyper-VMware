using System.Collections.Concurrent;
using HyperVmware.Models;

namespace HyperVmware.Services.HostSettings;

/// <summary>
/// The host settings service for demo mode (--demo). It keeps the settings of each demo host in memory while the
/// application runs. Each demo host starts with live migration off, so that the Migrate dialog can show how to turn it on.
/// </summary>
public sealed class DemoHostSettingsService : HostSettingsServiceBase
{
    // The settings are static, so that a change stays when the dialog closes. The key is HostConnection.Key.
    private static readonly ConcurrentDictionary<string, HostHyperVSettings> Settings = new();

    /// <summary>
    /// Makes the demo service for one host.
    /// </summary>
    /// <param name="host">The demo host.</param>
    public DemoHostSettingsService(HostConnection host)
        : base(host)
    {
    }

    /// <summary>
    /// Removes the changes of all demo hosts. The unit tests use it.
    /// </summary>
    public static void Reset() => Settings.Clear();

    /// <inheritdoc />
    protected override Task<HostHyperVSettings> ReadCoreAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Current);

    /// <inheritdoc />
    protected override Task WriteManagementCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken)
    {
        Settings[Host.Key] = Current with
        {
            VirtualHardDiskPath = HostPaths.Trim(updated.VirtualHardDiskPath),
            VirtualMachinePath = HostPaths.Trim(updated.VirtualMachinePath),
            NumaSpanningEnabled = updated.NumaSpanningEnabled,
            EnhancedSessionModeEnabled = updated.EnhancedSessionModeEnabled,
        };
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task WriteMigrationCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken)
    {
        HostHyperVSettings current = Current;
        Settings[Host.Key] = current with
        {
            MaximumStorageMigrations = updated.MaximumStorageMigrations,
            LiveMigration = current.LiveMigration with
            {
                Enabled = updated.LiveMigration.Enabled,
                Authentication = updated.LiveMigration.Authentication,
                MaximumMigrations = updated.LiveMigration.MaximumMigrations,
                Performance = updated.LiveMigration.Performance,
            },
        };
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task WriteNetworksCoreAsync(
        LiveMigrationSettings original, LiveMigrationSettings updated, CancellationToken cancellationToken)
    {
        HostHyperVSettings current = Current;
        (IReadOnlyList<MigrationNetwork> add, IReadOnlyList<MigrationNetwork> remove) =
            HostSettingsRules.PlanNetworks(current.LiveMigration.Networks, updated.Networks);
        List<MigrationNetwork> networks = current.LiveMigration.Networks.Except(remove).Concat(add).ToList();
        Settings[Host.Key] = current with
        {
            LiveMigration = current.LiveMigration with { UseAnyNetwork = updated.UseAnyNetwork, Networks = networks },
        };
        return Task.CompletedTask;
    }

    /// <summary>The settings of this demo host. A host without changes gets the sample settings.</summary>
    private HostHyperVSettings Current => Settings.GetOrAdd(Host.Key, _ => new HostHyperVSettings(
        @"C:\ProgramData\Microsoft\Windows\Virtual Hard Disks",
        @"C:\ProgramData\Microsoft\Windows\Hyper-V",
        NumaSpanningEnabled: true,
        EnhancedSessionModeEnabled: true,
        LiveMigrationSettings.Default,
        MaximumStorageMigrations: 2));
}
