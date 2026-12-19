using HyperVmware.Services;
using HyperVmware.Services.Power;
using HyperVmware.Services.Snapshots;

namespace HyperVmware.Cli.Core;

/// <summary>
/// The host services that the commands use. The application uses the WMI services of Hyper-V.
/// The tests use fake services.
/// </summary>
public interface ICliServices
{
    /// <summary>Reads the list of virtual machines and their power states.</summary>
    IHyperVService Inventory { get; }

    /// <summary>Changes the power state of a virtual machine.</summary>
    IVmPowerService Power { get; }

    /// <summary>Reads and changes the checkpoints (snapshots) of a virtual machine.</summary>
    ISnapshotService Snapshots { get; }
}

/// <summary>
/// A simple set of host services.
/// </summary>
/// <param name="Inventory">The virtual machine list service.</param>
/// <param name="Power">The power service.</param>
/// <param name="Snapshots">The checkpoint service.</param>
public sealed record CliServices(IHyperVService Inventory, IVmPowerService Power, ISnapshotService Snapshots) : ICliServices;
