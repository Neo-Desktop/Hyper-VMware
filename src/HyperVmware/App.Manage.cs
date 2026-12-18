using HyperVmware.Services;
using HyperVmware.Services.Manage;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the rename and delete service.
/// </summary>
public partial class App
{
    /// <summary>
    /// Makes the rename and delete service for a host. With --demo on the command line, the service is
    /// <see cref="DemoVmManageService"/>, which changes only the sample list.
    /// The WMI service connects for each operation, so a cache is not necessary.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVmManageService CreateManageService(HostConnection connection) =>
        IsDemo ? new DemoVmManageService() : new WmiVmManageService(connection);
}
