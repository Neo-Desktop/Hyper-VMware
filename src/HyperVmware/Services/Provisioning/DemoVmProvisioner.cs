using System.IO;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;

namespace HyperVmware.Services.Provisioning;

/// <summary>
/// Makes sample virtual machines for demo mode. Each step waits a short time, so that the progress page shows.
/// The new virtual machines show in the list of <see cref="DemoHyperVService"/>.
/// </summary>
public sealed class DemoVmProvisioner : VmProvisionerBase
{
    private static readonly TimeSpan StepTime = TimeSpan.FromMilliseconds(400);
    private readonly Dictionary<string, NewVmPlan> _pending = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public override Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProvisioningDefaults(
            @"C:\ProgramData\Microsoft\Windows\Hyper-V",
            new[] { "Default Switch", "External LAN", "Lab Private" },
            "Default Switch",
            new HostPlatform(26100, Environment.ProcessorCount),
            TpmSupported: true));

    /// <inheritdoc />
    /// <remarks>Demo mode reads the real file on this computer, so that the detection works without Hyper-V.</remarks>
    protected override Stream OpenHostFile(string hostPath) => File.OpenRead(hostPath);

    /// <inheritdoc />
    protected override Task WriteHostFileAsync(string hostPath, byte[] data, CancellationToken cancellationToken) => Step(cancellationToken);

    /// <inheritdoc />
    protected override Task EnsureHostFolderAsync(string hostPath, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    protected override Task DeleteHostFileAsync(string hostPath, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    protected override async Task<string> DefineSystemAsync(NewVmPlan plan, CancellationToken cancellationToken)
    {
        await Step(cancellationToken);
        string id = Guid.NewGuid().ToString().ToUpperInvariant();
        lock (_pending)
        {
            _pending[id] = plan;
        }

        return id;
    }

    /// <inheritdoc />
    protected override Task SetComputeAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken) => Step(cancellationToken);

    /// <inheritdoc />
    protected override Task AddTpmAsync(string vmId, CancellationToken cancellationToken) => Step(cancellationToken);

    /// <inheritdoc />
    protected override Task CreateDiskAsync(string path, long sizeBytes, CancellationToken cancellationToken) => Step(cancellationToken);

    /// <inheritdoc />
    protected override Task AttachStorageAsync(string vmId, NewVmPlan plan, string? answerIsoPath, CancellationToken cancellationToken) => Step(cancellationToken);

    /// <inheritdoc />
    protected override Task ConnectNetworkAsync(string vmId, PlannedNetworkAdapter adapter, CancellationToken cancellationToken) => Step(cancellationToken);

    /// <inheritdoc />
    /// <remarks>Demo mode adds the virtual machine to the demo list at this step.</remarks>
    protected override async Task SetBootOrderAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken)
    {
        await Step(cancellationToken);
        DemoHyperVService.AddMachine(ToModel(vmId, plan, VmState.Off));
    }

    /// <inheritdoc />
    protected override async Task StartAsync(string vmId, CancellationToken cancellationToken)
    {
        await Step(cancellationToken);
        NewVmPlan plan;
        lock (_pending)
        {
            plan = _pending[vmId];
        }

        DemoHyperVService.AddMachine(ToModel(vmId, plan, VmState.Running));
    }

    /// <inheritdoc />
    protected override Task TypeTextAsync(string vmId, string text, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    protected override Task PressKeyAsync(string vmId, ushort virtualKey, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    protected override Task DeleteSystemAsync(string vmId, CancellationToken cancellationToken)
    {
        DemoHyperVService.RemoveMachine(vmId);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>Demo mode does not wait for the boot command. The installer does not run.</remarks>
    protected override Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Waits for one demo step.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <returns>A task that completes after the step time.</returns>
    private static Task Step(CancellationToken cancellationToken) => Task.Delay(StepTime, cancellationToken);

    /// <summary>
    /// Makes the list data of a new demo virtual machine.
    /// </summary>
    /// <param name="id">The GUID.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="state">The power state.</param>
    /// <returns>The virtual machine data.</returns>
    private static VirtualMachine ToModel(string id, NewVmPlan plan, VmState state) => new()
    {
        Id = id,
        Name = plan.Name,
        State = state,
        ProcessorCount = plan.Processors,
        MemoryMB = plan.MemoryMB,
        DynamicMemory = plan.DynamicMemory,
        Generation = plan.Generation,
        ConfigurationVersion = "12.0",
        Notes = plan.Notes,
        Health = "OK",
    };
}
