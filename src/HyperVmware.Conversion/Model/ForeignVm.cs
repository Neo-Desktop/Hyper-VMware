using HyperVmware.Conversion.Disks;
using HyperVmware.EasyInstall.GuestOs;

namespace HyperVmware.Conversion.Model;

/// <summary>
/// The format of the source of an import.
/// </summary>
public enum ForeignSourceKind
{
    /// <summary>A VMware virtual machine configuration file (.vmx).</summary>
    Vmx,

    /// <summary>An OVF descriptor (.ovf) with its files in the same folder.</summary>
    Ovf,

    /// <summary>An OVF package in one tar file (.ova).</summary>
    Ova,

    /// <summary>One VMware virtual disk (.vmdk) without a configuration.</summary>
    Vmdk,
}

/// <summary>
/// The controller type of a disk in the source virtual machine.
/// </summary>
public enum ForeignBus
{
    /// <summary>An IDE controller.</summary>
    Ide,

    /// <summary>A SATA (AHCI) controller.</summary>
    Sata,

    /// <summary>A SCSI controller (BusLogic, LSI Logic, LSI Logic SAS, VMware Paravirtual).</summary>
    Scsi,

    /// <summary>An NVMe controller.</summary>
    Nvme,
}

/// <summary>
/// One virtual hard disk of the source virtual machine.
/// </summary>
/// <param name="Label">The display text, for example "scsi0:0" or "Hard disk 1".</param>
/// <param name="Source">Where to read the disk data.</param>
/// <param name="CapacityBytes">The size of the disk as the guest sees it, in bytes. Zero when not known before the disk is opened.</param>
/// <param name="Bus">The controller type.</param>
/// <param name="Controller">The controller number on its bus type, from 0.</param>
/// <param name="Unit">The location on the controller, from 0.</param>
public sealed record ForeignDisk(string Label, DiskImageSource Source, long CapacityBytes, ForeignBus Bus, int Controller, int Unit);

/// <summary>
/// One network adapter of the source virtual machine.
/// </summary>
/// <param name="Label">The display text, for example "ethernet0" or "Network adapter 1".</param>
/// <param name="NetworkName">The network of the source, for example "VM Network", "NAT" or "Bridged". The user maps it to a virtual switch.</param>
/// <param name="MacAddress">The MAC address as 12 uppercase hexadecimal digits. Null when the source does not give one.</param>
public sealed record ForeignNetworkAdapter(string Label, string NetworkName, string? MacAddress);

/// <summary>
/// The virtual machine that an import reads from a VMware or OVF source, before the mapping to Hyper-V.
/// </summary>
public sealed record ForeignVm
{
    /// <summary>The display name.</summary>
    public required string Name { get; init; }

    /// <summary>The path of the source file on the host.</summary>
    public required string SourcePath { get; init; }

    /// <summary>The format of the source.</summary>
    public required ForeignSourceKind Kind { get; init; }

    /// <summary>True when the firmware is UEFI. A UEFI virtual machine becomes generation 2, a BIOS virtual machine generation 1.</summary>
    public bool Uefi { get; init; }

    /// <summary>True when UEFI Secure Boot is on in the source.</summary>
    public bool SecureBoot { get; init; }

    /// <summary>The guest operating system identifier of the source, for example "windows2019srv-64" or "ubuntu-64". Empty when not known.</summary>
    public string GuestOsId { get; init; } = string.Empty;

    /// <summary>The group of the guest operating system, from <see cref="GuestOsId"/>.</summary>
    public GuestOsFamily GuestOsFamily { get; init; } = GuestOsFamily.Other;

    /// <summary>The memory in megabytes.</summary>
    public long MemoryMB { get; init; } = 1024;

    /// <summary>The number of virtual processors.</summary>
    public int Processors { get; init; } = 1;

    /// <summary>The virtual hard disks, in the order of the source.</summary>
    public IReadOnlyList<ForeignDisk> Disks { get; init; } = Array.Empty<ForeignDisk>();

    /// <summary>The network adapters, in the order of the source.</summary>
    public IReadOnlyList<ForeignNetworkAdapter> NetworkAdapters { get; init; } = Array.Empty<ForeignNetworkAdapter>();

    /// <summary>The label of the boot disk from the source settings (for example "scsi0:0"). Null when the source does not tell.</summary>
    public string? BootDiskLabel { get; init; }

    /// <summary>The notes (VMware annotation, OVF description).</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>The manifest check of an OVF package. Null when the source has no manifest.</summary>
    public Ovf.ManifestCheck? Manifest { get; init; }

    /// <summary>The parts of the source that the import does not copy, as texts for the user.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>The Hyper-V generation that matches the firmware: 2 for UEFI, 1 for BIOS.</summary>
    public int Generation => Uefi ? 2 : 1;

    /// <summary>The distinct network names of the adapters, in the order of the adapters.</summary>
    public IReadOnlyList<string> NetworkNames => NetworkAdapters.Select(a => a.NetworkName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>
    /// Gives the disks in boot order. The boot disk is first: <see cref="BootDiskLabel"/> when the source tells it,
    /// otherwise the first disk on the first bus in the order IDE, SATA, SCSI, NVMe. The other disks follow in the same order.
    /// </summary>
    /// <returns>The disks in boot order.</returns>
    public IReadOnlyList<ForeignDisk> DisksInBootOrder()
    {
        List<ForeignDisk> ordered = Disks.OrderBy(d => d.Bus).ThenBy(d => d.Controller).ThenBy(d => d.Unit).ToList();
        int boot = BootDiskLabel is null ? -1 : ordered.FindIndex(d => d.Label.Equals(BootDiskLabel, StringComparison.OrdinalIgnoreCase));
        if (boot > 0)
        {
            ForeignDisk first = ordered[boot];
            ordered.RemoveAt(boot);
            ordered.Insert(0, first);
        }

        return ordered;
    }
}
