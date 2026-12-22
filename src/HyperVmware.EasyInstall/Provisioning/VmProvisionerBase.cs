using HyperVmware.EasyInstall.BootCommands;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Iso;

namespace HyperVmware.EasyInstall.Provisioning;

/// <summary>
/// The base class of the provisioners. It holds the order of the creation steps, the progress reports,
/// the clean-up after an error and the boot command. A subclass gives the operations of one hypervisor back end.
/// </summary>
/// <remarks>
/// <para>The steps of <see cref="CreateAsync"/>:</para>
/// <list type="number">
/// <item>Write the Easy Install answer disc (only with Easy Install).</item>
/// <item>Define the virtual machine.</item>
/// <item>Set the memory and the processors.</item>
/// <item>Add the virtual TPM (only when the plan has one).</item>
/// <item>Make the virtual hard disk (only when the plan has no existing disks).</item>
/// <item>Attach the disks, the installer disc and the answer disc.</item>
/// <item>Add each network adapter and connect it to its switch.</item>
/// <item>Set the boot order: disk first, then DVD. The empty disk does not start, so the firmware starts the DVD.
/// After the installation the disk starts, and the installer does not start again.</item>
/// <item>Start the virtual machine (only when the plan says so).</item>
/// <item>Type the boot command (only with Easy Install).</item>
/// </list>
/// </remarks>
public abstract class VmProvisionerBase : IVmProvisioner
{
    /// <inheritdoc />
    public abstract Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public Task<GuestOsDetection?> InspectIsoAsync(string isoPath, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            try
            {
                using Stream stream = OpenHostFile(isoPath);
                IsoVolumeInfo? volume = IsoInspector.Inspect(stream);
                return volume is null ? null : GuestOsDetector.Detect(volume);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw new ProvisioningException($"Cannot read the disc image \"{isoPath}\": {ex.Message}", ex);
            }
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ProvisioningResult> CreateAsync(NewVmPlan plan, IProgress<ProvisioningProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> errors = plan.Validate();
        if (errors.Count > 0)
        {
            throw new ProvisioningException(errors[0]);
        }

        string? vmId = null;
        string? answerPath = plan.Answer is null ? null : plan.AnswerIsoPath;
        bool diskMade = false;
        bool answerMade = false;

        var steps = new List<(string Text, Func<Task> Run)>();
        if (plan.Answer is { } answer)
        {
            steps.Add(("Creating the Easy Install answer disc", async () =>
            {
                await WriteHostFileAsync(answerPath!, answer.BuildImage(), cancellationToken).ConfigureAwait(false);
                answerMade = true;
            }));
        }

        steps.Add(("Creating the virtual machine", async () => vmId = await DefineSystemAsync(plan, cancellationToken).ConfigureAwait(false)));
        steps.Add(("Setting the memory and the processors", () => SetComputeAsync(vmId!, plan, cancellationToken)));
        if (plan.VirtualTpm)
        {
            steps.Add(("Adding the virtual TPM", () => AddTpmAsync(vmId!, cancellationToken)));
        }

        if (plan.CreatesDisk)
        {
            steps.Add(("Creating the virtual hard disk", async () =>
            {
                await EnsureHostFolderAsync(HostPath.GetFolder(plan.DiskPath), cancellationToken).ConfigureAwait(false);
                await CreateDiskAsync(plan.DiskPath, plan.DiskBytes, cancellationToken).ConfigureAwait(false);
                diskMade = true;
            }));
        }

        steps.Add((plan.DiskPaths.Count > 1 ? "Attaching the disks and the DVD drives" : "Attaching the disk and the DVD drives",
            () => AttachStorageAsync(vmId!, plan, answerPath, cancellationToken)));
        foreach (PlannedNetworkAdapter adapter in plan.EffectiveNetworkAdapters)
        {
            string text = adapter.SwitchName is { } switchName
                ? $"Connecting \"{adapter.Name}\" to \"{switchName}\""
                : $"Adding \"{adapter.Name}\" (not connected)";
            steps.Add((text, () => ConnectNetworkAsync(vmId!, adapter, cancellationToken)));
        }

        steps.Add(("Setting the boot order", () => SetBootOrderAsync(vmId!, plan, cancellationToken)));
        if (plan.StartAfterCreate)
        {
            steps.Add(("Starting the virtual machine", () => StartAsync(vmId!, cancellationToken)));
        }

        bool typeBootCommand = plan.StartAfterCreate && plan.Answer is { BootCommand.IsEmpty: false };
        int total = steps.Count + (typeBootCommand ? 1 : 0);

        for (int i = 0; i < steps.Count; i++)
        {
            (string text, Func<Task> run) = steps[i];
            progress?.Report(new ProvisioningProgress(i + 1, total, text));
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await run().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await CleanUpAsync(vmId, diskMade ? plan.DiskPath : null, answerMade ? answerPath : null).ConfigureAwait(false);
                if (ex is OperationCanceledException)
                {
                    throw;
                }

                throw new ProvisioningException($"{text} failed: {ex.Message}", ex);
            }
        }

        string? warning = null;
        if (typeBootCommand)
        {
            progress?.Report(new ProvisioningProgress(total, total, "Typing the installer boot command"));
            try
            {
                await RunBootCommandAsync(vmId!, plan.Answer!.BootCommand, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The virtual machine exists and runs. The user can start the installation in the console.
                warning = $"The virtual machine started, but the installer boot command failed: {ex.Message} "
                    + $"Open the console and type the command: {plan.Answer!.BootCommand.Source}";
            }
        }

        return new ProvisioningResult(vmId!, warning);
    }

    /// <summary>
    /// Types a boot command into the console of a running virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when all the keys are typed.</returns>
    public async Task RunBootCommandAsync(string vmId, BootCommand command, CancellationToken cancellationToken = default)
    {
        foreach (BootStep step in command.Steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (step.Kind)
            {
                case BootStepKind.Wait:
                    await DelayAsync(step.Delay, cancellationToken).ConfigureAwait(false);
                    break;
                case BootStepKind.Key:
                    await PressKeyAsync(vmId, step.VirtualKey, cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    await TypeTextAsync(vmId, step.Text, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
    }

    /// <summary>
    /// Opens a file on the host for reading.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>A readable, seekable stream.</returns>
    protected abstract Stream OpenHostFile(string hostPath);

    /// <summary>
    /// Writes a file on the host. The method makes the missing folders.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <param name="data">The file data.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the file is written.</returns>
    protected abstract Task WriteHostFileAsync(string hostPath, byte[] data, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a folder on the host, with its missing parent folders.
    /// </summary>
    /// <param name="hostPath">The folder path on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the folder exists.</returns>
    protected abstract Task EnsureHostFolderAsync(string hostPath, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a file on the host. The clean-up after an error uses this method.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the file is deleted.</returns>
    protected abstract Task DeleteHostFileAsync(string hostPath, CancellationToken cancellationToken);

    /// <summary>
    /// Defines the virtual machine: name, generation, folders, Secure Boot and notes.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The GUID of the new virtual machine.</returns>
    protected abstract Task<string> DefineSystemAsync(NewVmPlan plan, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the memory and the number of processors.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the settings are applied.</returns>
    protected abstract Task SetComputeAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken);

    /// <summary>
    /// Adds a virtual TPM to a generation 2 virtual machine that is off. Hyper-V needs a key protector first,
    /// so the method also adds a local key protector.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the TPM is on.</returns>
    protected abstract Task AddTpmAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a dynamically expanding VHDX file.
    /// </summary>
    /// <param name="path">The path on the host.</param>
    /// <param name="sizeBytes">The maximum size in bytes.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the file exists.</returns>
    protected abstract Task CreateDiskAsync(string path, long sizeBytes, CancellationToken cancellationToken);

    /// <summary>
    /// Attaches the virtual hard disks (<see cref="NewVmPlan.DiskPaths"/>), the installer disc and the answer disc.
    /// Generation 2: one SCSI controller, disks at locations 0 to n-1, DVD at n, answer disc at n+1.
    /// Generation 1: first disk at IDE 0:0, second disk at IDE 0:1, DVD at IDE 1:0, answer disc at IDE 1:1,
    /// more disks on a SCSI controller.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="answerIsoPath">The answer disc path, or null without Easy Install.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the devices are attached.</returns>
    protected abstract Task AttachStorageAsync(string vmId, NewVmPlan plan, string? answerIsoPath, CancellationToken cancellationToken);

    /// <summary>
    /// Adds a network adapter. Connects it to its switch when the adapter has a switch.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="adapter">The adapter: switch, MAC address and name.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the adapter is added.</returns>
    protected abstract Task ConnectNetworkAsync(string vmId, PlannedNetworkAdapter adapter, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the boot order: hard disk, DVD, network.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the order is set.</returns>
    protected abstract Task SetBootOrderAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken);

    /// <summary>
    /// Starts the virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the virtual machine runs.</returns>
    protected abstract Task StartAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>
    /// Types ASCII text into the console.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the text is typed.</returns>
    protected abstract Task TypeTextAsync(string vmId, string text, CancellationToken cancellationToken);

    /// <summary>
    /// Pushes and releases one key in the console.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="virtualKey">The Windows virtual key code.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the key is typed.</returns>
    protected abstract Task PressKeyAsync(string vmId, ushort virtualKey, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a virtual machine. The clean-up after an error uses this method.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the virtual machine is deleted.</returns>
    protected abstract Task DeleteSystemAsync(string vmId, CancellationToken cancellationToken);

    /// <summary>
    /// Waits. Tests replace this method, so that a boot command does not wait.
    /// </summary>
    /// <param name="delay">The time to wait.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <returns>A task that completes after the time.</returns>
    protected virtual Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);

    /// <summary>
    /// Removes the parts of a failed creation. Errors during the clean-up are ignored,
    /// so that the user sees the first error.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID, or null when it was not defined.</param>
    /// <param name="diskPath">The disk path, or null when the disk was not made.</param>
    /// <param name="answerPath">The answer disc path, or null when it was not written.</param>
    /// <returns>A task that completes when the clean-up is done.</returns>
    private async Task CleanUpAsync(string? vmId, string? diskPath, string? answerPath)
    {
        // The clean-up must run also when the user cancelled the creation.
        CancellationToken none = CancellationToken.None;
        if (vmId is not null)
        {
            await IgnoreErrors(() => DeleteSystemAsync(vmId, none)).ConfigureAwait(false);
        }

        if (diskPath is not null)
        {
            await IgnoreErrors(() => DeleteHostFileAsync(diskPath, none)).ConfigureAwait(false);
        }

        if (answerPath is not null)
        {
            await IgnoreErrors(() => DeleteHostFileAsync(answerPath, none)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Runs an operation and ignores its errors.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task that completes when the operation ends.</returns>
    private static async Task IgnoreErrors(Func<Task> operation)
    {
        try
        {
            await operation().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The clean-up is best effort.
        }
    }
}
