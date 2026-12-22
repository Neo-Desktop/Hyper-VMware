using System.Security.Cryptography;
using System.Text;
using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.Conversion.Ovf;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// Exports a Hyper-V virtual machine to an OVF package (.ovf with its files, or one .ova file) for VMware and other products.
/// </summary>
/// <remarks>
/// <para>The exporter converts each disk to a stream-optimized VMDK file and calculates its hash at the same time.
/// Then it writes the descriptor and the manifest. The virtual machine and its disks do not change.</para>
/// <para>When a step fails or the user stops the export, the exporter deletes the files that it made. It never replaces a file.</para>
/// <para>Demo mode uses a subclass that replaces the file operations.</para>
/// </remarks>
public class OvfExporter : HostConversion
{
    /// <summary>The percent where the disk conversion ends.</summary>
    private const int ConvertEnd = 99;

    /// <summary>
    /// Makes the exporter.
    /// </summary>
    /// <param name="files">Opens the files on the host.</param>
    public OvfExporter(HostFileMap files)
        : base(files)
    {
    }

    /// <summary>
    /// Opens each disk of a virtual machine to make sure that all its files are good, and to read its size.
    /// </summary>
    /// <param name="machine">The virtual machine.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The virtual machine with the disk sizes.</returns>
    /// <exception cref="ConversionException">A disk cannot be opened.</exception>
    public virtual Task<ExportMachine> CheckDisksAsync(ExportMachine machine, CancellationToken cancellationToken = default) => Task.Run(
        () => machine with
        {
            Disks = machine.Disks.Select(d =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using DiskImage disk = d.Source.Open();
                return d with { CapacityBytes = disk.Capacity };
            }).ToArray(),
        },
        cancellationToken);

    /// <summary>
    /// Exports a virtual machine. The virtual machine must be off.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the export.</param>
    /// <returns>A task that completes when the package is complete.</returns>
    /// <exception cref="ConversionException">The plan is not valid, or a step failed.</exception>
    /// <exception cref="OperationCanceledException">The user stopped the export.</exception>
    public async Task ExportAsync(OvfExportPlan plan, IProgress<ConversionProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        plan.Validate();
        if (plan.TargetFiles.FirstOrDefault(Files.FileExists) is { } existing)
        {
            throw new ConversionException($"The file \"{existing}\" is already on the host. Select a different name or folder.");
        }

        try
        {
            await WritePackageAsync(plan, progress, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ConversionException))
        {
            throw new ConversionException($"The export failed: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Writes the files of the package.
    /// </summary>
    /// <param name="plan">The export. It is valid, and no target file exists.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the export.</param>
    /// <returns>A task that completes when the package is complete.</returns>
    protected virtual Task WritePackageAsync(OvfExportPlan plan, IProgress<ConversionProgress>? progress, CancellationToken cancellationToken) => Task.Run(
        () =>
        {
            OvfPackageWriter package = OvfPackageWriter.Create(plan, Files);
            try
            {
                using (package)
                {
                    WritePackage(package, plan, progress, cancellationToken);
                }
            }
            catch
            {
                DeleteFiles(package.Made);
                throw;
            }
        },
        cancellationToken);

    /// <summary>
    /// Gives the text of the step for one disk.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="index">The disk index, from 0.</param>
    /// <returns>The text, for example "Exporting disk 1 of 2 (web01.vhdx)".</returns>
    protected static string DiskStep(OvfExportPlan plan, int index) =>
        $"Exporting disk {index + 1} of {plan.Machine.Disks.Count} ({plan.Machine.Disks[index].Source.DisplayName})";

    /// <summary>
    /// Writes the disks, the descriptor and the manifest.
    /// </summary>
    /// <param name="package">The package writer.</param>
    /// <param name="plan">The export.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the export.</param>
    private static void WritePackage(OvfPackageWriter package, OvfExportPlan plan, IProgress<ConversionProgress>? progress, CancellationToken cancellationToken)
    {
        IReadOnlyList<ForeignDisk> disks = plan.Machine.Disks;
        IReadOnlyList<string> names = plan.DiskNames;

        // The largest possible numbers give the largest descriptor. All SHA-256 hashes have the same length.
        int maxDescriptor = OvfDescriptor.Create(plan, disks.Select(_ => new ExportedDisk(long.MaxValue, long.MaxValue)).ToArray()).Length;
        string emptyHash = new('0', SHA256.HashSizeInBytes * 2);
        package.Begin(maxDescriptor, Manifest(plan, emptyHash, names.Select(_ => emptyHash)).Length);

        var sizes = new List<ExportedDisk>(disks.Count);
        var hashes = new List<string>(disks.Count);
        IReadOnlyList<(int From, int To)> shares = ShareByCapacity(disks.Select(d => d.CapacityBytes), 0, ConvertEnd);
        for (int i = 0; i < disks.Count; i++)
        {
            ForeignDisk disk = disks[i];
            string name = names[i];
            string step = DiskStep(plan, i);
            progress?.Report(new ConversionProgress(shares[i].From, step));
            IProgress<double>? diskProgress = Scale(progress, shares[i].From, shares[i].To, step);

            package.WriteDisk(name, target =>
            {
                using DiskImage source = disk.Source.Open();
                using var hashed = new HashingWriteStream(target);
                var writer = new StreamOptimizedVmdkWriter { Ide = disk.Bus == ForeignBus.Ide };
                DiskConversionResult result = writer.Convert(source, name, hashed, diskProgress, cancellationToken);
                sizes.Add(new ExportedDisk(result.WrittenBytes, result.ReadBytes));
                hashes.Add(hashed.GetHash());
            });
        }

        progress?.Report(new ConversionProgress(ConvertEnd, "Writing the descriptor"));
        cancellationToken.ThrowIfCancellationRequested();
        byte[] descriptor = package.Fit(OvfDescriptor.Create(plan, sizes));
        package.Complete(descriptor, Manifest(plan, Convert.ToHexString(SHA256.HashData(descriptor)).ToLowerInvariant(), hashes));
    }

    /// <summary>
    /// Makes the manifest: a line for the descriptor and a line for each disk.
    /// </summary>
    /// <param name="plan">The export.</param>
    /// <param name="descriptorHash">The hash of the descriptor.</param>
    /// <param name="diskHashes">The hashes of the disk files.</param>
    /// <returns>The bytes of the manifest. Empty when the export has no manifest.</returns>
    private static byte[] Manifest(OvfExportPlan plan, string descriptorHash, IEnumerable<string> diskHashes) =>
        !plan.WriteManifest
            ? Array.Empty<byte>()
            : Encoding.UTF8.GetBytes(OvfManifest.Format(plan.DiskNames.Zip(diskHashes)
                .Prepend((plan.DescriptorName, descriptorHash))
                .Select(f => new ManifestEntry(HashAlgorithmName.SHA256, f.Item1, f.Item2))));
}
