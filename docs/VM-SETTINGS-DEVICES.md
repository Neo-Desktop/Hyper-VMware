# Special Devices of the Settings Dialog

This document gives the procedures, the limits and the design of the devices that are not virtual disk files or synthetic network adapters: the legacy network adapter, the key storage drive, physical (pass-through) disks, shared disks and VHD Set files. For the dialog, see [VM-SETTINGS.md](VM-SETTINGS.md).

## 1. Procedures

### 1.1 Add a legacy network adapter

1. Shut down the virtual machine. It must be a generation 1 virtual machine.
2. Click Add... > Legacy Network Adapter.
3. Select the virtual switch, and if necessary a VLAN in access mode.
4. Click OK.

A legacy adapter is an emulated DEC 21140 adapter. Use it to start the guest from the network (PXE) or for a guest without the Hyper-V integration services. It is slower than a synthetic adapter. A virtual machine can have at most 4 legacy adapters and 12 adapters in total.

### 1.2 Add a key storage drive

1. Shut down the virtual machine. It must be a generation 1 virtual machine.
2. Click Add... > Key Storage Drive. The dialog puts the drive at a free IDE location.
3. Click OK.
4. In the guest, turn on BitLocker for the system disk. BitLocker keeps its keys on the key storage drive.

A generation 1 virtual machine has no virtual TPM, so it uses this drive. A generation 2 virtual machine uses the virtual TPM on the Access Control page. A virtual machine can have one key storage drive.

### 1.3 Add a physical (pass-through) disk

1. On the host, take the disk offline, for example with Disk Management or with `Set-Disk -Number 2 -IsOffline $true`.
2. Open the settings and click Add... > Physical Hard Disk (pass-through).
3. Select the host disk in the list.
4. If necessary, select a different device node. A disk on a SCSI controller can be added and removed while the virtual machine runs.
5. Click OK.

### 1.4 Share a disk between virtual machines (guest cluster)

1. Put the .vhdx or .vhds file on a Cluster Shared Volume or on a Scale-Out File Server share.
2. Open the settings of the first virtual machine and add the disk to a SCSI controller.
3. On the hard disk page, under Sharing, select "Enable virtual hard disk sharing".
4. Click OK. Do steps 2 to 4 again for each virtual machine of the guest cluster.

### 1.5 Make a new VHD Set file

1. Click Add... > Hard Disk (new virtual disk). Make sure that the disk is on a SCSI controller.
2. Type a path with the extension .vhds, for example `C:\ClusterStorage\Volume1\Data.vhds`.
3. Type the size and select "Enable virtual hard disk sharing".
4. Click OK.

A VHD Set lets you make host-based backups of a guest cluster. The largest size is 64 TB.

## 2. Limits

- A legacy network adapter supports only VLAN access mode. Device naming and protected network are not available.
- Hyper-V cannot make checkpoints of a virtual machine with a physical disk. It cannot move, export or replicate the virtual machine.
- A physical disk must be offline on the host. Two virtual machines cannot use one physical disk at the same time. The list shows only the free disks.
- A shared disk must be on a SCSI controller and must use a .vhdx or .vhds file. A VHD file cannot be shared. Change the sharing value while the virtual machine is off.
- A VHD Set file must be on a SCSI controller.
- The key storage drive must be on an IDE controller. The menu item is not available when the host does not support it.

## 3. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "Select a physical disk of the host. Take the disk offline on the host first, ..." | The page has no host disk. | Take a disk offline on the host, then open the dialog again. |
| "A shared disk must be on a SCSI controller." | The disk is on an IDE controller. | Select a SCSI location in the device node list. The virtual machine must be off. |
| "A shared disk must use a VHDX or VHD Set file, not a VHD file." | The file has the extension .vhd. | Convert the file to VHDX with Disk Utilities, or make a new .vhds file. |
| "A VHD Set file (.vhds) must be on a SCSI controller." | A new disk with a .vhds path is on an IDE controller. | Select a SCSI location in the device node list. |
| The menu item "Physical Hard Disk (pass-through)" is not available. | No host disk is offline, or all offline disks are in use. | Take a disk offline on the host. |

## 4. Design

### 4.1 Classes

| Class | Function |
|---|---|
| `SettingsRules/VirtualDiskRules` | Gives the format of a file from its extension (`VirtualDiskFormat`), the largest size of each format, and the rules for shared disks and VHD Set files. It has no WPF or WMI types. |
| `DriveKind` | New values: `PhysicalDisk` and `KeyStorage`. |
| `DriveSettings.SharedDisk` | The shared disk value of a hard disk. For a physical disk, `MediaPath` holds the WMI path of the host disk. |
| `HostPhysicalDisk`, `VmHardwareSettings.AvailablePhysicalDisks` | The offline host disks that no other virtual machine uses. |
| `VmHardwareSettings.KeyStorageSupported` | True when the host can add a key storage drive. |
| `FilelessDrivePageViewModel` | The base class of the drive pages without a file. It is a `DrivePageViewModel`, so the device node logic is shared. |
| `PhysicalDiskPageViewModel`, `KeyStorageDrivePageViewModel` | The new pages. |
| `VmSettingsEditor` | New `AddableDevice` values: `LegacyNetworkAdapter`, `PhysicalDisk` and `KeyStorageDrive`. `IsAllowed` now takes the drive type, so the key storage drive gets only IDE locations. |
| `WmiVmSettingsService.MoveDrives.cs` | Moves drives: it detaches all the moved drives, then attaches them, and puts them back after a failure. `VmSettingsChangePlan.MovedDrives` gives the drives. |
| `SettingsRules/BootOrderRules` | Makes the boot order after a move. Hyper-V gives an attached drive a new boot entry, so the entry of the old location becomes the new entry at the same position. |
| `WmiVmSettingsService.Storage.cs` | Reads the host disks and the key storage support. |

The rule tests are in `tests/HyperVmware.SettingsRules.Tests/VirtualDiskRulesTests.cs`. The page, editor and plan tests are in `tests/HyperVmware.Tests/StorageDeviceTests.cs`.

### 4.2 WMI values

| Device | WMI class and properties |
|---|---|
| Legacy network adapter | `Msvm_EmulatedEthernetPortSettingData`, subtype `Microsoft:Hyper-V:Emulated Ethernet Port`. |
| Physical disk | `Msvm_ResourceAllocationSettingData`, subtype `Microsoft:Hyper-V:Physical Disk Drive`. `HostResource` is the path of the host `Msvm_DiskDrive`. The drive has no media object. Host disks are the `Msvm_DiskDrive` objects that have a `DriveNumber` and a system name that is not a virtual machine GUID. |
| Shared disk | `Msvm_StorageAllocationSettingData.PersistentReservationsSupported` on the disk media object. |
| VHD Set | `Msvm_ImageManagementService.CreateVirtualHardDisk` with `Msvm_VirtualHardDiskSettingData.Format` = 4. VHD is 2 and VHDX is 3. |
| Key storage drive | The subtype is not in the public class documentation. The service finds the default object with `ResourceSubType LIKE '%Key%Storage%'`, and reads a drive as a key storage drive when its subtype contains "KeyStorage" (spaces and letter case ignored). |
