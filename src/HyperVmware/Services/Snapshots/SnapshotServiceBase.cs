using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// The base class of the checkpoint services. It checks the arguments, gives the same error messages
/// for all hosts and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// It also makes <see cref="BranchAsync"/> from <see cref="ApplyAsync"/> and <see cref="TakeAsync"/>.
/// A subclass does only the hypervisor work in the "Core" methods.
/// </summary>
public abstract class SnapshotServiceBase : ISnapshotService
{
    /// <summary>The maximum length of a checkpoint name. Hyper-V refuses longer names.</summary>
    public const int MaxNameLength = 100;

    /// <inheritdoc />
    public Task<VmSnapshotList> GetSnapshotsAsync(string vmId, CancellationToken cancellationToken = default)
    {
        string vm = RequireGuid(vmId, "virtual machine");
        return RunAsync(() => GetSnapshotsCoreAsync(vm, cancellationToken), "read the snapshots");
    }

    /// <inheritdoc />
    public Task<string> TakeAsync(string vmId, string name, string notes, CancellationToken cancellationToken = default)
    {
        string vm = RequireGuid(vmId, "virtual machine");
        string cleanName = ValidateName(name);
        return RunAsync(() => TakeCoreAsync(vm, cleanName, notes ?? string.Empty, cancellationToken), "take the snapshot");
    }

    /// <inheritdoc />
    public Task ApplyAsync(string vmId, string snapshotId, CancellationToken cancellationToken = default)
    {
        string vm = RequireGuid(vmId, "virtual machine");
        string snapshot = RequireGuid(snapshotId, "snapshot");
        return RunAsync(() => ApplyCoreAsync(vm, snapshot, cancellationToken), "go to the snapshot");
    }

    /// <inheritdoc />
    public async Task<string> BranchAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken = default)
    {
        // Check the name before the apply, so that a bad name does not lose the current state.
        ValidateName(name);
        await ApplyAsync(vmId, snapshotId, cancellationToken);
        return await TakeAsync(vmId, name, notes, cancellationToken);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken = default)
    {
        string vm = RequireGuid(vmId, "virtual machine");
        string snapshot = RequireGuid(snapshotId, "snapshot");
        return RunAsync(() => DeleteCoreAsync(vm, snapshot, includeChildren, cancellationToken), "delete the snapshot");
    }

    /// <inheritdoc />
    public Task UpdateAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken = default)
    {
        string vm = RequireGuid(vmId, "virtual machine");
        string snapshot = RequireGuid(snapshotId, "snapshot");
        string cleanName = ValidateName(name);
        return RunAsync(() => UpdateCoreAsync(vm, snapshot, cleanName, notes ?? string.Empty, cancellationToken), "change the snapshot");
    }

    /// <inheritdoc />
    public async Task<VmThumbnail?> GetThumbnailAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(vmId, out _) || !Guid.TryParse(snapshotId, out _) || width <= 0 || height <= 0)
        {
            return null;
        }

        try
        {
            return await GetThumbnailCoreAsync(vmId, snapshotId, width, height, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A missing picture is not an error for the user.
            return null;
        }
    }

    /// <summary>
    /// Checks a checkpoint name and removes the spaces at the start and at the end.
    /// </summary>
    /// <param name="name">The name that the user typed.</param>
    /// <returns>The name without the spaces at the start and at the end.</returns>
    /// <exception cref="HyperVServiceException">The name is empty or too long.</exception>
    public static string ValidateName(string? name)
    {
        string clean = name?.Trim() ?? string.Empty;
        if (clean.Length == 0)
        {
            throw new HyperVServiceException("Type a name for the snapshot.");
        }

        if (clean.Length > MaxNameLength)
        {
            throw new HyperVServiceException($"The snapshot name is too long. Use {MaxNameLength} characters or fewer.");
        }

        return clean;
    }

    /// <summary>Reads the checkpoints. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The checkpoints.</returns>
    protected abstract Task<VmSnapshotList> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>Makes a checkpoint. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="name">The checkpoint name, without spaces at the start and at the end.</param>
    /// <param name="notes">The description.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The GUID of the new checkpoint.</returns>
    protected abstract Task<string> TakeCoreAsync(string vmId, string name, string notes, CancellationToken cancellationToken);

    /// <summary>Goes to a checkpoint. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="snapshotId">The checkpoint GUID, in upper case.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    protected abstract Task ApplyCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken);

    /// <summary>Deletes a checkpoint. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="snapshotId">The checkpoint GUID, in upper case.</param>
    /// <param name="includeChildren">True to also delete the checkpoints below it.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    protected abstract Task DeleteCoreAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken);

    /// <summary>Changes the name and the description. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID, in upper case.</param>
    /// <param name="snapshotId">The checkpoint GUID, in upper case.</param>
    /// <param name="name">The new name, without spaces at the start and at the end.</param>
    /// <param name="notes">The new description.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    protected abstract Task UpdateCoreAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken);

    /// <summary>Gets the picture of a checkpoint. The arguments are correct.</summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The picture, or null.</returns>
    protected abstract Task<VmThumbnail?> GetThumbnailCoreAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken);

    /// <summary>
    /// Checks that a value is a GUID and gives it in upper case.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="what">The name of the object for the error message.</param>
    /// <returns>The GUID in upper case.</returns>
    /// <exception cref="HyperVServiceException">The value is not a GUID.</exception>
    private static string RequireGuid(string? value, string what) =>
        Guid.TryParse(value, out Guid guid)
            ? guid.ToString().ToUpperInvariant()
            : throw new HyperVServiceException($"Select a {what}.");

    /// <summary>
    /// Runs an operation without a result and changes unexpected errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="what">The operation text for the error message, for example "delete the snapshot".</param>
    /// <returns>A task that completes when the operation is done.</returns>
    private static Task RunAsync(Func<Task> operation, string what) =>
        RunAsync(async () => { await operation(); return true; }, what);

    /// <summary>
    /// Runs an operation and changes unexpected errors to <see cref="HyperVServiceException"/>.
    /// A stop request and a <see cref="HyperVServiceException"/> go to the caller without a change.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <param name="what">The operation text for the error message, for example "delete the snapshot".</param>
    /// <returns>The result of the operation.</returns>
    private static async Task<T> RunAsync<T>(Func<Task<T>> operation, string what)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex) when (ex is not HyperVServiceException and not OperationCanceledException)
        {
            throw new HyperVServiceException($"Cannot {what}: {ex.Message}", ex);
        }
    }
}
