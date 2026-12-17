using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Calls Hyper-V WMI methods and waits for their jobs. A Hyper-V method gives 0 when it is complete,
/// or 4096 and a Msvm_ConcreteJob reference when it continues in the background.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WmiMethodRunner
{
    private const uint Completed = 0;
    private const uint JobStarted = 4096;
    private const ushort JobStateCompleted = 7;
    private const ushort JobStateTerminate = 4;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Calls a method and waits until its job is complete. The job percent is changed to the range
    /// from <paramref name="fromPercent"/> to <paramref name="toPercent"/> before it goes to <paramref name="progress"/>.
    /// This method blocks. Call it on a background thread.
    /// </summary>
    /// <param name="target">The object or class that has the method.</param>
    /// <param name="method">The method name.</param>
    /// <param name="inputs">The input parameters, by name.</param>
    /// <param name="step">The step text for the progress and the error message.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="fromPercent">The overall percent when the job starts.</param>
    /// <param name="toPercent">The overall percent when the job is complete.</param>
    /// <param name="cancellationToken">Token to stop the job.</param>
    /// <returns>The output parameters of the method.</returns>
    /// <exception cref="HyperVServiceException">The method or its job failed.</exception>
    /// <exception cref="OperationCanceledException">The operation was stopped.</exception>
    public static ManagementBaseObject Invoke(
        ManagementObject target,
        string method,
        IReadOnlyDictionary<string, object?> inputs,
        string step,
        IProgress<VmTransferProgress>? progress,
        int fromPercent,
        int toPercent,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new VmTransferProgress(fromPercent, step));

        ManagementBaseObject inParams = target.GetMethodParameters(method);
        foreach ((string name, object? value) in inputs)
        {
            inParams[name] = value;
        }

        ManagementBaseObject outParams = target.InvokeMethod(method, inParams, null);
        uint code = Convert.ToUInt32(outParams["ReturnValue"]);

        if (code == JobStarted)
        {
            WaitForJob((string)outParams["Job"], target.Scope, step, progress, fromPercent, toPercent, cancellationToken);
        }
        else if (code != Completed)
        {
            throw new HyperVServiceException($"{step} failed: {WmiText.ReturnCodeText(code)}.");
        }

        progress?.Report(new VmTransferProgress(toPercent, step));
        return outParams;
    }

    /// <summary>
    /// Waits until a job is complete and sends its percent to <paramref name="progress"/>.
    /// When the token is cancelled, the method asks the job to stop.
    /// </summary>
    /// <param name="jobPath">The WMI path of the Msvm_ConcreteJob.</param>
    /// <param name="scope">The connected scope.</param>
    /// <param name="step">The step text for the progress and the error message.</param>
    /// <param name="progress">Gets the progress. Can be null.</param>
    /// <param name="fromPercent">The overall percent when the job starts.</param>
    /// <param name="toPercent">The overall percent when the job is complete.</param>
    /// <param name="cancellationToken">Token to stop the job.</param>
    /// <exception cref="HyperVServiceException">The job failed.</exception>
    /// <exception cref="OperationCanceledException">The operation was stopped.</exception>
    private static void WaitForJob(
        string jobPath,
        ManagementScope scope,
        string step,
        IProgress<VmTransferProgress>? progress,
        int fromPercent,
        int toPercent,
        CancellationToken cancellationToken)
    {
        using var job = new ManagementObject(scope, new ManagementPath(jobPath), null);

        while (true)
        {
            job.Get();
            ushort state = Convert.ToUInt16(job["JobState"]);

            if (state == JobStateCompleted)
            {
                return;
            }

            if (state > JobStateCompleted)
            {
                throw new HyperVServiceException($"{step} failed: {JobErrorText(job)}");
            }

            if (cancellationToken.IsCancellationRequested)
            {
                TryTerminate(job);
                cancellationToken.ThrowIfCancellationRequested();
            }

            int jobPercent = Math.Clamp(Convert.ToInt32(job["PercentComplete"] ?? 0), 0, 100);
            progress?.Report(new VmTransferProgress(fromPercent + ((toPercent - fromPercent) * jobPercent / 100), step));
            Thread.Sleep(PollInterval);
        }
    }

    /// <summary>
    /// Gets the error text of a failed job. It uses the Msvm_Error messages when the job gives them,
    /// and the ErrorDescription property when it does not.
    /// </summary>
    /// <param name="job">The failed Msvm_ConcreteJob.</param>
    /// <returns>The error text.</returns>
    private static string JobErrorText(ManagementObject job)
    {
        try
        {
            ManagementBaseObject result = job.InvokeMethod("GetErrorEx", null, null);
            IReadOnlyList<string> messages = WmiText.ReadProperty(result["Errors"] as string[], "Message");
            if (messages.Count > 0)
            {
                return string.Join(" ", messages.Distinct());
            }
        }
        catch (ManagementException)
        {
            // Older hosts do not have GetErrorEx. Use ErrorDescription.
        }

        return job["ErrorDescription"] as string ?? "Unknown error.";
    }

    /// <summary>
    /// Asks a job to stop. Errors are ignored, because some jobs cannot stop.
    /// </summary>
    /// <param name="job">The running job.</param>
    private static void TryTerminate(ManagementObject job)
    {
        try
        {
            ManagementBaseObject inParams = job.GetMethodParameters("RequestStateChange");
            inParams["RequestedState"] = JobStateTerminate;
            job.InvokeMethod("RequestStateChange", inParams, null);
        }
        catch (ManagementException)
        {
            // The job cannot stop. The caller stops waiting for it.
        }
    }
}
