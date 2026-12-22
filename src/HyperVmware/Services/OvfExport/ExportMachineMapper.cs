using HyperVmware.Conversion.Disks;
using HyperVmware.Conversion.Export;
using HyperVmware.Conversion.Import;
using HyperVmware.Conversion.Model;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;

namespace HyperVmware.Services.OvfExport;

/// <summary>
/// Maps the settings of a Hyper-V virtual machine to the virtual machine of an OVF export.
/// </summary>
public static class ExportMachineMapper
{
    /// <summary>The network name of an adapter that is not connected to a switch. It is the default network of ESXi.</summary>
    private const string DefaultNetwork = "VM Network";

    /// <summary>
    /// Maps the settings.
    /// </summary>
    /// <param name="settings">The settings of the virtual machine.</param>
    /// <param name="files">Opens the files on the host.</param>
    /// <returns>The virtual machine for the export. The method does not open the disks.</returns>
    /// <exception cref="ConversionException">The virtual machine is not off, or it has too many drives.</exception>
    public static ExportMachine Map(VmHardwareSettings settings, HostFileMap files)
    {
        RequireOff(settings.State);

        var warnings = new List<string>();
        var layout = new VmwareDriveLayout();
        var disks = new List<ForeignDisk>();
        var opticalDrives = new List<DriveSlot>();
        foreach ((DriveSettings drive, StorageControllerSettings controller) in InGuestOrder(settings))
        {
            string label = $"{controller.DisplayName}:{drive.Location}";
            if (drive.Kind == DriveKind.HardDisk && HyperVDiskSource.IsSupported(drive.MediaPath))
            {
                DriveSlot slot = Place(layout, drive, controller);
                disks.Add(new ForeignDisk(label, new HyperVDiskSource(drive.MediaPath, files.ToLocal), drive.CapacityBytes, slot.Bus, slot.Controller, slot.Unit));
            }
            else if (drive.Kind == DriveKind.Dvd)
            {
                opticalDrives.Add(Place(layout, drive, controller));
                if (drive.MediaPath.Length > 0)
                {
                    warnings.Add($"The CD/DVD drive uses \"{HostPath.GetFileName(drive.MediaPath)}\". The package has an empty drive.");
                }
            }
            else
            {
                warnings.Add($"The drive {label} is not exported: {DriveText(drive)}.");
            }
        }

        AddWarnings(settings, disks, warnings);
        return new ExportMachine
        {
            Name = settings.General.Name,
            Notes = settings.General.Notes,
            Uefi = settings.Generation == 2,
            SecureBoot = settings.Generation == 2 && settings.Firmware.SecureBoot,
            MemoryMB = settings.Memory.StartupMB,
            Processors = settings.Processor.Count,
            NestedVirtualization = settings.Processor.NestedVirtualization,
            Disks = disks,
            OpticalDrives = opticalDrives,
            NetworkAdapters = settings.NetworkAdapters
                .Select(a => a.SwitchName.Length > 0 ? new ExportNetworkAdapter(a.SwitchName, true) : new ExportNetworkAdapter(DefaultNetwork, false))
                .ToArray(),
            SuggestedGuest = VmwareGuestType.Suggest(settings.General.Name, Family(settings)),
            Warnings = warnings,
        };
    }

    /// <summary>
    /// Makes sure that the virtual machine is off. The disks of a running virtual machine change, and the disks of a saved
    /// virtual machine do not have the data that is in its memory.
    /// </summary>
    /// <param name="state">The power state.</param>
    /// <exception cref="ConversionException">The virtual machine is not off.</exception>
    private static void RequireOff(VmState state)
    {
        if (state == VmState.Saved)
        {
            throw new ConversionException("The virtual machine has a saved state. Start it and shut it down, then export it.");
        }

        if (state != VmState.Off)
        {
            throw new ConversionException("Shut down the virtual machine, then export it.");
        }
    }

    /// <summary>
    /// Gives the drives with their controllers in the order that the guest sees: IDE before SCSI, then by controller and location.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The drives.</returns>
    private static IEnumerable<(DriveSettings Drive, StorageControllerSettings Controller)> InGuestOrder(VmHardwareSettings settings) =>
        settings.Drives
            .Join(settings.Controllers, d => d.ControllerId, c => c.Id, (d, c) => (Drive: d, Controller: c))
            .OrderBy(x => x.Controller.Kind).ThenBy(x => x.Controller.Number).ThenBy(x => x.Drive.Location);

    /// <summary>
    /// Gives a drive its place in VMware.
    /// </summary>
    /// <param name="layout">The places that are in use.</param>
    /// <param name="drive">The drive.</param>
    /// <param name="controller">The Hyper-V controller of the drive.</param>
    /// <returns>The place.</returns>
    private static DriveSlot Place(VmwareDriveLayout layout, DriveSettings drive, StorageControllerSettings controller) =>
        layout.Place(controller.Kind == ControllerKind.Ide, controller.Number, drive.Location);

    /// <summary>
    /// Tells what a drive is that the export cannot copy.
    /// </summary>
    /// <param name="drive">The drive.</param>
    /// <returns>The text.</returns>
    private static string DriveText(DriveSettings drive) => drive.Kind switch
    {
        DriveKind.PhysicalDisk => "it is a physical disk of the host",
        DriveKind.KeyStorage => "it is a key storage drive",
        _ when drive.MediaPath.Length == 0 => "it has no disk file",
        _ => $"\"{HostPath.GetFileName(drive.MediaPath)}\" is not a VHD or VHDX file",
    };

    /// <summary>
    /// Adds the notes about the parts of the virtual machine that the package does not have, or that change.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="disks">The disks of the export.</param>
    /// <param name="warnings">Gets the notes.</param>
    private static void AddWarnings(VmHardwareSettings settings, List<ForeignDisk> disks, List<string> warnings)
    {
        if (disks.Any(d => d.Source is HyperVDiskSource source && HyperVDiskSource.IsSnapshotFile(source.HostPath)))
        {
            warnings.Add("The package has only the current state of the disks, without the snapshots.");
        }

        if (settings.Memory.DynamicMemory)
        {
            warnings.Add($"The package has a fixed memory size: the startup memory of {settings.Memory.StartupMB} MB. OVF has no dynamic memory.");
        }

        if (settings.Security.TpmEnabled)
        {
            warnings.Add("The virtual TPM is not exported. If the guest uses BitLocker, get the recovery key first, or turn off BitLocker.");
        }

        string[] devices = new[]
        {
            (settings.GpuPartitions.Count > 0, "GPU partitions"),
            (settings.AssignedDevices.Count > 0, "assigned PCI devices"),
            (settings.FibreChannelAdapters.Count > 0, "Fibre Channel adapters"),
            (settings.Floppy is { MediaPath.Length: > 0 }, "floppy disk"),
            (settings.ComPorts.Any(p => p.PipePath.Length > 0), "serial ports"),
        }.Where(d => d.Item1).Select(d => d.Item2).ToArray();
        if (devices.Length > 0)
        {
            warnings.Add($"These devices are not exported: {string.Join(", ", devices)}.");
        }
    }

    /// <summary>
    /// Gives the group of the guest from the Secure Boot template. Hyper-V does not keep the guest operating system.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The group. <see cref="GuestOsFamily.Other"/> when Secure Boot is off.</returns>
    private static GuestOsFamily Family(VmHardwareSettings settings) =>
        settings.Generation != 2 || !settings.Firmware.SecureBoot
            ? GuestOsFamily.Other
            : SecureBootTemplates.Normalize(settings.Firmware.SecureBootTemplateId) switch
            {
                SecureBootTemplates.MicrosoftWindows => GuestOsFamily.Windows,
                SecureBootTemplates.MicrosoftUefiCa => GuestOsFamily.OtherLinux,
                _ => GuestOsFamily.Other,
            };
}
