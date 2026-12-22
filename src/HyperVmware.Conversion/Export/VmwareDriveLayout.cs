using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// Gives each drive of a Hyper-V virtual machine a place on a VMware controller.
/// </summary>
/// <remarks>
/// An IDE drive keeps its place, because a generation 1 guest starts from IDE and has the IDE driver.
/// A SCSI drive goes to SATA: the Hyper-V SCSI controller has no equal in VMware, and each guest with UEFI support has an AHCI driver.
/// </remarks>
public sealed class VmwareDriveLayout
{
    /// <summary>The number of drives on one VMware SATA controller.</summary>
    public const int SataUnits = 30;

    /// <summary>The maximum number of VMware SATA controllers.</summary>
    public const int SataControllers = 4;

    private int _sataDrives;

    /// <summary>
    /// Gives the place of the next drive. Call the method in the order of the Hyper-V controllers and locations,
    /// so that the guest sees the disks in the same order.
    /// </summary>
    /// <param name="ide">True for a drive on a Hyper-V IDE controller. False for SCSI.</param>
    /// <param name="controller">The number of the Hyper-V controller.</param>
    /// <param name="location">The location on the Hyper-V controller.</param>
    /// <returns>The place in VMware.</returns>
    /// <exception cref="ConversionException">There are more SCSI drives than VMware can have on SATA controllers.</exception>
    public DriveSlot Place(bool ide, int controller, int location)
    {
        if (ide)
        {
            return new DriveSlot(ForeignBus.Ide, controller, location);
        }

        if (_sataDrives >= SataUnits * SataControllers)
        {
            throw new ConversionException($"The virtual machine has more than {SataUnits * SataControllers} SCSI drives, the maximum for SATA controllers in VMware.");
        }

        (int sata, int unit) = Math.DivRem(_sataDrives++, SataUnits);
        return new DriveSlot(ForeignBus.Sata, sata, unit);
    }
}
