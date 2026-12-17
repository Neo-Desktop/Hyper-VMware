using HyperVmware.EasyInstall.Provisioning;

namespace HyperVmware.Services.Provisioning;

/// <summary>
/// Makes the provisioner for a host: the WMI provisioner, or the demo provisioner when the
/// application runs with --demo.
/// </summary>
public static class VmProvisionerFactory
{
    /// <summary>True when the application runs in demo mode (command line option --demo).</summary>
    public static bool IsDemo { get; } =
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Makes a provisioner.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The provisioner.</returns>
    public static IVmProvisioner Create(HostConnection connection) =>
        IsDemo || !OperatingSystem.IsWindows() ? new DemoVmProvisioner() : new WmiVmProvisioner(connection);
}
