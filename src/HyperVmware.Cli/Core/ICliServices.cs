using HyperVmware.Cli.Guest;
using HyperVmware.Services;
using HyperVmware.Services.Manage;
using HyperVmware.Services.Power;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Cli.Core;

/// <summary>
/// The host services that the commands use. The application uses the WMI services of Hyper-V.
/// The tests use fake services.
/// </summary>
public interface ICliServices
{
    /// <summary>Reads the list of virtual machines, their power states and their desktop pictures.</summary>
    IHyperVService Inventory { get; }

    /// <summary>Changes the power state of a virtual machine.</summary>
    IVmPowerService Power { get; }

    /// <summary>Reads and changes the checkpoints (snapshots) of a virtual machine.</summary>
    ISnapshotService Snapshots { get; }

    /// <summary>Makes clones of a virtual machine.</summary>
    IVmCloneService Clones { get; }

    /// <summary>Deletes a virtual machine.</summary>
    IVmManageService Management { get; }

    /// <summary>Copies files from the host to a guest.</summary>
    IGuestFileCopyService GuestFiles { get; }

    /// <summary>Reads the IP addresses and the display size of a guest.</summary>
    IGuestInfoService GuestInfo { get; }

    /// <summary>Runs programs in a guest and copies files from it, with a guest account.</summary>
    IGuestSessionService GuestSessions { get; }
}

/// <summary>
/// A simple set of host services.
/// </summary>
/// <param name="Inventory">The virtual machine list service.</param>
/// <param name="Power">The power service.</param>
/// <param name="Snapshots">The checkpoint service.</param>
/// <param name="Clones">The clone service.</param>
/// <param name="Management">The delete service.</param>
/// <param name="GuestFiles">The service that copies files to a guest.</param>
/// <param name="GuestInfo">The service that reads guest data.</param>
/// <param name="GuestSessions">The service that signs in to a guest.</param>
public sealed record CliServices(
    IHyperVService Inventory,
    IVmPowerService Power,
    ISnapshotService Snapshots,
    IVmCloneService Clones,
    IVmManageService Management,
    IGuestFileCopyService GuestFiles,
    IGuestInfoService GuestInfo,
    IGuestSessionService GuestSessions) : ICliServices;
