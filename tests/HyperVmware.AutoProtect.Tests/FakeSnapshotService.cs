using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.AutoProtect.Tests;

/// <summary>
/// A snapshot service that keeps the snapshots of one virtual machine in memory. The tests set the clock and the errors.
/// </summary>
internal sealed class FakeSnapshotService : SnapshotServiceBase
{
    private readonly Func<DateTime> _clock;

    /// <summary>
    /// Makes the service.
    /// </summary>
    /// <param name="clock">Gives the creation time of new snapshots.</param>
    public FakeSnapshotService(Func<DateTime> clock)
    {
        _clock = clock;
    }

    /// <summary>The snapshots, in the order of creation.</summary>
    public List<VmSnapshot> Snapshots { get; } = new();

    /// <summary>The number of list reads.</summary>
    public int Reads { get; private set; }

    /// <summary>The order of the operations, for example "take" and "delete:ID".</summary>
    public List<string> Log { get; } = new();

    /// <summary>When set, a take fails with this message.</summary>
    public string? TakeError { get; set; }

    /// <summary>When set, a delete fails with this message.</summary>
    public string? DeleteError { get; set; }

    /// <summary>
    /// Adds a snapshot.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="created">The creation time.</param>
    /// <param name="auto">True for an AutoProtect snapshot.</param>
    /// <returns>The GUID.</returns>
    public string Add(string name, DateTime created, bool auto)
    {
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        string notes = auto ? AutoProtectRules.MakeNotes(new AutoProtectSettings()) : "user notes";
        Snapshots.Add(new VmSnapshot(id, Snapshots.LastOrDefault()?.Id, name, notes, created));
        return id;
    }

    /// <inheritdoc />
    protected override Task<VmSnapshotList> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult(new VmSnapshotList(vmId, Snapshots.ToList(), Snapshots.LastOrDefault()?.Id));
    }

    /// <inheritdoc />
    protected override Task<string> TakeCoreAsync(string vmId, string name, string notes, CancellationToken cancellationToken)
    {
        if (TakeError is not null)
        {
            throw new HyperVServiceException(TakeError);
        }

        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        Snapshots.Add(new VmSnapshot(id, Snapshots.LastOrDefault()?.Id, name, notes, _clock()));
        Log.Add("take");
        return Task.FromResult(id);
    }

    /// <inheritdoc />
    protected override Task DeleteCoreAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken)
    {
        if (DeleteError is not null)
        {
            throw new HyperVServiceException(DeleteError);
        }

        Snapshots.RemoveAll(s => s.Id == snapshotId);
        Log.Add("delete:" + snapshotId);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task ApplyCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The power state that <see cref="SnapshotServiceBase.ApplyWhenOffAsync"/> reads.</summary>
    public VmState LiveState { get; set; } = VmState.Off;

    /// <summary>When set, a revert at power off fails with this message.</summary>
    public string? ApplyError { get; set; }

    /// <inheritdoc />
    protected override Task ApplyWhenOffCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken)
    {
        if (LiveState != VmState.Off)
        {
            throw NotOffError();
        }

        if (ApplyError is not null)
        {
            throw new HyperVServiceException(ApplyError);
        }

        Log.Add("apply:" + snapshotId);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task UpdateCoreAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <inheritdoc />
    protected override Task<VmThumbnail?> GetThumbnailCoreAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken) =>
        Task.FromResult<VmThumbnail?>(null);
}
