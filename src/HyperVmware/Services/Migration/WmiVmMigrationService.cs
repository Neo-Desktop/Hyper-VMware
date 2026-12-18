using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Migration;

/// <summary>
/// Moves Hyper-V virtual machines through WMI (namespace root\virtualization\v2), as Move-VM and Move-VMStorage do.
/// It uses Msvm_VirtualSystemMigrationService.MigrateVirtualSystemToHost for the move and
/// CheckVirtualSystemIsMigratableToHost for the compatibility check. All the work runs on a background thread.
/// </summary>
/// <remarks>
/// A move to a different host needs live migration on both hosts (Hyper-V Settings, Live Migrations).
/// When this application connects to the source host from a different computer, the source host must use
/// Kerberos with constrained delegation, because CredSSP works only from a session on the source host.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmMigrationService : VmMigrationServiceBase
{
    /// <summary>The class of the migration service.</summary>
    private const string MigrationServiceClass = "Msvm_VirtualSystemMigrationService";

    /// <summary>The class of the migration settings of the host.</summary>
    private const string ServiceSettingsClass = "Msvm_VirtualSystemMigrationServiceSettingData";

    private readonly WmiHostSession _session;

    /// <summary>
    /// Makes the service for one host. The service connects when it does its first operation.
    /// </summary>
    /// <param name="connection">The host that has the virtual machines, and the credentials.</param>
    public WmiVmMigrationService(HostConnection connection)
        : base(connection)
    {
        _session = new WmiHostSession(connection);
    }

    /// <inheritdoc />
    protected override Task<IReadOnlyList<string>> CheckCoreAsync(
        string vmId, VmMigrationOptions options, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<string>>(() =>
        {
            var problems = new List<string>();
            if (options.MovesHost && !IsMigrationEnabled())
            {
                problems.Add($"Live migration is off on {Source.DisplayName}. Turn it on in Hyper-V Settings, Live Migrations, on both hosts.");
            }

            using ManagementObject vm = _session.GetVirtualMachine(vmId);
            using ManagementObject service = _session.GetSingleton(MigrationServiceClass);
            try
            {
                using ManagementBaseObject result = WmiMethodRunner.Invoke(
                    service,
                    "CheckVirtualSystemIsMigratableToHost",
                    BuildInputs(vm, options),
                    "Compatibility check",
                    null,
                    0,
                    100,
                    cancellationToken);
                if (result["IsMigratable"] is false)
                {
                    problems.Add("Hyper-V cannot move the virtual machine with these settings. Make sure that the destination host accepts migrations and has a compatible processor.");
                }
            }
            catch (HyperVServiceException ex)
            {
                problems.Add(ex.Message);
            }

            return problems;
        }, cancellationToken);

    /// <inheritdoc />
    protected override Task MigrateCoreAsync(
        string vmId,
        VmState state,
        VmMigrationOptions options,
        IProgress<VmTransferProgress>? progress,
        CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            using ManagementObject vm = _session.GetVirtualMachine(vmId);
            using ManagementObject service = _session.GetSingleton(MigrationServiceClass);
            string step = options.MovesHost
                ? $"Moving the virtual machine to {options.DestinationHost!.Trim()}"
                : "Moving the files of the virtual machine";
            WmiMethodRunner.Invoke(
                service,
                "MigrateVirtualSystemToHost",
                BuildInputs(vm, options),
                step,
                progress,
                5,
                99,
                cancellationToken).Dispose();
        }, cancellationToken);

    /// <summary>
    /// Gives true when the host accepts live migrations. An older host without the settings class gives true,
    /// so that the compatibility check of Hyper-V gives the answer.
    /// </summary>
    /// <returns>True when migrations are on.</returns>
    private bool IsMigrationEnabled()
    {
        using ManagementObject? settings = _session.Query($"SELECT * FROM {ServiceSettingsClass}").Cast<ManagementObject>().FirstOrDefault();
        return settings?["EnableVirtualSystemMigration"] is not false;
    }

    /// <summary>
    /// Makes the input parameters of MigrateVirtualSystemToHost and CheckVirtualSystemIsMigratableToHost.
    /// For a move of the storage, the configuration, the snapshots and the smart paging file go to the destination folder,
    /// and each virtual hard disk goes to the "Virtual Hard Disks" subfolder (see <see cref="VmMigrationRules.PlanDiskPaths"/>).
    /// </summary>
    /// <param name="vm">The Msvm_ComputerSystem of the virtual machine.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The input parameters, by name.</returns>
    private Dictionary<string, object?> BuildInputs(ManagementObject vm, VmMigrationOptions options)
    {
        using var settingClass = new ManagementClass(_session.Scope, new ManagementPath("Msvm_VirtualSystemMigrationSettingData"), null);
        using ManagementObject setting = settingClass.CreateInstance();
        setting["MigrationType"] = (ushort)options.Scope;
        if (options.MovesStorage && options.KeepSourceFiles)
        {
            WmiHostSession.SetIfPresent(setting, "AvoidRemovingVHDs", true);
        }

        var inputs = new Dictionary<string, object?>
        {
            ["ComputerSystem"] = vm.Path.Path,

            // A move of the storage only goes to the same host.
            ["DestinationHost"] = options.MovesHost ? options.DestinationHost!.Trim() : Source.DisplayName,
            ["MigrationSettingData"] = setting.GetText(TextFormat.WmiDtd20),
        };

        if (!options.MovesStorage)
        {
            return inputs;
        }

        string folder = HostPaths.Trim(options.DestinationFolder!);
        using ManagementObject systemSettings = _session.GetSystemSettings(vm);
        systemSettings["ConfigurationDataRoot"] = folder;
        systemSettings["SnapshotDataRoot"] = folder;
        WmiHostSession.SetIfPresent(systemSettings, "SwapFileDataRoot", folder);
        inputs["NewSystemSettingData"] = systemSettings.GetText(TextFormat.WmiDtd20);

        List<ManagementObject> disks = _session.GetResourceSettings(systemSettings, "Msvm_StorageAllocationSettingData")
            .Where(d => Convert.ToUInt16(d["ResourceType"]) == WmiHostSession.LogicalDiskResourceType
                && d["HostResource"] is string[] { Length: > 0 } paths
                && !string.IsNullOrWhiteSpace(paths[0]))
            .ToList();
        try
        {
            IReadOnlyList<string> newPaths = VmMigrationRules.PlanDiskPaths(
                folder, disks.Select(d => ((string[])d["HostResource"])[0]).ToList());
            var texts = new string[disks.Count];
            for (int i = 0; i < disks.Count; i++)
            {
                disks[i]["HostResource"] = new[] { newPaths[i] };
                texts[i] = disks[i].GetText(TextFormat.WmiDtd20);
            }

            inputs["NewResourceSettingData"] = texts;
        }
        finally
        {
            foreach (ManagementObject disk in disks)
            {
                disk.Dispose();
            }
        }

        return inputs;
    }
}
