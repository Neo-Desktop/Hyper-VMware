using HyperVmware.Conversion.Import;
using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Gives the progress of the conversion library to the progress of an operation dialog.
/// The adapter calls the dialog progress on the thread of the report. The dialog progress moves the values to the UI thread.
/// </summary>
/// <param name="target">The progress of the dialog.</param>
public sealed class ConversionProgressAdapter(IProgress<VmTransferProgress> target) : IProgress<ConversionProgress>
{
    /// <inheritdoc />
    public void Report(ConversionProgress value) => target.Report(new VmTransferProgress(value.Percent, value.Step));
}
