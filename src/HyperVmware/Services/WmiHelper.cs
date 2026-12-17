using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services;

/// <summary>
/// Shared WMI functions for the Hyper-V services: connect to the namespace root\virtualization\v2 and run queries.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiHelper
{
    /// <summary>The Hyper-V WMI namespace.</summary>
    public const string NamespacePath = @"root\virtualization\v2";

    /// <summary>
    /// Connects to the Hyper-V WMI namespace of a host. The connection is encrypted (packet privacy).
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="displayName">The host name to use in error messages.</param>
    /// <returns>The connected scope.</returns>
    /// <exception cref="HyperVServiceException">The connection failed. The message tells the cause.</exception>
    public static ManagementScope Connect(HostConnection connection, string displayName)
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
            return scope;
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidNamespace)
        {
            throw new HyperVServiceException(
                $"Hyper-V is not installed on {displayName}. The WMI namespace {NamespacePath} is missing.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new HyperVServiceException(
                $"Access to Hyper-V on {displayName} is denied. Run as administrator or add your account to the \"Hyper-V Administrators\" group.", ex);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException($"Cannot connect to Hyper-V on {displayName}: {ex.Message}", ex);
        }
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
    /// Runs a WQL query and gives the first result. The other results are released.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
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
    /// Gives the virtual machine GUID in upper case, ready for a WQL query, or null when the text is not a GUID.
    /// Only a GUID goes into a query, so that the query text is safe.
    /// </summary>
    /// <param name="vmId">The text to check.</param>
    /// <returns>The GUID text, or null.</returns>
    public static string? SafeGuid(string vmId)
        => Guid.TryParse(vmId, out Guid guid) ? guid.ToString().ToUpperInvariant() : null;

    /// <summary>
    /// Changes a WMI value to <see cref="ushort"/>. Gives zero when the value is null.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The number.</returns>
    public static ushort ToUInt16(object? value) => value is null ? (ushort)0 : Convert.ToUInt16(value);

    /// <summary>
    /// Changes a WMI value to <see cref="ulong"/>. Gives zero when the value is null.
    /// </summary>
    /// <param name="value">The WMI value.</param>
    /// <returns>The number.</returns>
    public static ulong ToUInt64(object? value) => value is null ? 0UL : Convert.ToUInt64(value);
}
