using System.IO;
using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// The planned-system import for a clone. It names the new disks after the clone, and it gives each
/// network adapter with a static MAC address a new dynamic address, so that the clone and the source
/// can be on the same network at the same time. VMware Workstation also gives a clone new MAC addresses.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiPlannedClone : WmiPlannedImport
{
    /// <summary>The classes of the network adapter settings: synthetic and legacy (emulated).</summary>
    private static readonly string[] EthernetPortClasses =
    {
        "Msvm_SyntheticEthernetPortSettingData",
        "Msvm_EmulatedEthernetPortSettingData",
    };

    /// <summary>
    /// Makes the clone import for one configuration file.
    /// </summary>
    /// <param name="session">The host session.</param>
    /// <param name="configurationFile">The full path of the .vmcx file of the temporary export.</param>
    /// <param name="snapshotFolder">The folder of the snapshot files of the temporary export.</param>
    /// <param name="cloneName">The display name of the clone. The new disks get this name.</param>
    public WmiPlannedClone(WmiHostSession session, string configurationFile, string snapshotFolder, string cloneName)
        : base(session, configurationFile, snapshotFolder)
    {
        CloneName = cloneName;
        NewName = cloneName;
        GenerateNewId = true;
    }

    /// <summary>The display name of the clone.</summary>
    public string CloneName { get; }

    /// <inheritdoc />
    /// <remarks>The disks of a clone get the clone name, for example "Web02.vhdx" and "Web02 (2).vhdx".</remarks>
    protected override string DiskFileName(string source, int index) =>
        CloneName + WmiDiskProvisioner.NormalExtension(Path.GetExtension(source));

    /// <inheritdoc />
    /// <remarks>Each adapter with a static MAC address gets a dynamic address. Hyper-V gives the new address at the first start.</remarks>
    protected override void CustomizePlannedSystem(
        ManagementObject service, ManagementObject systemSettings, IProgress<VmTransferProgress>? progress, CancellationToken cancellationToken)
    {
        foreach (string className in EthernetPortClasses)
        {
            foreach (ManagementObject adapter in Session.GetResourceSettings(systemSettings, className))
            {
                using (adapter)
                {
                    if (adapter["StaticMacAddress"] is not true)
                    {
                        continue;
                    }

                    adapter["StaticMacAddress"] = false;
                    adapter["Address"] = string.Empty;
                    ModifyResource(service, adapter, "Giving new MAC addresses", progress, DisksLastPercent, cancellationToken);
                }
            }
        }
    }
}
