using HyperVmware.Conversion.Import;
using HyperVmware.Services;
using HyperVmware.Services.Provisioning;

namespace HyperVmware;

/// <summary>
/// The part of <see cref="App"/> that makes the export and import services.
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
        IsDemo ? new DemoVmTransferService(exportSwitch: "Lab Network") : new WmiVmTransferService(connection);

    /// <summary>
    /// Makes the importer of VMware and OVF virtual machines for a host. It makes the virtual machine with the provisioner
    /// of the New Virtual Machine wizard. For a remote host it reads and writes the files through the administrative shares.
    /// With --demo, the importer is <see cref="DemoForeignVmImporter"/>, which does not change the host.
    /// </summary>
    /// <param name="connection">The connected host.</param>
    /// <returns>The importer.</returns>
    public static ForeignVmImporter CreateForeignImporter(HostConnection connection) =>
        IsDemo || !OperatingSystem.IsWindows()
            ? new DemoForeignVmImporter()
            : new ForeignVmImporter(VmProvisionerFactory.Create(connection), new HostFileMap(connection.IsLocal ? null : connection.Host));

    /// <summary>True when the application started with --demo.</summary>
    private static bool IsDemo =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
}
