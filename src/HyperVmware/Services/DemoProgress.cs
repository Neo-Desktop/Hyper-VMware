using HyperVmware.Models;

namespace HyperVmware.Services;

/// <summary>
/// Sends sample progress for the demo services. The demo services use it so that the dialogs
/// show a realistic operation without Hyper-V.
/// </summary>
public static class DemoProgress
{
    /// <summary>The number of progress values in each step.</summary>
    private const int Parts = 10;

    /// <summary>
    /// Sends sample progress for each step, from 0 to 99 percent. Each step has ten parts of
    /// <paramref name="stepDelay"/> divided by ten.
    /// </summary>
    /// <param name="steps">The step texts.</param>
    /// <param name="stepDelay">The time of each step. Zero sends all values at once (unit tests).</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes after all steps.</returns>
    /// <exception cref="OperationCanceledException">The operation was stopped.</exception>
    public static async Task SimulateAsync(
        IReadOnlyList<string> steps, TimeSpan stepDelay, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        TimeSpan delay = stepDelay / Parts;

        for (int s = 0; s < steps.Count; s++)
        {
            for (int p = 0; p < Parts; p++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int percent = ((s * Parts) + p) * 99 / (steps.Count * Parts);
                progress?.Report(new VmTransferProgress(percent, steps[s]));
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }
    }
}
