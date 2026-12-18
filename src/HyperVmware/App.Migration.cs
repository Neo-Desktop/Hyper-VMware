using HyperVmware.Services;
using HyperVmware.Services.Migration;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the migration service.
/// </summary>
public partial class App
{
    /// <summary>
    /// Makes the migration service for the host that has the virtual machine. With --demo on the command line,
    /// the service is <see cref="DemoVmMigrationService"/>, which moves only the sample virtual machines.
    /// </summary>
    /// <param name="source">The host that has the virtual machine.</param>
    /// <returns>The service.</returns>
    public static IVmMigrationService CreateMigrationService(HostConnection source) =>
        IsDemo ? new DemoVmMigrationService(source) : new WmiVmMigrationService(source);
}
