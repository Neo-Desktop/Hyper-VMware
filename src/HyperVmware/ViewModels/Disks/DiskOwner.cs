using HyperVmware.Models;
using HyperVmware.Services.Settings;

namespace HyperVmware.ViewModels.Disks;

/// <summary>
/// The virtual machine whose disks the Virtual Disk Utilities dialog shows.
/// </summary>
/// <param name="Settings">The settings service, to read the disks and to replace a disk.</param>
/// <param name="Id">The virtual machine GUID.</param>
/// <param name="Name">The virtual machine name.</param>
/// <param name="State">The power state when the dialog opens.</param>
public sealed record DiskOwner(IVmSettingsService Settings, string Id, string Name, VmState State);
