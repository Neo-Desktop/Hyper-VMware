using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Conversion.Import;

/// <summary>
/// The progress of an import.
/// </summary>
/// <param name="Percent">The percent complete, from 0 to 100.</param>
/// <param name="Step">The text of the step that runs, for example "Converting disk 1 of 2 (web01.vmdk)".</param>
public readonly record struct ImportProgress(int Percent, string Step);

/// <summary>
/// The result of an import.
/// </summary>
/// <param name="VmId">The GUID of the new virtual machine.</param>
/// <param name="Name">The name of the new virtual machine.</param>
/// <param name="Warning">A text about a step that failed after the virtual machine was made. Null when all steps were good.</param>
public sealed record ForeignImportResult(string VmId, string Name, string? Warning);

/// <summary>
/// Imports a VMware or OVF virtual machine into Hyper-V.
/// </summary>
/// <remarks>
/// <para>The steps of <see cref="ImportAsync"/>:</para>
/// <list type="number">
/// <item>Check the OVF manifest (only for a package with a manifest, when the user selects it).</item>
/// <item>Convert each disk to a dynamic VHDX file in the folder of the new virtual machine.</item>
/// <item>Make the virtual machine with the <see cref="IVmProvisioner"/> of the New Virtual Machine wizard. The plan attaches the
/// converted disks and adds the network adapters.</item>
/// </list>
/// <para>When a step fails or the user stops the import, the importer deletes the VHDX files that it made.
/// The provisioner removes the virtual machine. The source files do not change.</para>
/// <para>Demo mode uses a subclass that replaces the file operations.</para>
/// </remarks>
public class ForeignVmImporter
{
    /// <summary>The percent where the disk conversion starts and ends, and the virtual machine creation starts.</summary>
    private const int VerifyEnd = 10;

    /// <summary>The percent where the disk conversion ends.</summary>
    private const int ConvertEnd = 90;

    private readonly IVmProvisioner _provisioner;

    /// <summary>
    /// Makes the importer.
    /// </summary>
    /// <param name="provisioner">Makes the virtual machine on the host.</param>
    /// <param name="files">Opens the files on the host.</param>
    public ForeignVmImporter(IVmProvisioner provisioner, HostFileMap files)
    {
        _provisioner = provisioner;
        Files = files;
    }

    /// <summary>Opens the files on the host.</summary>
    protected HostFileMap Files { get; }

    /// <summary>
    /// Reads the host defaults: the virtual machine folder and the switches.
    /// </summary>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The defaults.</returns>
    public Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default) => _provisioner.GetDefaultsAsync(cancellationToken);

    /// <summary>
    /// Reads a source on a background thread. See <see cref="ForeignVmReader.Load"/>.
    /// </summary>
    /// <param name="hostPath">The path of the .vmx, .ovf, .ova or .vmdk file on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The virtual machine.</returns>
    /// <exception cref="ConversionException">The source cannot be read.</exception>
    public virtual Task<ForeignVm> LoadAsync(string hostPath, CancellationToken cancellationToken = default) =>
        Task.Run(() => ForeignVmReader.Load(hostPath, Files), cancellationToken);

    /// <summary>
    /// Imports a virtual machine.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the import.</param>
    /// <returns>The new virtual machine.</returns>
    /// <exception cref="ConversionException">The plan is not valid, or a step failed. The message tells which step.</exception>
    /// <exception cref="OperationCanceledException">The user stopped the import.</exception>
    public async Task<ForeignImportResult> ImportAsync(ForeignImportPlan plan, IProgress<ImportProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> errors = plan.Validate();
        if (errors.Count > 0)
        {
            throw new ConversionException(errors[0]);
        }

        foreach (DiskConversionJob job in plan.Disks)
        {
            if (Files.FileExists(job.TargetPath))
            {
                throw new ConversionException($"The file \"{job.TargetPath}\" is already on the host. Select a different name or location.");
            }
        }

        var made = new List<string>();
        try
        {
            if (plan.Settings.VerifyManifest && plan.Source.Manifest is { } manifest)
            {
                progress?.Report(new ImportProgress(1, "Checking the files against the manifest"));
                await VerifyAsync(manifest, Scale(progress, 1, VerifyEnd, "Checking the files against the manifest"), cancellationToken).ConfigureAwait(false);
            }

            await ConvertDisksAsync(plan, made, progress, cancellationToken).ConfigureAwait(false);

            var provisionProgress = progress is null ? null : new SyncProgress<ProvisioningProgress>(p =>
                progress.Report(new ImportProgress(ConvertEnd + (int)(p.Percent * (100 - ConvertEnd) / 100), p.Text)));
            ProvisioningResult result = await _provisioner.CreateAsync(plan.VmPlan, provisionProgress, cancellationToken).ConfigureAwait(false);
            return new ForeignImportResult(result.VmId, plan.VmPlan.Name, result.Warning);
        }
        catch (Exception ex)
        {
            DeleteFiles(made);
            if (ex is OperationCanceledException or ConversionException)
            {
                throw;
            }

            if (ex is ProvisioningException)
            {
                throw new ConversionException(ex.Message, ex);
            }

            throw new ConversionException($"The import failed: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Converts all disks of a plan, with a share of the progress for each disk by its size.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="made">Gets the path of each file that the conversion makes, also when the conversion fails.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the conversion.</param>
    /// <returns>A task that completes when all disks are converted.</returns>
    private async Task ConvertDisksAsync(ForeignImportPlan plan, List<string> made, IProgress<ImportProgress>? progress, CancellationToken cancellationToken)
    {
        // Small disks also get a share, so that the bar moves for each disk.
        long[] weights = plan.Disks.Select(d => Math.Max(d.Disk.CapacityBytes, 1L << 30)).ToArray();
        double total = weights.Sum();
        double start = VerifyEnd;
        for (int i = 0; i < plan.Disks.Count; i++)
        {
            DiskConversionJob job = plan.Disks[i];
            double end = start + ((ConvertEnd - VerifyEnd) * weights[i] / total);
            string step = $"Converting disk {i + 1} of {plan.Disks.Count} ({job.Disk.Source.DisplayName})";
            progress?.Report(new ImportProgress((int)start, step));
            made.Add(job.TargetPath);
            await ConvertDiskAsync(job, plan.BlockSize, Scale(progress, (int)start, (int)end, step), cancellationToken).ConfigureAwait(false);
            start = end;
        }
    }

    /// <summary>
    /// Converts one disk to a new VHDX file on the host.
    /// </summary>
    /// <param name="job">The disk and the target path.</param>
    /// <param name="blockSize">The VHDX block size.</param>
    /// <param name="progress">Gets the fraction complete, from 0 to 1. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the conversion.</param>
    /// <returns>A task that completes when the VHDX file is complete.</returns>
    /// <exception cref="ConversionException">The source cannot be read or the target cannot be written.</exception>
    protected virtual Task ConvertDiskAsync(DiskConversionJob job, long blockSize, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            try
            {
                using DiskImage source = job.Disk.Source.Open();
                using Stream target = Files.CreateNew(job.TargetPath);
                new VhdxDiskConverter { BlockSize = blockSize }.Convert(source, target, progress, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                throw new ConversionException($"Cannot convert the disk \"{job.Disk.Source.DisplayName}\" to \"{job.TargetPath}\": {ex.Message}", ex);
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Checks the files of a package against its manifest.
    /// </summary>
    /// <param name="manifest">The check.</param>
    /// <param name="progress">Gets the fraction complete. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the check.</param>
    /// <returns>A task that completes when the check is done.</returns>
    /// <exception cref="ConversionException">A file is damaged or missing.</exception>
    protected virtual Task VerifyAsync(Ovf.ManifestCheck manifest, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Task.Run(() => manifest.Verify(progress, cancellationToken), cancellationToken);

    /// <summary>
    /// Deletes a file that the import made. The clean-up after an error uses this method.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    protected virtual void DeleteFile(string hostPath) => Files.Delete(hostPath);

    /// <summary>
    /// Deletes the files of a failed import. Errors are ignored, so that the user sees the first error.
    /// </summary>
    /// <param name="paths">The files.</param>
    private void DeleteFiles(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            try
            {
                DeleteFile(path);
            }
            catch (Exception)
            {
                // The clean-up is best effort.
            }
        }
    }

    /// <summary>
    /// Changes a fraction (0 to 1) of one step to the overall percent.
    /// </summary>
    /// <param name="progress">The overall progress. Can be null.</param>
    /// <param name="from">The percent at the start of the step.</param>
    /// <param name="to">The percent at the end of the step.</param>
    /// <param name="step">The step text.</param>
    /// <returns>The progress of the step, or null.</returns>
    private static IProgress<double>? Scale(IProgress<ImportProgress>? progress, int from, int to, string step) =>
        progress is null ? null : new SyncProgress<double>(f => progress.Report(new ImportProgress(from + (int)Math.Round((to - from) * Math.Clamp(f, 0, 1)), step)));

    /// <summary>
    /// A progress that calls its action on the thread of the report. The outer <see cref="Progress{T}"/> of the UI
    /// moves the reports to the UI thread, so a second change of thread is not necessary.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    private sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
    {
        /// <inheritdoc />
        public void Report(T value) => action(value);
    }
}
