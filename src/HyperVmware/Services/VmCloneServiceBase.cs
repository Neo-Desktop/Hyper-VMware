using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// The base class of the clone services. It checks the settings, selects the source plan,
/// and gives the names of the snapshots that a clone makes. <see cref="HostOperationServiceBase"/> sends the
/// first and the last progress values and changes unexpected errors to <see cref="HyperVServiceException"/>.
/// A subclass does only the hypervisor work.
/// </summary>
public abstract class VmCloneServiceBase : HostOperationServiceBase, IVmCloneService
{
    /// <summary>The longest display name that Hyper-V accepts for a virtual machine.</summary>
    public const int MaxNameLength = 100;

    /// <inheritdoc />
    public Task<IReadOnlyList<VmSnapshotInfo>> GetSnapshotsAsync(string vmId, CancellationToken cancellationToken = default)
    {
        RequireVmId(vmId);
        return RunAsync(() => GetSnapshotsCoreAsync(vmId, cancellationToken), "snapshot read");
    }

    /// <inheritdoc />
    public Task<VmCloneResult> CloneAsync(
        string vmId,
        bool isOff,
        VmCloneOptions options,
        IProgress<VmTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateClone(vmId, options);
        CloneSourcePlan plan = PlanSource(options, isOff);
        return RunWithProgressAsync(() => CloneCoreAsync(vmId, options, plan, progress, cancellationToken), "clone", progress);
    }

    /// <summary>
    /// Checks the clone settings. Gives an error with a clear message when a value is not correct.
    /// </summary>
    /// <param name="vmId">The unique ID of the source virtual machine.</param>
    /// <param name="options">The clone settings.</param>
    /// <exception cref="HyperVServiceException">A value is not correct.</exception>
    public static void ValidateClone(string vmId, VmCloneOptions options)
    {
        RequireVmId(vmId);

        string name = options.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new HyperVServiceException("Type a name for the clone.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new HyperVServiceException($"The name of the clone must have {MaxNameLength} characters or fewer.");
        }

        // The name is also the default folder name, so it must be a correct file name.
        if (!IsValidFileName(name))
        {
            throw new HyperVServiceException("The name of the clone must not have these characters: < > : \" / \\ | ? *");
        }

        RequireRootedPath(options.DestinationFolder, "location of the clone");

        if (options.SnapshotId is { } snapshot && string.IsNullOrWhiteSpace(snapshot))
        {
            throw new HyperVServiceException("Select a snapshot to clone.");
        }
    }

    /// <summary>
    /// Selects how the clone gets a stable source for the disks.
    /// A linked clone always needs a snapshot, because the parent disk must not change.
    /// A full clone of a running virtual machine uses a temporary snapshot, because the disks are in use.
    /// </summary>
    /// <param name="options">The clone settings.</param>
    /// <param name="isOff">True when the source virtual machine is off.</param>
    /// <returns>The source plan.</returns>
    public static CloneSourcePlan PlanSource(VmCloneOptions options, bool isOff)
    {
        if (!options.FromCurrentState)
        {
            return CloneSourcePlan.ExistingSnapshot;
        }

        if (options.Type == VmCloneType.Linked)
        {
            return CloneSourcePlan.NewSnapshotKept;
        }

        return isOff ? CloneSourcePlan.CurrentDisks : CloneSourcePlan.TemporarySnapshot;
    }

    /// <summary>
    /// Gives the name of the snapshot that a clone makes, for example "Linked clone: Web02".
    /// The name tells the user why the snapshot is there and that it must stay.
    /// </summary>
    /// <param name="plan">The source plan.</param>
    /// <param name="cloneName">The name of the clone.</param>
    /// <returns>The snapshot name, or null when the plan makes no snapshot.</returns>
    public static string? SnapshotNameFor(CloneSourcePlan plan, string cloneName) => plan switch
    {
        CloneSourcePlan.NewSnapshotKept => $"Linked clone: {cloneName.Trim()}",
        CloneSourcePlan.TemporarySnapshot => $"Temporary for clone: {cloneName.Trim()}",
        _ => null,
    };

    /// <summary>
    /// Sorts snapshots so that each parent comes before its children, oldest first in each level,
    /// and gives the depth of each snapshot in the tree. The clone wizard uses the depth to indent the names.
    /// </summary>
    /// <param name="snapshots">The snapshots in any order.</param>
    /// <returns>The snapshots in tree order, each with its depth (0 for a root).</returns>
    public static IReadOnlyList<(VmSnapshotInfo Snapshot, int Depth)> TreeOrder(IEnumerable<VmSnapshotInfo> snapshots)
    {
        List<VmSnapshotInfo> all = snapshots.ToList();
        var ids = new HashSet<string>(all.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        ILookup<string, VmSnapshotInfo> children = all
            .Where(s => s.ParentId is not null && ids.Contains(s.ParentId))
            .ToLookup(s => s.ParentId!, StringComparer.OrdinalIgnoreCase);

        var result = new List<(VmSnapshotInfo, int)>(all.Count);
        var stack = new Stack<(VmSnapshotInfo Snapshot, int Depth)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // A snapshot whose parent is not in the list is a root.
        foreach (VmSnapshotInfo root in all.Where(s => s.ParentId is null || !ids.Contains(s.ParentId)).OrderByDescending(s => s.Created))
        {
            stack.Push((root, 0));
        }

        while (stack.Count > 0)
        {
            (VmSnapshotInfo current, int depth) = stack.Pop();

            // A loop in the parent links is not possible on a correct host. Do not follow it.
            if (!visited.Add(current.Id))
            {
                continue;
            }

            result.Add((current, depth));
            foreach (VmSnapshotInfo child in children[current.Id].OrderByDescending(s => s.Created))
            {
                stack.Push((child, depth + 1));
            }
        }

        return result;
    }

    /// <summary>
    /// Reads the snapshots of a virtual machine. The ID is correct when this method is called.
    /// </summary>
    /// <param name="vmId">The unique ID of the virtual machine.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The snapshots, oldest first.</returns>
    protected abstract Task<IReadOnlyList<VmSnapshotInfo>> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the clone. The settings are correct when this method is called.
    /// </summary>
    /// <param name="vmId">The unique ID of the source virtual machine.</param>
    /// <param name="options">The clone settings.</param>
    /// <param name="plan">How to get a stable source for the disks.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result of the clone.</returns>
    protected abstract Task<VmCloneResult> CloneCoreAsync(
        string vmId,
        VmCloneOptions options,
        CloneSourcePlan plan,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken);

    /// <summary>
    /// Makes sure that a value is a virtual machine GUID.
    /// </summary>
    /// <param name="vmId">The value to check.</param>
    /// <exception cref="HyperVServiceException">The value is not a GUID.</exception>
    private static void RequireVmId(string vmId)
    {
        if (!Guid.TryParse(vmId, out _))
        {
            throw new HyperVServiceException("Select a virtual machine to clone.");
        }
    }
}
