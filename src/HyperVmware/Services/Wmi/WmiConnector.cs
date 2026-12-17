using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Makes WMI connections to a Hyper-V host. It uses the same options and error messages for all services.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WmiConnector
{
    /// <summary>The Hyper-V WMI namespace.</summary>
    public const string VirtualizationNamespace = @"root\virtualization\v2";

    /// <summary>The standard WMI namespace, for files and folders on the host.</summary>
    public const string CimNamespace = @"root\cimv2";

    /// <summary>
    /// Connects to one WMI namespace on a host.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    /// <param name="wmiNamespace">The namespace, for example <see cref="VirtualizationNamespace"/>.</param>
    /// <returns>The connected scope.</returns>
    /// <exception cref="HyperVServiceException">The connection failed.</exception>
    public static ManagementScope Connect(HostConnection connection, string wmiNamespace)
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
        string display = connection.IsLocal ? Environment.MachineName : connection.Host;
        var scope = new ManagementScope($@"\\{server}\{wmiNamespace}", options);

        try
        {
            scope.Connect();
            return scope;
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidNamespace)
        {
            throw new HyperVServiceException(
                $"Hyper-V is not installed on {display}. The WMI namespace {wmiNamespace} is missing.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new HyperVServiceException(
                $"Access to Hyper-V on {display} is denied. Run as administrator or add your account to the \"Hyper-V Administrators\" group.", ex);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            throw new HyperVServiceException($"Cannot connect to Hyper-V on {display}: {ex.Message}", ex);
        }
    }
}
