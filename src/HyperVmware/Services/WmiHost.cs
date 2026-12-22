using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services;

/// <summary>
/// WMI functions that all Hyper-V services use: the connection, queries and the wait for jobs.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiHost
{
    /// <summary>The WMI namespace of Hyper-V.</summary>
    public const string NamespacePath = @"root\virtualization\v2";

    /// <summary>The return value of a Hyper-V method that started a job.</summary>
    private const uint JobStarted = 4096;

    /// <summary>The JobState value of a job that completed without errors.</summary>
    private const ushort JobCompleted = 7;

    /// <summary>The longest time to wait for a job when the caller gives no time.</summary>
    private static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(2);

    /// <summary>The time between two reads of the job state.</summary>
    private static readonly TimeSpan JobPollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Connects to the Hyper-V namespace of a host. The connection is encrypted.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="hostDisplayName">The host name for error messages.</param>
    /// <returns>The connected scope.</returns>
    /// <exception cref="HyperVServiceException">The connection failed. The message tells the cause.</exception>
    public static ManagementScope Connect(HostConnection connection, string hostDisplayName)
    {
        var options = new ConnectionOptions
        {
            Impersonation = ImpersonationLevel.Impersonate,
            Authentication = AuthenticationLevel.PacketPrivacy,
            EnablePrivileges = true,
        };

        // WMI does not accept credentials for a local connection.
        if (!connection.IsLocal && !string.IsNullOrEmpty(connection.UserName))
        {
            options.Username = connection.UserName;
            options.Password = connection.Password;
        }

        string server = connection.IsLocal ? "." : connection.Host;
        var scope = new ManagementScope($@"\\{server}\{NamespacePath}", options);

        try
        {
            scope.Connect();
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidNamespace)
        {
            throw new HyperVServiceException(
                $"Hyper-V is not installed on {hostDisplayName}. The WMI namespace {NamespacePath} is missing.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new HyperVServiceException(
                $"Access to Hyper-V on {hostDisplayName} is denied. Run as administrator or add your account to the \"Hyper-V Administrators\" group.", ex);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException($"Cannot connect to Hyper-V on {hostDisplayName}: {ex.Message}", ex);
        }

        return scope;
    }

    /// <summary>
    /// Runs a WQL query and gives the results.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results of the query.</returns>
    public static ManagementObjectCollection Query(ManagementScope scope, string wql)
    {
        var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(wql));
        return searcher.Get();
    }

    /// <summary>
    /// Gets the one Msvm_VirtualSystemManagementService of the host.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <returns>The management service.</returns>
    /// <exception cref="HyperVServiceException">The host does not have the service.</exception>
    public static ManagementObject GetManagementService(ManagementScope scope)
    {
        foreach (ManagementObject service in Query(scope, "SELECT * FROM Msvm_VirtualSystemManagementService"))
        {
            return service;
        }

        throw new HyperVServiceException("The Hyper-V management service is not available on the host.");
    }

    /// <summary>
    /// Calls a Hyper-V method and waits until its job completes.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="target">The object that has the method, for example the management service.</param>
    /// <param name="method">The method name.</param>
    /// <param name="setParameters">Sets the input parameters.</param>
    /// <param name="action">A short text for error messages, for example "Insert the disc".</param>
    /// <param name="timeout">The longest time to wait for the job. Null uses two minutes.</param>
    /// <returns>The output parameters of the method.</returns>
    /// <exception cref="HyperVServiceException">The method or its job failed.</exception>
    public static ManagementBaseObject InvokeAndWait(
        ManagementScope scope,
        ManagementObject target,
        string method,
        Action<ManagementBaseObject> setParameters,
        string action,
        TimeSpan? timeout = null)
    {
        using ManagementBaseObject input = target.GetMethodParameters(method);
        setParameters(input);
        ManagementBaseObject output = target.InvokeMethod(method, input, null);

        uint result = Convert.ToUInt32(output["ReturnValue"]);
        if (result == JobStarted)
        {
            WaitForJob(scope, (string)output["Job"], action, timeout ?? JobTimeout);
        }
        else if (result != 0)
        {
            throw new HyperVServiceException($"{action} failed. Hyper-V gave the error code {result}.");
        }

        return output;
    }

    /// <summary>
    /// Gets the default settings for a resource type, for example a DVD drive. Use them as a template for a new resource.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="resourceSubType">The resource subtype, for example "Microsoft:Hyper-V:Synthetic DVD Drive".</param>
    /// <returns>A copy of the default settings.</returns>
    /// <exception cref="HyperVServiceException">The host does not have this resource type.</exception>
    public static ManagementObject GetDefaultSettings(ManagementScope scope, string resourceSubType)
    {
        string wql = $"SELECT * FROM Msvm_AllocationCapabilities WHERE ResourceSubType = '{resourceSubType}'";
        foreach (ManagementObject capabilities in Query(scope, wql))
        {
            using (capabilities)
            {
                foreach (ManagementObject link in capabilities.GetRelationships("Msvm_SettingsDefineCapabilities"))
                {
                    // ValueRole 0 marks the default settings.
                    if (Convert.ToUInt16(link["ValueRole"]) == 0)
                    {
                        var settings = new ManagementObject(scope, new ManagementPath((string)link["PartComponent"]), null);
                        settings.Get();
                        return settings;
                    }
                }
            }
        }

        throw new HyperVServiceException($"The host does not have default settings for \"{resourceSubType}\".");
    }

    /// <summary>
    /// Gives a key that identifies a WMI object path. The key does not contain the server name, so
    /// paths from different queries can be compared.
    /// </summary>
    /// <param name="path">A full or relative WMI object path.</param>
    /// <returns>The relative path in uppercase. Compare keys with ordinal comparison.</returns>
    public static string PathKey(string path) => new ManagementPath(path).RelativePath.ToUpperInvariant();

    /// <summary>
    /// Waits until a Hyper-V job completes.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="jobPath">The path of the Msvm_ConcreteJob.</param>
    /// <param name="action">A short text for error messages.</param>
    /// <param name="timeout">The longest time to wait.</param>
    /// <exception cref="HyperVServiceException">The job failed or did not complete in time.</exception>
    private static void WaitForJob(ManagementScope scope, string jobPath, string action, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            using var job = new ManagementObject(scope, new ManagementPath(jobPath), null);
            job.Get();
            ushort state = Convert.ToUInt16(job["JobState"]);
            if (state == JobCompleted)
            {
                return;
            }

            if (state > JobCompleted)
            {
                string detail = job["ErrorDescription"] as string ?? $"job state {state}";
                throw new HyperVServiceException($"{action} failed: {detail}");
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new HyperVServiceException($"{action} did not complete in {timeout.TotalMinutes:0} minutes.");
            }

            Thread.Sleep(JobPollInterval);
        }
    }

    /// <summary>
    /// Gives the virtual machine GUID in upper case, ready for a WQL query, or null when the text is not a GUID.
    /// Only a GUID goes into a query, so that the query text is safe.
    /// </summary>
    /// <param name="vmId">The text to check.</param>
    /// <returns>The GUID text, or null.</returns>
    public static string? SafeGuid(string vmId)
        => Guid.TryParse(vmId, out Guid guid) ? guid.ToString().ToUpperInvariant() : null;

    /// <summary>
    /// Changes a WMI value to <see cref="ulong"/>. Gives zero when the value is null.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The number.</returns>
    public static ulong ToUInt64(object? value) => value is null ? 0UL : Convert.ToUInt64(value);
}
