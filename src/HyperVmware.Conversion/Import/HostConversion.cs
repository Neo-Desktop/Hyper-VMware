namespace HyperVmware.Conversion.Import;

/// <summary>
/// The progress of an import or an export.
/// </summary>
/// <param name="Percent">The percent complete, from 0 to 100.</param>
/// <param name="Step">The text of the step that runs, for example "Converting disk 1 of 2 (web01.vmdk)".</param>
public readonly record struct ConversionProgress(int Percent, string Step);

/// <summary>
/// The base class of the operations that make files on the host: <see cref="ForeignVmImporter"/> and <see cref="Export.OvfExporter"/>.
/// It has the file access, the clean-up after an error and the progress of a step.
/// </summary>
public abstract class HostConversion
{
    /// <summary>
    /// Makes the operation.
    /// </summary>
    /// <param name="files">Opens the files on the host.</param>
    protected HostConversion(HostFileMap files)
    {
        Files = files;
    }

    /// <summary>Opens the files on the host.</summary>
    protected HostFileMap Files { get; }

    /// <summary>
    /// Deletes a file that the operation made. The clean-up after an error uses this method.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    protected virtual void DeleteFile(string hostPath) => Files.Delete(hostPath);

    /// <summary>
    /// Deletes the files of a failed operation. Errors are ignored, so that the user sees the first error.
    /// </summary>
    /// <param name="paths">The files.</param>
    protected void DeleteFiles(IEnumerable<string> paths)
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
    /// Gives each disk its range of the progress bar, by its size. Small disks also get a share, so that the bar moves for each disk.
    /// </summary>
    /// <param name="capacities">The disk sizes in bytes.</param>
    /// <param name="from">The percent at the start of the first disk.</param>
    /// <param name="to">The percent at the end of the last disk.</param>
    /// <returns>The start and the end of each disk, in percent.</returns>
    protected static IReadOnlyList<(int From, int To)> ShareByCapacity(IEnumerable<long> capacities, int from, int to)
    {
        long[] weights = capacities.Select(c => Math.Max(c, 1L << 30)).ToArray();
        double total = weights.Sum(w => (double)w);
        var shares = new List<(int, int)>(weights.Length);
        double start = from;
        foreach (long weight in weights)
        {
            double end = start + ((to - from) * weight / total);
            shares.Add(((int)start, (int)end));
            start = end;
        }

        return shares;
    }

    /// <summary>
    /// Changes a fraction (0 to 1) of one step to the overall percent.
    /// </summary>
    /// <param name="progress">The overall progress. Can be null.</param>
    /// <param name="from">The percent at the start of the step.</param>
    /// <param name="to">The percent at the end of the step.</param>
    /// <param name="step">The step text.</param>
    /// <returns>The progress of the step, or null.</returns>
    protected static IProgress<double>? Scale(IProgress<ConversionProgress>? progress, int from, int to, string step) =>
        progress is null ? null : new SyncProgress<double>(f => progress.Report(new ConversionProgress(from + (int)Math.Round((to - from) * Math.Clamp(f, 0, 1)), step)));

    /// <summary>
    /// A progress that calls its action on the thread of the report. The outer <see cref="Progress{T}"/> of the UI
    /// moves the reports to the UI thread, so a second change of thread is not necessary.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    protected sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
    {
        /// <inheritdoc />
        public void Report(T value) => action(value);
    }
}
