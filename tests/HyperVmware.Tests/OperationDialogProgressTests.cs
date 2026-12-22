using HyperVmware.Models;
using HyperVmware.ViewModels;

namespace HyperVmware.Tests;

/// <summary>
/// Tests for the progress of <see cref="OperationDialogViewModelBase"/>.
/// </summary>
public class OperationDialogProgressTests
{
    /// <summary>
    /// Makes sure that a progress report that arrives after the end of the operation does not replace the result.
    /// </summary>
    [Fact]
    public void LateReport_KeepsResult()
    {
        var queue = new QueueContext();
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var vm = new ReportingDialog();

            // The operation completes at once, so its report is still in the queue.
            Assert.True(vm.StartAsync().IsCompletedSuccessfully);
            Assert.Equal(1, queue.RunAll());

            Assert.Equal(("Result", 100), (vm.StepText, vm.Percent));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>
    /// A dialog with an operation that gives one report and completes at once.
    /// </summary>
    private sealed class ReportingDialog : OperationDialogViewModelBase
    {
        /// <inheritdoc />
        public override string Title => "Test";

        /// <inheritdoc />
        public override string StartText => "Start";

        /// <inheritdoc />
        protected override bool CanStart => true;

        /// <inheritdoc />
        protected override Task<string> RunCoreAsync(IProgress<VmTransferProgress> progress, CancellationToken cancellationToken)
        {
            progress.Report(new VmTransferProgress(50, "Step"));
            return Task.FromResult("Result");
        }
    }

    /// <summary>
    /// A context that keeps the posted calls until the test runs them.
    /// </summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<Action> _calls = new();

        /// <inheritdoc />
        public override void Post(SendOrPostCallback d, object? state) => _calls.Enqueue(() => d(state));

        /// <summary>
        /// Runs the calls in the queue.
        /// </summary>
        /// <returns>The number of calls.</returns>
        public int RunAll()
        {
            int count = 0;
            for (; _calls.TryDequeue(out Action? call); count++)
            {
                call();
            }

            return count;
        }
    }
}
