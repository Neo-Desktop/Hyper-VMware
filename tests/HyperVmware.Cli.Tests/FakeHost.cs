using HyperVmware.Cli.Core;
using HyperVmware.Cli.Guest;
using HyperVmware.Manage;
using HyperVmware.Models;
using HyperVmware.Models.Snapshots;
using HyperVmware.Services;
using HyperVmware.Services.Manage;
using HyperVmware.Services.Power;
using HyperVmware.Services.Snapshots;
using HyperVmware.Sharing;
using HyperVmware.Usb.Guest;

namespace HyperVmware.Cli.Tests;

/// <summary>
/// A Hyper-V host in memory for the tests. It keeps the virtual machines, their states and their checkpoints,
/// and records each operation in <see cref="Log"/>. The power and checkpoint parts use the base classes of the
/// application, so the argument checks are the real ones.
/// </summary>
internal sealed class FakeHost : ICliServices
{
    private readonly Dictionary<string, VirtualMachine> _machines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<VmSnapshot>> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _current = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes the host and its services.
    /// </summary>
    public FakeHost()
    {
        Inventory = new FakeInventory(this);
        Power = new FakePower(this);
        Snapshots = new FakeSnapshots(this);
        Clones = new FakeClones(this);
        Management = new FakeManagement(this);
        GuestFiles = new FakeGuestFiles(this);
        Guest = new FakeGuest(this);
    }

    /// <inheritdoc />
    public IHyperVService Inventory { get; }

    /// <inheritdoc />
    public IVmPowerService Power { get; }

    /// <inheritdoc />
    public ISnapshotService Snapshots { get; }

    /// <inheritdoc />
    public IVmCloneService Clones { get; }

    /// <inheritdoc />
    public IVmManageService Management { get; }

    /// <inheritdoc />
    public IGuestFileCopyService GuestFiles { get; }

    /// <inheritdoc />
    public IGuestInfoService GuestInfo => Guest;

    /// <inheritdoc />
    public IGuestSessionService GuestSessions => Guest;

    /// <summary>The fake guest: its addresses, display and programs.</summary>
    public FakeGuest Guest { get; }

    /// <summary>The desktop picture that the host gives, or null for no picture.</summary>
    public VmThumbnail? Picture { get; set; }

    /// <summary>The settings of the last clone, or null before the first clone.</summary>
    public VmCloneOptions? LastClone { get; set; }

    /// <summary>The warning that a clone gives, or null.</summary>
    public string? CloneWarning { get; set; }

    /// <summary>The result of a delete.</summary>
    public VmDeleteResult DeleteResult { get; set; } = VmDeleteResult.Empty;

    /// <summary>The last file that was copied to the guest, or null.</summary>
    public FileCopyItem? LastCopy { get; set; }

    /// <summary>The error that a copy to the guest gives, or null.</summary>
    public string? CopyError { get; set; }

    /// <summary>The operations, in order, for example "PowerOn A1B2...".</summary>
    public List<string> Log { get; } = [];

    /// <summary>The host connection that the runner gave, or null before the run.</summary>
    public HostConnection? Connection { get; set; }

    /// <summary>
    /// The number of list reads that a shut down takes before the virtual machine is off.
    /// Until then, the state is "shutting down".
    /// </summary>
    public int ShutDownReads { get; set; }

    /// <summary>When true, the guest does not stop after a shut down request.</summary>
    public bool GuestIgnoresShutDown { get; set; }

    private int _pendingShutDownReads = -1;
    private string? _pendingShutDownVm;

    /// <summary>
    /// Adds a virtual machine.
    /// </summary>
    /// <param name="name">The display name.</param>
    /// <param name="state">The power state.</param>
    /// <returns>The GUID of the virtual machine, in upper case.</returns>
    public string AddVm(string name, VmState state)
    {
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        _machines[id] = new VirtualMachine { Id = id, Name = name, State = state };
        _snapshots[id] = [];
        _current[id] = null;
        return id;
    }

    /// <summary>
    /// Adds a checkpoint below the current checkpoint and makes it the current one.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="name">The checkpoint name.</param>
    /// <param name="kind">The checkpoint type.</param>
    /// <returns>The checkpoint GUID, in upper case.</returns>
    public string AddSnapshot(string vmId, string name, SnapshotKind kind = SnapshotKind.Standard)
    {
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        List<VmSnapshot> list = _snapshots[vmId];
        list.Add(new VmSnapshot(id, _current[vmId], name, string.Empty, new DateTime(2026, 1, 1).AddMinutes(list.Count), kind));
        _current[vmId] = id;
        return id;
    }

    /// <summary>
    /// Makes a checkpoint the current one, so that the next checkpoint starts a new branch.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="snapshotId">The checkpoint GUID.</param>
    public void SetCurrent(string vmId, string snapshotId) => _current[vmId] = snapshotId;

    /// <summary>
    /// Gives the state of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The state.</returns>
    public VmState StateOf(string vmId) => _machines[vmId].State;

    /// <summary>
    /// Gives the checkpoint names of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The names, in the order that they were made.</returns>
    public IReadOnlyList<string> SnapshotNames(string vmId) => _snapshots[vmId].Select(s => s.Name).ToList();

    /// <summary>Gives the current checkpoint GUID of a virtual machine.</summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The checkpoint GUID, or null.</returns>
    public string? CurrentOf(string vmId) => _current[vmId];

    private void SetState(string vmId, VmState state) => _machines[vmId] = _machines[vmId] with { State = state };

    /// <summary>
    /// The virtual machine list of the fake host. Each read moves a pending shut down one step.
    /// </summary>
    private sealed class FakeInventory(FakeHost host) : IHyperVService
    {
        public string HostDisplayName => "fake";

        public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<VirtualMachine>> GetVirtualMachinesAsync(CancellationToken cancellationToken = default)
        {
            if (host._pendingShutDownVm is { } vm && !host.GuestIgnoresShutDown && host._pendingShutDownReads-- <= 0)
            {
                host.SetState(vm, VmState.Off);
                host._pendingShutDownVm = null;
            }

            IReadOnlyList<VirtualMachine> list = host._machines.Values.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            return Task.FromResult(list);
        }

        public Task<VmThumbnail?> GetThumbnailAsync(string vmId, int width, int height, CancellationToken cancellationToken = default)
        {
            host.Log.Add($"Picture {width}x{height}");
            return Task.FromResult(host.Picture);
        }
    }

    /// <summary>
    /// The power service of the fake host. A shut down sets the state to "shutting down"; the virtual machine
    /// turns off after <see cref="ShutDownReads"/> list reads. All other operations complete at once.
    /// </summary>
    private sealed class FakePower(FakeHost host) : VmPowerServiceBase
    {
        protected override Task ChangeStateCoreAsync(string vmId, VmPowerAction action, CancellationToken cancellationToken)
        {
            host.Log.Add($"{action} {vmId}");
            if (action == VmPowerAction.ShutDown)
            {
                host.SetState(vmId, VmState.ShuttingDown);
                host._pendingShutDownVm = vmId;
                host._pendingShutDownReads = host.ShutDownReads;
            }
            else
            {
                host.SetState(vmId, VmPowerRules.ResultState(action));
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// The checkpoint service of the fake host.
    /// </summary>
    private sealed class FakeSnapshots(FakeHost host) : SnapshotServiceBase
    {
        protected override Task<VmSnapshotList> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken) =>
            Task.FromResult(new VmSnapshotList(vmId, host._snapshots[vmId].ToList(), host._current[vmId]));

        protected override Task<string> TakeCoreAsync(string vmId, string name, string notes, CancellationToken cancellationToken)
        {
            host.Log.Add($"Take {vmId} {name}");
            return Task.FromResult(host.AddSnapshot(vmId, name));
        }

        protected override Task ApplyCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken)
        {
            host.Log.Add($"Apply {vmId} {snapshotId}");
            host._current[vmId] = snapshotId;
            host.SetState(vmId, VmState.Off);
            return Task.CompletedTask;
        }

        protected override Task ApplyWhenOffCoreAsync(string vmId, string snapshotId, CancellationToken cancellationToken) =>
            ApplyCoreAsync(vmId, snapshotId, cancellationToken);

        protected override Task DeleteCoreAsync(string vmId, string snapshotId, bool includeChildren, CancellationToken cancellationToken)
        {
            host.Log.Add($"Delete {vmId} {snapshotId} {includeChildren}");
            host._snapshots[vmId].RemoveAll(s => s.Id.Equals(snapshotId, StringComparison.OrdinalIgnoreCase));
            return Task.CompletedTask;
        }

        protected override Task UpdateCoreAsync(string vmId, string snapshotId, string name, string notes, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        protected override Task<VmThumbnail?> GetThumbnailCoreAsync(string vmId, string snapshotId, int width, int height, CancellationToken cancellationToken) =>
            Task.FromResult<VmThumbnail?>(null);
    }
}

/// <summary>
/// The clone service of the fake host. It keeps the settings of the last clone.
/// </summary>
internal sealed class FakeClones(FakeHost host) : VmCloneServiceBase
{
    protected override Task<IReadOnlyList<VmSnapshotInfo>> GetSnapshotsCoreAsync(string vmId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    protected override Task<VmCloneResult> CloneCoreAsync(
        string vmId, VmCloneOptions options, CloneSourcePlan plan, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        host.Log.Add($"Clone {vmId} {plan}");
        host.LastClone = options;
        return Task.FromResult(new VmCloneResult(options.Name, null, host.CloneWarning));
    }
}

/// <summary>
/// The delete service of the fake host.
/// </summary>
internal sealed class FakeManagement(FakeHost host) : VmManageServiceBase
{
    protected override Task<VmDeleteResult> DeleteCoreAsync(string vmId, CancellationToken cancellationToken)
    {
        host.Log.Add($"DeleteVm {vmId}");
        return Task.FromResult(host.DeleteResult);
    }

    protected override Task RenameCoreAsync(string vmId, string name, CancellationToken cancellationToken) => throw new NotSupportedException();

    protected override Task<string> UpgradeCoreAsync(string vmId, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>
/// The service of the fake host that copies files to a guest. It keeps the last file.
/// </summary>
internal sealed class FakeGuestFiles(FakeHost host) : GuestFileCopyServiceBase
{
    protected override bool EnsureGuestServices(string vmId) => false;

    protected override void CopyOne(string vmId, FileCopyItem item)
    {
        host.LastCopy = item;
        if (host.CopyError is { } error)
        {
            throw new HyperVServiceException(error);
        }
    }

    protected override string? ReadGuestOsName(string vmId) => null;
}

/// <summary>
/// A fake guest. It gives prepared addresses and program results, and records each operation in the log of the host.
/// </summary>
internal sealed class FakeGuest(FakeHost host) : IGuestInfoService, IGuestSessionService
{
    /// <summary>The addresses for each read. The last item stays for all the next reads.</summary>
    public Queue<string[]> Addresses { get; } = new();

    /// <summary>The display size, or null when the host does not know it.</summary>
    public (int Width, int Height)? DisplaySize { get; set; }

    /// <summary>The result of each program.</summary>
    public GuestProgramResult ProgramResult { get; set; } = new(0, string.Empty, string.Empty);

    /// <summary>The last program, or null.</summary>
    public GuestProgram? LastProgram { get; private set; }

    /// <summary>The account of the last operation, or null.</summary>
    public GuestCredential? LastCredential { get; private set; }

    public Task<IReadOnlyList<string>> GetAddressesAsync(string vmId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(
            Addresses.Count == 0 ? [] : Addresses.Count == 1 ? Addresses.Peek() : Addresses.Dequeue());

    public Task<(int Width, int Height)?> GetDisplaySizeAsync(string vmId, CancellationToken cancellationToken = default) =>
        Task.FromResult(DisplaySize);

    public Task<GuestProgramResult> RunProgramAsync(
        string vmId, GuestCredential credential, GuestProgram program, CancellationToken cancellationToken = default)
    {
        host.Log.Add($"Run {vmId}");
        LastCredential = credential;
        LastProgram = program;
        return Task.FromResult(ProgramResult);
    }

    public Task CopyFromGuestAsync(
        string vmId, GuestCredential credential, string guestPath, string hostPath, CancellationToken cancellationToken = default)
    {
        host.Log.Add($"CopyFrom {guestPath} {hostPath}");
        LastCredential = credential;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Runs hvrun command lines against a <see cref="FakeHost"/> and keeps the output.
/// </summary>
internal sealed class CliHarness
{
    private readonly Dictionary<string, string?> _environment = new();

    /// <summary>The fake host.</summary>
    public FakeHost Host { get; } = new();

    /// <summary>The standard output of the last run.</summary>
    public string Out { get; private set; } = string.Empty;

    /// <summary>The standard error of the last run.</summary>
    public string Error { get; private set; } = string.Empty;

    /// <summary>
    /// Sets an environment variable that the runner reads.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The value.</param>
    public void SetEnvironment(string name, string? value) => _environment[name] = value;

    /// <summary>
    /// Runs a command line.
    /// </summary>
    /// <param name="args">The arguments.</param>
    /// <returns>The exit code.</returns>
    public async Task<int> RunAsync(params string[] args)
    {
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };
        var runner = new CliRunner(
            c =>
            {
                Host.Connection = c;
                return Host;
            },
            output,
            error,
            name => _environment.GetValueOrDefault(name))
        {
            PollInterval = TimeSpan.FromMilliseconds(1),
        };

        int code = await runner.RunAsync(args, TestContext.Current.CancellationToken);
        Out = output.ToString();
        Error = error.ToString();
        return code;
    }
}
