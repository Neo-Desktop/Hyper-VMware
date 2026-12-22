using System.Management;
using System.Runtime.Versioning;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Reads the Windows version and the number of processors of a Hyper-V host. They set the limits of a virtual machine.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiHostPlatform
{
    /// <summary>
    /// Reads the values from root\cimv2, on the same host and with the same credentials as the Hyper-V scope.
    /// </summary>
    /// <param name="hyperVScope">The connected root\virtualization\v2 scope.</param>
    /// <returns>The values, or <see cref="HostPlatform.Unknown"/> when the host does not give them.</returns>
    public static HostPlatform Read(ManagementScope hyperVScope)
    {
        try
        {
            var path = new ManagementPath { Server = hyperVScope.Path.Server, NamespacePath = WmiConnector.CimNamespace };
            var scope = new ManagementScope(path, hyperVScope.Options);
            scope.Connect();
            using ManagementObject? system = WmiObjects.First(scope, "SELECT BuildNumber FROM Win32_OperatingSystem");
            using ManagementObject? computer = WmiObjects.First(scope, "SELECT NumberOfLogicalProcessors FROM Win32_ComputerSystem");
            _ = int.TryParse(system?["BuildNumber"] as string, out int build);
            return new HostPlatform(build, computer is null ? 0 : (int)WmiObjects.ReadLong(computer, "NumberOfLogicalProcessors"));
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return HostPlatform.Unknown;
        }
    }
}
