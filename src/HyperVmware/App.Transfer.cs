using HyperVmware.Services;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the export and import service.
/// </summary>
public partial class App
{
    /// <summary>
    /// Makes the export and import service for a host. With --demo on the command line,
    /// the service is <see cref="DemoVmTransferService"/>, which does not change the host.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The service.</returns>
    public static IVmTransferService CreateTransferService(HostConnection connection) =>
        IsDemo ? new DemoVmTransferService() : new WmiVmTransferService(connection);

    /// <summary>True when the application started with --demo.</summary>
    private static bool IsDemo =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
}
