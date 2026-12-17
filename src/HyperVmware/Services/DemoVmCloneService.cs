using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Shows a clone with sample snapshots and sample progress. It does not change files or virtual machines.
/// The application uses this service with --demo.
/// </summary>
public sealed class DemoVmCloneService : VmCloneServiceBase
{
    private readonly TimeSpan _stepDelay;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="stepDelay">The time of each sample step. Null gives 1.2 seconds. The unit tests use zero.</param>
    public DemoVmCloneService(TimeSpan? stepDelay = null)
    {
        _stepDelay = stepDelay ?? TimeSpan.FromMilliseconds(1200);
    }

    /// <inheritdoc />
    /// <remarks>Each demo virtual machine has the same small tree: a base snapshot with two branches.</remarks>
    protected override Task<IReadOnlyList<VmSnapshotInfo>> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        DateTime now = DateTime.Now;
        IReadOnlyList<VmSnapshotInfo> list = new[]
        {
            new VmSnapshotInfo("Microsoft:demo-1", "Clean install", now.AddDays(-30), null),
            new VmSnapshotInfo("Microsoft:demo-2", "Updates applied", now.AddDays(-12), "Microsoft:demo-1"),
            new VmSnapshotInfo("Microsoft:demo-3", "Before app upgrade", now.AddDays(-2), "Microsoft:demo-2"),
            new VmSnapshotInfo("Microsoft:demo-4", "Test branch", now.AddDays(-5), "Microsoft:demo-1"),
        };
        return Task.FromResult(list);
    }

    /// <inheritdoc />
    protected override async Task<VmCloneResult> CloneCoreAsync(
        string vmId,
        VmCloneOptions options,
        CloneSourcePlan plan,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var steps = new List<string>();
        if (plan is CloneSourcePlan.NewSnapshotKept or CloneSourcePlan.TemporarySnapshot)
        {
            steps.Add("Making a snapshot of the source");
        }

        steps.Add("Reading the configuration");
        steps.Add(options.Type == VmCloneType.Linked ? "Making differencing disk 1 of 1" : "Copying disk 1 of 1");
        steps.Add("Registering the virtual machine");
        if (plan == CloneSourcePlan.TemporarySnapshot)
        {
            steps.Add("Removing the temporary snapshot");
        }

        await DemoProgress.SimulateAsync(steps, _stepDelay, progress, cancellationToken);

        string name = options.Name.Trim();
        return new VmCloneResult(name, plan == CloneSourcePlan.NewSnapshotKept ? SnapshotNameFor(plan, name) : null);
    }
}
