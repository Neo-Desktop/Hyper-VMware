using HyperVmware.Models;
using HyperVmware.Models.Snapshots;

namespace HyperVmware.Services.Snapshots;

/// <summary>
/// Keeps sample checkpoints in memory and changes them as Hyper-V does. Use this service to run the UI
/// on a computer that does not have Hyper-V. The host does not change.
/// Each virtual machine gets sample checkpoints the first time that the service reads it.
/// </summary>
public sealed class DemoSnapshotService : SnapshotServiceBase
{
    private readonly object _lock = new();
    private readonly Dictionary<string, VmData> _vms = new(StringComparer.OrdinalIgnoreCase);
    private readonly DemoHyperVService _pictures = new();
    private readonly TimeSpan _delay;
    private readonly bool _seed;

    /// <summary>
    /// Makes the demo service.
    /// </summary>
    /// <param name="delay">The time that each change operation waits, to look like a real host. Use zero in tests.</param>
    /// <param name="seed">True to give each virtual machine sample checkpoints. False to start with no checkpoints.</param>
    public DemoSnapshotService(TimeSpan? delay = null, bool seed = true)
    {
        _delay = delay ?? TimeSpan.FromMilliseconds(400);
        _seed = seed;
    }

    /// <inheritdoc />
    protected override Task<VmSnapshotList> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            VmData vm = Get(vmId);
            return Task.FromResult(new VmSnapshotList(vmId, vm.Snapshots.Values.ToList(), vm.CurrentId));
        }
    }

    /// <inheritdoc />
    protected override async Task<string> TakeCoreAsync(string vmId, string name, string notes, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        lock (_lock)
        {
            VmData vm = Get(vmId);
            string id = Guid.NewGuid().ToString().ToUpperInvariant();
            vm.Snapshots[id] = new VmSnapshot(id, vm.CurrentId, name, notes, DateTime.Now);
            vm.CurrentId = id;
            return id;
        }
    }

    /// <inheritdoc />
    protected override async Task ApplyCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        lock (_lock)
        {
            VmData vm = Get(vmId);
            Require(vm, snapshotId);
            vm.CurrentId = snapshotId;
        }
    }

    /// <inheritdoc />
    protected override async Task ApplyWhenOffCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken)
    {
        IReadOnlyList<VirtualMachine> machines = await _pictures.GetVirtualMachinesAsync(cancellationToken);
        if (machines.FirstOrDefault(m => m.Id.Equals(vmId, StringComparison.OrdinalIgnoreCase)) is { State: not VmState.Off })
        {
            throw NotOffError();
        }

        await ApplyCoreAsync(vmId, snapshotId, cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task DeleteCoreAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay, cancellationToken);
        lock (_lock)
        {
            VmData vm = Get(vmId);
            VmSnapshot target = Require(vm, snapshotId);

            var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { snapshotId };
            if (includeChildren)
            {
                // The checkpoints are few (Hyper-V allows 50), so a repeated scan is fast enough.
                bool added;
                do
                {
                    added = false;
                    foreach (VmSnapshot s in vm.Snapshots.Values)
                    {
                        if (s.ParentId is not null && removed.Contains(s.ParentId) && removed.Add(s.Id))
                        {
                            added = true;
                        }
                    }
                }
                while (added);
            }

            foreach (string id in removed)
            {
                vm.Snapshots.Remove(id);
            }

            // Without the children option, the children move up to the parent of the deleted checkpoint.
            foreach (VmSnapshot child in vm.Snapshots.Values.Where(s => s.ParentId is not null && removed.Contains(s.ParentId)).ToList())
            {
                vm.Snapshots[child.Id] = child with { ParentId = target.ParentId };
            }

            if (vm.CurrentId is not null && removed.Contains(vm.CurrentId))
            {
                vm.CurrentId = target.ParentId;
            }
        }
    }

    /// <inheritdoc />
    protected override async Task UpdateCoreAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken)
    {
        await Task.Delay(_delay / 4, cancellationToken);
        lock (_lock)
        {
            VmData vm = Get(vmId);
            vm.Snapshots[snapshotId] = Require(vm, snapshotId) with { Name = name, Notes = notes };
        }
    }

    /// <inheritdoc />
    protected override Task<VmThumbnail?> GetThumbnailCoreAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            Require(Get(vmId), snapshotId);
        }

        // The demo desktop color comes from the ID, so each checkpoint has a different picture.
        return _pictures.GetThumbnailAsync(snapshotId, width, height, cancellationToken);
    }

    /// <summary>
    /// Gets the data of a virtual machine. Makes it, with the sample checkpoints, the first time.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The data.</returns>
    private VmData Get(string vmId)
    {
        if (!_vms.TryGetValue(vmId, out VmData? vm))
        {
            vm = _seed ? Seed(vmId) : new VmData();
            _vms[vmId] = vm;
        }

        return vm;
    }

    /// <summary>
    /// Gets a checkpoint, or gives the error that Hyper-V gives when it does not exist.
    /// </summary>
    /// <param name="vm">The virtual machine data.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    /// <returns>The checkpoint.</returns>
    /// <exception cref="HyperVServiceException">The checkpoint does not exist.</exception>
    private static VmSnapshot Require(VmData vm, string snapshotId) =>
        vm.Snapshots.TryGetValue(snapshotId, out VmSnapshot? s)
            ? s
            : throw new HyperVServiceException("The snapshot does not exist. Another user or program possibly deleted it.");

    /// <summary>
    /// Makes sample checkpoints. The shape of the tree comes from the virtual machine ID:
    /// no checkpoints, a line of checkpoints, or a tree with two branches.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The data.</returns>
    private static VmData Seed(string vmId)
    {
        var vm = new VmData();
        int shape = vmId.Sum(c => c) % 3;
        if (shape == 0)
        {
            return vm;
        }

        DateTime now = DateTime.Now;
        string Add(string? parent, string name, string notes, double daysAgo)
        {
            string id = Guid.NewGuid().ToString().ToUpperInvariant();
            vm.Snapshots[id] = new VmSnapshot(id, parent, name, notes, now.AddDays(-daysAgo));
            return id;
        }

        string clean = Add(null, "Clean install", "Operating system installed. No updates.", 40);
        string updates = Add(clean, "Updates applied", "All updates to this date.", 21);
        vm.CurrentId = updates;

        if (shape == 2)
        {
            string tools = Add(updates, "Dev tools", "Compilers and SDKs.", 9);
            Add(clean, "Before driver test", "Branch for the beta driver test.", 30);
            vm.CurrentId = tools;
        }

        return vm;
    }

    /// <summary>
    /// The in-memory checkpoint data of one virtual machine.
    /// </summary>
    private sealed class VmData
    {
        /// <summary>The checkpoints, by GUID.</summary>
        public Dictionary<string, VmSnapshot> Snapshots { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The checkpoint that the current state comes from. Null when there is none.</summary>
        public string? CurrentId { get; set; }
    }
}
