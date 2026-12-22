using HyperVmware.Conversion.Export;
using HyperVmware.Conversion.Import;
using HyperVmware.Services;
using HyperVmware.Services.OvfExport;
using HyperVmware.Services.Provisioning;
using HyperVmware.Services.Settings;
using HyperVmware.ViewModels;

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
            : new ForeignVmImporter(VmProvisionerFactory.Create(connection), FilesOf(connection));

    /// <summary>
    /// Makes the view model of the Export to OVF dialog. For a remote host the exporter reads and writes the files through
    /// the administrative shares. With --demo, the exporter is <see cref="DemoOvfExporter"/>, which does not write files.
    /// </summary>
    /// <param name="connection">The host of the virtual machine.</param>
    /// <param name="settings">Reads the settings of the virtual machine.</param>
    /// <param name="vm">The virtual machine.</param>
    /// <returns>The view model.</returns>
    public static OvfExportDialogViewModel CreateOvfExportDialog(HostConnection connection, IVmSettingsService settings, VmItemViewModel vm)
    {
        HostFileMap files = FilesOf(connection);
        return new OvfExportDialogViewModel(
            IsDemo ? new DemoOvfExporter() : new OvfExporter(files),
            async token => ExportMachineMapper.Map(await settings.GetSettingsAsync(vm.Id, token), files),
            vm.Name)
        {
            CanBrowse = connection.IsLocal,
        };
    }

    /// <summary>
    /// Gives the access to the files of a host: directly for this computer, or through the administrative shares.
    /// </summary>
    /// <param name="connection">The host.</param>
    /// <returns>The file access.</returns>
    private static HostFileMap FilesOf(HostConnection connection) => new(connection.IsLocal ? null : connection.Host);

    /// <summary>True when the application started with --demo.</summary>
    private static bool IsDemo =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
}
