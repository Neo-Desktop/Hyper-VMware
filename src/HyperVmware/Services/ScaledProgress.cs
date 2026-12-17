using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Changes the progress of one part of an operation (0 to 100 percent) to its range in the full operation.
/// For example, the clone service runs the import steps from 12 to 95 percent.
/// </summary>
public sealed class ScaledProgress : IProgress<VmTransferProgress>
{
    private readonly IProgress<VmTransferProgress>? _inner;
    private readonly int _from;
    private readonly int _to;

    /// <summary>
    /// Makes the scaled progress.
    /// </summary>
    /// <param name="inner">Gets the scaled values. Can be null; then the values are ignored.</param>
    /// <param name="from">The full-operation percent for 0 percent of the part.</param>
    /// <param name="to">The full-operation percent for 100 percent of the part.</param>
    public ScaledProgress(IProgress<VmTransferProgress>? inner, int from, int to)
    {
        _inner = inner;
        _from = from;
        _to = to;
    }

    /// <summary>
    /// Sends the value to the inner progress with the percent in the range of the part.
    /// </summary>
    /// <param name="value">The value of the part.</param>
    public void Report(VmTransferProgress value) =>
        _inner?.Report(value with { Percent = _from + ((_to - _from) * Math.Clamp(value.Percent, 0, 100) / 100) });
}
