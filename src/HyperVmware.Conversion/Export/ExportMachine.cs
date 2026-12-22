using HyperVmware.Conversion.Model;

namespace HyperVmware.Conversion.Export;

/// <summary>
/// The place of a drive in the exported virtual machine.
/// </summary>
/// <param name="Bus">The controller type: IDE or SATA.</param>
/// <param name="Controller">The controller number on its bus type, from 0.</param>
/// <param name="Unit">The location on the controller, from 0.</param>
public readonly record struct DriveSlot(ForeignBus Bus, int Controller, int Unit);

/// <summary>
/// The virtual machine that an export writes to an OVF package, after the mapping from Hyper-V to VMware hardware.
/// </summary>
public sealed record ExportMachine
{
    /// <summary>The display name.</summary>
    public required string Name { get; init; }

    /// <summary>The notes. Empty when there are none.</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>True for UEFI firmware (generation 2). False for BIOS (generation 1).</summary>
    public bool Uefi { get; init; }

    /// <summary>True when UEFI Secure Boot is on.</summary>
    public bool SecureBoot { get; init; }

    /// <summary>The memory in megabytes.</summary>
    public long MemoryMB { get; init; } = 1024;

    /// <summary>The number of virtual processors.</summary>
    public int Processors { get; init; } = 1;

    /// <summary>True when the guest can use the virtualization functions of the processor.</summary>
    public bool NestedVirtualization { get; init; }

    /// <summary>The virtual hard disks. The boot disk is first.</summary>
    public IReadOnlyList<ForeignDisk> Disks { get; init; } = Array.Empty<ForeignDisk>();

    /// <summary>The CD/DVD drives. They are empty in the package.</summary>
    public IReadOnlyList<DriveSlot> OpticalDrives { get; init; } = Array.Empty<DriveSlot>();

    /// <summary>The network adapters.</summary>
    public IReadOnlyList<ExportNetworkAdapter> NetworkAdapters { get; init; } = Array.Empty<ExportNetworkAdapter>();

    /// <summary>The guest operating system that the name and the settings suggest. The user can select a different one.</summary>
    public VmwareGuestType SuggestedGuest { get; init; } = VmwareGuestType.Other64;

    /// <summary>The parts of the virtual machine that the export does not copy, as texts for the user.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

/// <summary>
/// One network adapter of the exported virtual machine.
/// </summary>
/// <param name="NetworkName">The name of the network in the package. The user maps it to a network during the import in VMware.</param>
/// <param name="Connected">True to connect the adapter when the virtual machine starts.</param>
public sealed record ExportNetworkAdapter(string NetworkName, bool Connected);
