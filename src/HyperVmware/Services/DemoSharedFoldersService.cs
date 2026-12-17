using System.Collections.Concurrent;
using System.IO;
using HyperVmware.Sharing;

namespace HyperVmware.Services;

/// <summary>
/// The shared folders service for the demo mode (--demo). It saves the settings, but it does not
/// make accounts or shares. It keeps the "provisioned" folders in memory.
/// </summary>
public sealed class DemoSharedFoldersService : SharedFoldersServiceBase
{
    private readonly ConcurrentDictionary<Guid, IReadOnlyList<SharedFolder>> _provisioned = new();

    /// <summary>Makes the service with a settings file in the demo folder.</summary>
    public DemoSharedFoldersService()
        : base(new SharingSettingsStore(DemoGuestFileCopyService.DemoRoot, "demo"))
    {
    }

    /// <inheritdoc />
    protected override string HostComputerName => "DEMO-HOST";

    /// <inheritdoc />
    protected override bool IsProvisioned(Guid vmId, IReadOnlyList<SharedFolder> active) =>
        _provisioned.TryGetValue(vmId, out var done) ? done.SequenceEqual(active) : active.Count == 0;

    /// <inheritdoc />
    protected override async Task ProvisionAsync(Guid vmId, IReadOnlyList<SharedFolder> active, CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        foreach (SharedFolder folder in active.Where(f => !Directory.Exists(f.HostPath)))
        {
            throw new HyperVServiceException($"The folder \"{folder.HostPath}\" does not exist.");
        }

        _provisioned[vmId] = active;
    }

    /// <inheritdoc />
    protected override string? GetPassword(Guid vmId) => "demo-password";

    /// <inheritdoc />
    protected override IReadOnlyList<string> GetHostAddresses() => new[] { "172.16.0.1", HostComputerName };
}
