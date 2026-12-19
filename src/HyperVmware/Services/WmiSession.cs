using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services;

/// <summary>
/// Opens WMI scopes on a Hyper-V host and gives helper methods for queries and method calls.
/// Services that use WMI hold one session. The session uses the same options for each namespace.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiSession
{
    /// <summary>The Hyper-V WMI namespace.</summary>
    public const string VirtualizationNamespace = @"root\virtualization\v2";

    /// <summary>The namespace of the Windows network classes, for example MSFT_NetNat.</summary>
    public const string StandardCimNamespace = @"root\StandardCimv2";

    /// <summary>The return value of a Hyper-V method that started an asynchronous job.</summary>
    private const uint JobStarted = 4096;

    /// <summary>The CIM job state "Completed". Higher values are failures.</summary>
    private const ushort JobCompleted = 7;

    private static readonly TimeSpan JobPollInterval = TimeSpan.FromMilliseconds(150);

    private readonly HostConnection _connection;

    /// <summary>
    /// Makes a new session for one host. The session does not connect until <see cref="Connect"/> is called.
    /// </summary>
    /// <param name="connection">The host and the credentials to use.</param>
    public WmiSession(HostConnection connection)
    {
        _connection = connection;
    }

    /// <summary>The display name of the host.</summary>
    public string HostDisplayName => _connection.IsLocal ? Environment.MachineName : _connection.Host;

    /// <summary>
    /// Connects to one WMI namespace on the host. The method changes WMI errors to <see cref="HyperVServiceException"/>.
    /// </summary>
    /// <param name="namespacePath">The namespace, for example <see cref="VirtualizationNamespace"/>.</param>
    /// <returns>The connected scope.</returns>
    /// <exception cref="HyperVServiceException">The connection failed.</exception>
    public ManagementScope Connect(string namespacePath)
    {
        var options = new ConnectionOptions
        {
            Impersonation = ImpersonationLevel.Impersonate,
            Authentication = AuthenticationLevel.PacketPrivacy,
            EnablePrivileges = true,
        };

        // WMI does not accept credentials for a local connection.
        if (!_connection.IsLocal && !string.IsNullOrEmpty(_connection.UserName))
        {
            options.Username = _connection.UserName;
            options.Password = _connection.Password;
        }

        string server = _connection.IsLocal ? "." : _connection.Host;
        var scope = new ManagementScope($@"\\{server}\{namespacePath}", options);

        try
        {
            scope.Connect();
            return scope;
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidNamespace)
        {
            throw new HyperVServiceException(
                $"The WMI namespace {namespacePath} is missing on {HostDisplayName}. Make sure that Hyper-V is installed.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new HyperVServiceException(
                $"Access to {namespacePath} on {HostDisplayName} is denied. Run as administrator or add your account to the \"Hyper-V Administrators\" group.", ex);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException($"Cannot connect to {namespacePath} on {HostDisplayName}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Runs an operation on a background thread and changes WMI errors to <see cref="HyperVServiceException"/>.
    /// The WMI services use this method, so that all their errors name the operation and the host.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="what">What the operation does, for the error text. For example "read the virtual switches".</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result of the operation.</returns>
    public Task<T> RunAsync<T>(string what, Func<T> operation, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            try
            {
                return operation();
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                throw new HyperVServiceException($"Cannot {what} on {HostDisplayName}: {ex.Message}", ex);
            }
        }, cancellationToken);

    /// <summary>
    /// Runs an operation without a result. See <see cref="RunAsync{T}"/>.
    /// </summary>
    /// <param name="what">What the operation does, for the error text.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the operation is done.</returns>
    public Task RunAsync(string what, Action operation, CancellationToken cancellationToken) =>
        RunAsync<bool>(what, () =>
        {
            operation();
            return true;
        }, cancellationToken);

    /// <summary>
    /// Runs a WQL query and gives the results. The caller must release each result.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results.</returns>
    public static ManagementObjectCollection Query(ManagementScope scope, string wql)
    {
        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(wql));
        return searcher.Get();
    }

    /// <summary>
    /// Runs a WQL query and gives the first result. The other results are released.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The first result, or null when there is no result.</returns>
    public static ManagementObject? First(ManagementScope scope, string wql)
    {
        ManagementObject? first = null;
        foreach (ManagementObject item in Query(scope, wql))
        {
            if (first is null)
            {
                first = item;
            }
            else
            {
                item.Dispose();
            }
        }

        return first;
    }

    /// <summary>
    /// Gives the first object that is related to a source object, or null.
    /// </summary>
    /// <param name="source">The source object.</param>
    /// <param name="relatedClass">The class of the related object.</param>
    /// <param name="association">The association class, or null for all associations.</param>
    /// <returns>The first related object, or null.</returns>
    public static ManagementObject? FirstRelated(ManagementObject source, string relatedClass, string? association = null)
    {
        ManagementObject? first = null;
        foreach (ManagementObject item in source.GetRelated(relatedClass, association, null, null, null, null, false, null))
        {
            if (first is null)
            {
                first = item;
            }
            else
            {
                item.Dispose();
            }
        }

        return first;
    }

    /// <summary>
    /// Calls a Hyper-V method and waits until its job is complete. Hyper-V methods give 0 when the
    /// operation is done, or 4096 and a job path when the operation continues in the background.
    /// </summary>
    /// <param name="target">The object that has the method, for example a management service.</param>
    /// <param name="method">The method name.</param>
    /// <param name="fill">Sets the input parameters.</param>
    /// <param name="cancellationToken">Token to stop the wait. The host operation does not stop.</param>
    /// <returns>The output parameters. The caller must release them.</returns>
    /// <exception cref="HyperVServiceException">The method or its job failed.</exception>
    public ManagementBaseObject InvokeAndWait(
        ManagementObject target,
        string method,
        Action<ManagementBaseObject> fill,
        CancellationToken cancellationToken = default)
    {
        using ManagementBaseObject input = target.GetMethodParameters(method);
        fill(input);

        ManagementBaseObject output = target.InvokeMethod(method, input, null);
        uint code = Convert.ToUInt32(output["ReturnValue"]);

        if (code == JobStarted && output["Job"] is string jobPath)
        {
            WaitForJob(target.Scope, jobPath, method, cancellationToken);
        }
        else if (code != 0)
        {
            output.Dispose();
            throw new HyperVServiceException($"{method} failed on {HostDisplayName} with code {code}.");
        }

        return output;
    }

    /// <summary>
    /// Waits until a CIM job is complete.
    /// </summary>
    /// <param name="scope">The scope of the job.</param>
    /// <param name="jobPath">The WMI path of the job.</param>
    /// <param name="method">The method name, for the error text.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <exception cref="HyperVServiceException">The job failed.</exception>
    private void WaitForJob(ManagementScope scope, string jobPath, string method, CancellationToken cancellationToken)
    {
        using var job = new ManagementObject(scope, new ManagementPath(jobPath), null);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            job.Get();
            ushort state = ToUInt16(job["JobState"]);
            if (state == JobCompleted)
            {
                return;
            }

            if (state > JobCompleted)
            {
                string detail = job["ErrorDescription"] as string ?? $"job state {state}";
                throw new HyperVServiceException($"{method} failed on {HostDisplayName}: {detail}");
            }

            Thread.Sleep(JobPollInterval);
        }
    }

    /// <summary>
    /// Makes text safe to put between single quotes in a WQL query. Backslashes and quotes get an escape character.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The escaped text.</returns>
    public static string EscapeWql(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);

    /// <summary>
    /// Changes a WMI value to <see cref="ushort"/>. Gives zero when the value is null.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The number.</returns>
    public static ushort ToUInt16(object? value) => value is null ? (ushort)0 : Convert.ToUInt16(value);

    /// <summary>
    /// Changes a WMI value to <see cref="uint"/>. Gives zero when the value is null.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The number.</returns>
    public static uint ToUInt32(object? value) => value is null ? 0u : Convert.ToUInt32(value);
}
