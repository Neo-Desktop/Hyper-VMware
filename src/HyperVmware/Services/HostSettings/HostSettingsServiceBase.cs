using HyperVmware.Models;

namespace HyperVmware.Services.HostSettings;

/// <summary>
/// The base class of the host settings services. It checks the settings with <see cref="HostSettingsRules"/>, finds the
/// groups that changed, writes them in a safe order and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work for each group.
/// </summary>
public abstract class HostSettingsServiceBase : HostOperationServiceBase, IHostSettingsService
{
    /// <summary>
    /// Makes the base service.
    /// </summary>
    /// <param name="host">The host to read and change.</param>
    protected HostSettingsServiceBase(HostConnection host)
    {
        Host = host;
    }

    /// <summary>The host to read and change.</summary>
    protected HostConnection Host { get; }

    /// <inheritdoc />
    public string HostDisplayName => Host.DisplayName;

    /// <inheritdoc />
    public Task<HostHyperVSettings> GetAsync(CancellationToken cancellationToken = default) =>
        RunAsync(() => ReadCoreAsync(cancellationToken), "read of the Hyper-V settings");

    /// <inheritdoc />
    /// <remarks>
    /// The order is: the management service, then the networks, then the migration service. Thus, when the user turns on
    /// live migration with a list of networks, the networks are on the host before live migration starts to accept moves.
    /// </remarks>
    public async Task<HostSettingsChange> ApplyAsync(
        HostHyperVSettings original, HostHyperVSettings updated, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(updated);
        IReadOnlyList<string> problems = HostSettingsRules.Validate(updated);
        if (problems.Count > 0)
        {
            throw new HyperVServiceException(string.Join(Environment.NewLine, problems));
        }

        HostSettingsChange change = HostSettingsRules.Compare(original, updated);
        if (change == HostSettingsChange.None)
        {
            return change;
        }

        return await RunAsync(
            async () =>
            {
                if (change.HasFlag(HostSettingsChange.ManagementService))
                {
                    await WriteManagementCoreAsync(updated, cancellationToken);
                }

                if (change.HasFlag(HostSettingsChange.MigrationNetworks))
                {
                    await WriteNetworksCoreAsync(original.LiveMigration, updated.LiveMigration, cancellationToken);
                }

                if (change.HasFlag(HostSettingsChange.MigrationService))
                {
                    await WriteMigrationCoreAsync(updated, cancellationToken);
                }

                return change;
            },
            "change of the Hyper-V settings");
    }

    /// <summary>
    /// Reads the settings from the host.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    protected abstract Task<HostHyperVSettings> ReadCoreAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Writes the default folders, NUMA spanning and the enhanced session mode policy. The settings are correct.
    /// </summary>
    /// <param name="updated">The settings that the user wants.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the values.</returns>
    protected abstract Task WriteManagementCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the migration service values: live migration on or off, authentication, performance and the simultaneous counts.
    /// The settings are correct.
    /// </summary>
    /// <param name="updated">The settings that the user wants.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the values.</returns>
    protected abstract Task WriteMigrationCoreAsync(HostHyperVSettings updated, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the networks for live migration and the "use any available network" value. The settings are correct.
    /// Use <see cref="HostSettingsRules.PlanNetworks"/> to find the networks to add and to remove.
    /// </summary>
    /// <param name="original">The live migration settings that the host has now.</param>
    /// <param name="updated">The live migration settings that the user wants.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host has the networks.</returns>
    protected abstract Task WriteNetworksCoreAsync(
        LiveMigrationSettings original, LiveMigrationSettings updated, CancellationToken cancellationToken);
}
