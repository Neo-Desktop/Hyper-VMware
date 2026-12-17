using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services;

/// <summary>
/// Opens and uses WMI connections to the Hyper-V namespace root\virtualization\v2.
/// All the WMI services of the application use these methods, so that the connection options
/// and the error texts are the same everywhere.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WmiScope
{
    /// <summary>The WMI namespace of Hyper-V.</summary>
    public const string NamespacePath = @"root\virtualization\v2";

    /// <summary>
    /// Connects to the Hyper-V namespace of a host.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="hostDisplayName">The host name to show in error texts.</param>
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
    /// Runs a WQL query.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results. The caller must release each item.</returns>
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
    /// <returns>The first result, or null when there are no results.</returns>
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
    /// Makes a WQL string literal. The method escapes "\" and "'".
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The literal with its quotes, for example 'Default Switch'.</returns>
    public static string Literal(string value) => "'" + value.Replace(@"\", @"\\").Replace("'", @"\'") + "'";
}
