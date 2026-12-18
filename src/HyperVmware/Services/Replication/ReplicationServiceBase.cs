using HyperVmware.Models;
using HyperVmware.Models.Replication;

namespace HyperVmware.Services.Replication;

/// <summary>
/// The base class of the replication services. It checks the arguments, applies <see cref="ReplicationRules"/> before
/// each change, gives the same error texts for all hosts and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the host work in the "Core" methods.
/// </summary>
public abstract class ReplicationServiceBase : IReplicationService
{
    /// <summary>
    /// Makes the base class.
    /// </summary>
    /// <param name="clock">Gives the time now, in local time. Null for <see cref="DateTime.Now"/>.</param>
    protected ReplicationServiceBase(Func<DateTime>? clock = null)
    {
        Clock = clock ?? (() => DateTime.Now);
    }

    /// <summary>Gives the time now, in local time. The checks of a scheduled start use it.</summary>
    protected Func<DateTime> Clock { get; }

    /// <inheritdoc />
    public Task<ReplicaServerSettings> GetServerSettingsAsync(CancellationToken cancellationToken = default) =>
        ServiceGuard.RunAsync(() => GetServerSettingsCoreAsync(cancellationToken), "read the Replica server settings");

    /// <inheritdoc />
    public Task SetServerSettingsAsync(ReplicaServerSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Refuse(ReplicationRules.ServerProblem(settings));
        ReplicaServerSettings clean = settings with
        {
            CertificateThumbprint = settings.AllowCertificate ? ReplicationRules.NormalizeThumbprint(settings.CertificateThumbprint) : string.Empty,
            Authorization = settings.Authorization
                .Select(e => new ReplicaAuthorizationEntry(e.PrimaryServer.Trim(), e.StorageLocation.Trim(), e.TrustGroup.Trim()))
                .ToList(),
        };

        return ServiceGuard.RunAsync(
            async () =>
            {
                ReplicaServerSettings current = await GetServerSettingsCoreAsync(cancellationToken);
                await SetServerSettingsCoreAsync(current, clean, cancellationToken);
            },
            "change the Replica server settings");
    }

    /// <inheritdoc />
    public Task<VmReplicationInfo> GetReplicationAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string id = ServiceGuard.RequireGuid(vmId, "virtual machine");
        return ServiceGuard.RunAsync(() => GetReplicationCoreAsync(id, cancellationToken), "read the replication data");
    }

    /// <inheritdoc />
    public Task<VmReplicationInfo> EnableAsync(
        string vmId,
        VmReplicationSettings settings,
        InitialReplication initial,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string id = ServiceGuard.RequireGuid(vmId, "virtual machine");
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(initial);
        Refuse(ReplicationRules.SettingsProblem(settings));
        Refuse(ReplicationRules.InitialProblem(initial, Clock()));
        VmReplicationSettings clean = Clean(settings);
        InitialReplication start = initial with { ExportPath = initial.ExportPath.Trim() };

        return RunCheckedAsync(id, ReplicationAction.Enable, cancellationToken, async info =>
        {
            progress?.Report(new VmTransferProgress(0, ReplicationActionText.Step(ReplicationAction.Enable)));
            await CreateRelationshipCoreAsync(info, clean, cancellationToken);
            progress?.Report(new VmTransferProgress(50, ReplicationActionText.Step(ReplicationAction.StartInitialReplication)));
            await StartInitialReplicationCoreAsync(info, start, cancellationToken);
            progress?.Report(new VmTransferProgress(100, ReplicationActionText.Step(ReplicationAction.StartInitialReplication)));
        });
    }

    /// <inheritdoc />
    public Task<VmReplicationInfo> ReverseAsync(string vmId, VmReplicationSettings settings, CancellationToken cancellationToken = default)
    {
        string id = ServiceGuard.RequireGuid(vmId, "virtual machine");
        ArgumentNullException.ThrowIfNull(settings);
        Refuse(ReplicationRules.SettingsProblem(settings));
        VmReplicationSettings clean = Clean(settings);
        return RunCheckedAsync(id, ReplicationAction.Reverse, cancellationToken, info => ReverseCoreAsync(info, clean, cancellationToken));
    }

    /// <inheritdoc />
    public Task<VmReplicationInfo> RunAsync(
        string vmId,
        ReplicationAction action,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string id = ServiceGuard.RequireGuid(vmId, "virtual machine");
        if (action is ReplicationAction.Enable or ReplicationAction.Reverse)
        {
            throw new HyperVServiceException($"To {ReplicationActionText.Verb(action)}, give the replication settings.");
        }

        return RunCheckedAsync(id, action, cancellationToken, async info =>
        {
            progress?.Report(new VmTransferProgress(0, ReplicationActionText.Step(action)));
            await RunActionCoreAsync(info, action, cancellationToken);
            progress?.Report(new VmTransferProgress(100, ReplicationActionText.Step(action)));
        });
    }

    /// <summary>
    /// Reads the replication data, refuses the operation when the rules do not permit it, does the operation
    /// and reads the data again.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID in upper case.</param>
    /// <param name="action">The operation, for the check and the error text.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <param name="operation">The host work. It gets the replication data before the operation.</param>
    /// <returns>The replication data after the operation.</returns>
    private Task<VmReplicationInfo> RunCheckedAsync(
        string vmId, ReplicationAction action, CancellationToken cancellationToken, Func<VmReplicationInfo, Task> operation) =>
        ServiceGuard.RunAsync(
            async () =>
            {
                VmReplicationInfo info = await GetReplicationCoreAsync(vmId, cancellationToken);
                Refuse(ReplicationRules.ActionProblem(action, info));
                await operation(info);
                return await GetReplicationCoreAsync(vmId, cancellationToken);
            },
            ReplicationActionText.Verb(action));

    /// <summary>
    /// Removes the spaces at the two ends of the server name and normalizes the thumbprint.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The clean settings.</returns>
    private static VmReplicationSettings Clean(VmReplicationSettings settings) => settings with
    {
        ReplicaServer = settings.ReplicaServer.Trim(),
        CertificateThumbprint = settings.Authentication == ReplicationAuthentication.Certificate
            ? ReplicationRules.NormalizeThumbprint(settings.CertificateThumbprint)
            : string.Empty,
    };

    /// <summary>
    /// Throws when a rule gave a problem text.
    /// </summary>
    /// <param name="problem">The problem text, or null.</param>
    /// <exception cref="HyperVServiceException">The problem text is not null.</exception>
    protected static void Refuse(string? problem)
    {
        if (problem is not null)
        {
            throw new HyperVServiceException(problem);
        }
    }

    /// <summary>Reads the Replica server settings of the host.</summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The settings.</returns>
    protected abstract Task<ReplicaServerSettings> GetServerSettingsCoreAsync(CancellationToken cancellationToken);

    /// <summary>Changes the Replica server settings. <see cref="ReplicationRules.ServerProblem"/> permits the new settings.</summary>
    /// <param name="current">The settings before the change, to find the authorization entries to add and to remove.</param>
    /// <param name="settings">The new settings, with trimmed texts.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host uses the new settings.</returns>
    protected abstract Task SetServerSettingsCoreAsync(ReplicaServerSettings current, ReplicaServerSettings settings, CancellationToken cancellationToken);

    /// <summary>Reads the replication data of a virtual machine.</summary>
    /// <param name="vmId">The virtual machine GUID in upper case.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The replication data.</returns>
    protected abstract Task<VmReplicationInfo> GetReplicationCoreAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>Makes the replication relationship. The rules permit <see cref="ReplicationAction.Enable"/>.</summary>
    /// <param name="info">The replication data before the operation.</param>
    /// <param name="settings">The clean settings.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when replication is enabled.</returns>
    protected abstract Task CreateRelationshipCoreAsync(VmReplicationInfo info, VmReplicationSettings settings, CancellationToken cancellationToken);

    /// <summary>Starts or schedules the initial replication after <see cref="CreateRelationshipCoreAsync"/>.</summary>
    /// <param name="info">The replication data before the operation.</param>
    /// <param name="initial">How and when the initial replication starts. The rules permit it.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the host accepted the start.</returns>
    protected abstract Task StartInitialReplicationCoreAsync(VmReplicationInfo info, InitialReplication initial, CancellationToken cancellationToken);

    /// <summary>Reverses the replication. The rules permit <see cref="ReplicationAction.Reverse"/>.</summary>
    /// <param name="info">The replication data before the operation.</param>
    /// <param name="settings">The clean settings. The Replica server is the original primary server.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the replication is reversed.</returns>
    protected abstract Task ReverseCoreAsync(VmReplicationInfo info, VmReplicationSettings settings, CancellationToken cancellationToken);

    /// <summary>Does an operation without other values. The rules permit it.</summary>
    /// <param name="info">The replication data before the operation.</param>
    /// <param name="action">The operation. Not <see cref="ReplicationAction.Enable"/> and not <see cref="ReplicationAction.Reverse"/>.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    protected abstract Task RunActionCoreAsync(VmReplicationInfo info, ReplicationAction action, CancellationToken cancellationToken);
}
